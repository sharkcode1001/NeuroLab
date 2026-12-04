using System;
using System.Collections.Generic;
using System.Linq;

namespace NeuroLab.Learning;

public sealed record EpisodeMetric(
    int Episode,
    double Score,
    double TotalReward,
    double SuccessRate,
    double AverageLoss,
    double AverageLatencyMs,
    long AverageLifSpikes,
    bool IsSuccess);

/// <summary>
/// Tracks episode history, rolling performance metrics, and before/after comparisons.
/// </summary>
public sealed class EvaluationService
{
    private readonly List<EpisodeMetric> _history = new();
    private readonly object _sync = new();

    public IReadOnlyList<EpisodeMetric> History
    {
        get { lock (_sync) return _history.ToList(); }
    }

    public int TotalEpisodes
    {
        get { lock (_sync) return _history.Count; }
    }

    public double RollingSuccessRate => ComputeRolling(m => m.IsSuccess ? 100.0 : 0.0, 20);
    public double CumulativeSuccessRate
    {
        get
        {
            lock (_sync)
            {
                if (_history.Count == 0) return 0.0;
                int wins = _history.Count(m => m.IsSuccess);
                return (wins * 100.0) / _history.Count;
            }
        }
    }
    public double RollingScore => ComputeRolling(m => m.Score, 20);
    public double RollingLoss => ComputeRolling(m => m.AverageLoss, 20);
    public double RollingLatencyMs => ComputeRolling(m => m.AverageLatencyMs, 20);

    public void RecordEpisode(EpisodeMetric metric)
    {
        lock (_sync)
        {
            _history.Add(metric);
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            _history.Clear();
        }
    }

    private double ComputeRolling(Func<EpisodeMetric, double> selector, int window)
    {
        lock (_sync)
        {
            if (_history.Count == 0) return 0.0;
            int start = Math.Max(0, _history.Count - window);
            double sum = 0;
            int count = _history.Count - start;
            for (int i = start; i < _history.Count; i++)
                sum += selector(_history[i]);
            return sum / count;
        }
    }
}
