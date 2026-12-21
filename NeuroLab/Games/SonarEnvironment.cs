using System;
using NeuroLab.TemporalGames;

namespace NeuroLab.Games;

/// <summary>
/// Submarine sonar-interception game built natively for 103KNN.Temporal (K=3 multi-tau compartments).
/// A submarine in the center receives directional echo pings from 4 buoys (N, E, S, W).
/// Silence ticks perform ZERO synaptic work (0 SynOps). Active contacts animate closing/receding
/// clockwise or counter-clockwise trajectories matching the exact echo arrival gaps.
/// </summary>
public sealed class SonarEnvironment : IGameEnvironment
{
    public const int TotalFramesPerWave = 38;
    public const int DecisionFrame = 28;

    private readonly NeuroSonarGame _core = new(seed: 207);
    private TemporalRoundResult? _lastResult;
    private int _frame;
    private int _waveIndex;
    private int _totalWins;
    private int _totalRounds;
    private bool _scoredThisWave;

    public string Id => "sonar";
    public string DisplayName => "NeuroSonar";
    public string Description => "[103KNN.Temporal K=3] Track approaching/retreating CW/CCW contacts from hydrophone echo gaps. Silence frames execute 0 SynOps.";
    public int InputDim => _core.InputDim;
    public int OutputDim => _core.OutputDim;
    public string[] InputLabels => _core.ChannelLabels;
    public string[] ActionLabels { get; } = { "APPROACH CW", "RETREAT CW", "APPROACH CCW", "RETREAT CCW" };

    public double CurrentScore => _totalWins;
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }
    public NeuromorphicPackageKind PackageKind => NeuromorphicPackageKind.Core;

    // Visual & telemetry state exposed to GameArenaCanvas & MainViewModel
    public NeuroSonarGame Core => _core;
    public TemporalRoundResult? LastResult => _lastResult;
    public int WaveFrame => _frame;
    public float WaveProgress => Math.Clamp(_frame / (float)DecisionFrame, 0f, 1f);
    public bool IsImpactFlash => _frame >= DecisionFrame && _lastResult != null && !_lastResult.IsSilence;
    public bool LastWaveWon => _lastResult != null && !_lastResult.IsSilence && _lastResult.PredictedK3 == _lastResult.GameClass;
    public bool ShuffleTimes { get; set; }
    public bool IncludeSilenceWaves { get; set; } = true;
    public double RadarAngleDeg { get; private set; }
    public double LastEvalK3 { get; private set; }
    public double LastEvalK1 { get; private set; }
    public double LastEvalShuffle { get; private set; }
    public int TotalWins => _totalWins;
    public int TotalRounds => _totalRounds;
    public float LastLoss => _lastResult?.LossK3 ?? 0f;
    public double LastLatencyMs => _lastResult != null ? _lastResult.LatencyUsK3 / 1000.0 : 0.0;
    public long LastHiddenEvents => _lastResult?.HiddenEventsK3 ?? 0;

    public SonarEnvironment()
    {
        Reset();
    }

    public void Reset(int? seed = null)
    {
        _frame = 0;
        StepCount = 0;
        IsEpisodeOver = false;
        _scoredThisWave = false;
        bool sil = IncludeSilenceWaves && (_waveIndex % 4 == 3);
        _lastResult = _core.StepRound(train: false, shuffleTimes: ShuffleTimes, simulateSilence: sil);
    }

    public void ResetBrain(int seed = 207)
    {
        _core.ResetNetworks(seed);
        _waveIndex = 0;
        _totalWins = 0;
        _totalRounds = 0;
        LastEvalK3 = 0;
        LastEvalK1 = 0;
        LastEvalShuffle = 0;
        Reset(seed);
    }

    public float[] GetState()
    {
        var state = new float[InputDim];
        if (_lastResult == null || _lastResult.IsSilence) return state;
        float tNow = WaveProgress * _core.DurationSeconds;
        foreach (var ev in _lastResult.Events)
        {
            if (ev.Source >= 0 && ev.Source < InputDim)
            {
                float dist = MathF.Abs(tNow - ev.Timestamp);
                if (dist < 0.09f)
                    state[ev.Source] = Math.Max(state[ev.Source], 1f - dist / 0.09f);
            }
        }
        return state;
    }

    public StepOutcome Step(int action) => AdvanceFrame(trainLive: true);

    public StepOutcome AdvanceFrame(bool trainLive)
    {
        StepCount++;
        _frame++;
        RadarAngleDeg = (RadarAngleDeg + 7.5) % 360.0;
        IsEpisodeOver = false;

        if (_frame == DecisionFrame && !_scoredThisWave)
        {
            _scoredThisWave = true;
            bool sil = IncludeSilenceWaves && (_waveIndex % 4 == 3);
            _waveIndex++;
            _lastResult = _core.StepRound(train: trainLive && !ShuffleTimes, shuffleTimes: ShuffleTimes, simulateSilence: sil);

            if (!_lastResult.IsSilence)
            {
                _totalRounds++;
                bool won = _lastResult.PredictedK3 == _lastResult.GameClass;
                if (won) _totalWins++;
                return new StepOutcome(won ? 1f : -0.5f, false, won, _totalWins);
            }
            return new StepOutcome(0f, false, true, _totalWins);
        }

        if (_frame >= TotalFramesPerWave)
        {
            IsEpisodeOver = true;
            bool won = _lastResult != null && !_lastResult.IsSilence && _lastResult.PredictedK3 == _lastResult.GameClass;
            return new StepOutcome(0f, true, won, _totalWins);
        }

        return new StepOutcome(0f, false, false, _totalWins);
    }

    public void TrainBatchAndEval(int rounds, bool train)
    {
        if (train)
            _core.TrainBatch(rounds, learningRate: 0.002f);
        var eval = _core.Evaluate(200);
        LastEvalK3 = eval.AccuracyK3;
        LastEvalK1 = eval.AccuracyK1;
        LastEvalShuffle = eval.ShuffledAccuracyK3;
        _lastResult = _core.StepRound(train: false, shuffleTimes: ShuffleTimes);
        _frame = DecisionFrame;
        _scoredThisWave = true;
    }

    public float[]? GetOracleTarget()
    {
        if (_lastResult == null || _lastResult.IsSilence) return null;
        var t = new float[OutputDim];
        t[_lastResult.GameClass] = 1f;
        return t;
    }
}
