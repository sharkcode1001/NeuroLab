using System;
using _103KNN.Neuromorphic.Core;
using NeuroLab.TemporalGames;

namespace NeuroLab.Games;

/// <summary>
/// Arcade pulse-shield game built natively for 103KNN.Temporal (K=3 multi-tau compartments).
/// Three traveling pulses (A, B, C) race across the arena toward a 4-lock shield gate.
/// All 4 classes fire the exact same 5 channels over the exact same 0.50 s window —
/// ONLY pulse order (A→B→C vs C→B→A) and timing (early vs late) determine which shield lock opens.
/// </summary>
public sealed class PulseEnvironment : IGameEnvironment
{
    public const int TotalFramesPerWave = 36;
    public const int DecisionFrame = 28;

    private readonly NeuroPulseGame _core = new(seed: 103);
    private TemporalRoundResult? _lastResult;
    private int _frame;
    private int _waveIndex;
    private int _totalWins;
    private int _totalRounds;
    private bool _scoredThisWave;

    public string Id => "pulse";
    public string DisplayName => "NeuroPulse";
    public string Description => "[103KNN.Temporal K=3] Match the shield lock to the arrival order (A→B→C vs C→B→A) and timing (early vs late) of the 3 traveling pulses.";
    public int InputDim => _core.InputDim;
    public int OutputDim => _core.OutputDim;
    public string[] InputLabels => _core.ChannelLabels;
    public string[] ActionLabels { get; } = { "L0 Early ABC", "L1 Late ABC", "L2 Early CBA", "L3 Late CBA" };

    public double CurrentScore => _totalWins;
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }
    public NeuromorphicPackageKind PackageKind => NeuromorphicPackageKind.Core;

    // Visual & telemetry state exposed to GameArenaCanvas & MainViewModel
    public NeuroPulseGame Core => _core;
    public TemporalRoundResult? LastResult => _lastResult;
    public int WaveFrame => _frame;
    public float WaveProgress => Math.Clamp(_frame / (float)DecisionFrame, 0f, 1f);
    public bool IsImpactFlash => _frame >= DecisionFrame && _lastResult != null && !_lastResult.IsSilence;
    public bool LastWaveWon => _lastResult != null && !_lastResult.IsSilence && _lastResult.PredictedK3 == _lastResult.GameClass;
    public bool ShuffleTimes { get; set; }
    public bool IncludeSilenceWaves { get; set; }
    public double LastEvalK3 { get; private set; }
    public double LastEvalK1 { get; private set; }
    public double LastEvalShuffle { get; private set; }
    public int TotalWins => _totalWins;
    public int TotalRounds => _totalRounds;
    public float LastLoss => _lastResult?.LossK3 ?? 0f;
    public double LastLatencyMs => _lastResult != null ? _lastResult.LatencyUsK3 / 1000.0 : 0.0;
    public long LastHiddenEvents => _lastResult?.HiddenEventsK3 ?? 0;

    public PulseEnvironment()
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

    public void ResetBrain(int seed = 103)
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
                if (dist < 0.08f)
                    state[ev.Source] = Math.Max(state[ev.Source], 1f - dist / 0.08f);
            }
        }
        return state;
    }

    public StepOutcome Step(int action) => AdvanceFrame(trainLive: true);

    /// <summary>Advances the visual wave by one animation frame and resolves the K=3 decision at impact.</summary>
    public StepOutcome AdvanceFrame(bool trainLive)
    {
        StepCount++;
        _frame++;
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
            _core.TrainBatch(rounds, learningRate: 0.003f);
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
