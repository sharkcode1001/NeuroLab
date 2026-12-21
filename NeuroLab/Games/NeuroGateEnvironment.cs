using System;
using NeuroLab.TemporalGames;

namespace NeuroLab.Games;

/// <summary>
/// Classic side-scrolling arcade game built natively for 103KNN.Temporal (K=3).
/// A spaceship cruises toward an approaching 4-door laser wall.
/// Three warning beacons (TOP, MID, BOT) flash ONCE each in every wave over 0.50 s.
/// ONLY the flash order (TOP→MID→BOT vs BOT→MID→TOP) and timing (early vs late)
/// reveal which door opens safely. Between walls, the ship cruises in SILENCE (0 SynOps).
/// </summary>
public sealed class NeuroGateEnvironment : IGameEnvironment
{
    public const int TotalFramesPerWave = 44;
    public const int DecisionFrame = 32;

    private readonly NeuroPulseGame _core = new(seed: 103);
    private TemporalRoundResult? _lastResult;
    private int _frame;
    private int _waveIndex;
    private int _totalWins;
    private int _totalRounds;
    private bool _scoredThisWave;
    private float _shipY = 0.5f;
    private float _targetShipY = 0.5f;
    private float _scrollOffset;

    public string Id => "gate";
    public string DisplayName => "NeuroGate";
    public string Description => "[103KNN.Temporal K=3] Classic arcade ship: watch the 3 beacon flashes (order + timing) and fly through the 1 safe open door out of 4!";
    public int InputDim => _core.InputDim;
    public int OutputDim => _core.OutputDim;
    public string[] InputLabels { get; } = { "SYNC", "TOP", "MID", "BOT", "END" };
    public string[] ActionLabels { get; } = { "DOOR 1 (Early ↓)", "DOOR 2 (Late ↓)", "DOOR 3 (Early ↑)", "DOOR 4 (Late ↑)" };

    public double CurrentScore => _totalWins;
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }
    public NeuromorphicPackageKind PackageKind => NeuromorphicPackageKind.Core;

    // Visual & telemetry state
    public NeuroPulseGame Core => _core;
    public TemporalRoundResult? LastResult => _lastResult;
    public int WaveFrame => _frame;
    public float WaveProgress => Math.Clamp(_frame / (float)DecisionFrame, 0f, 1f);
    public float ShipY => _shipY;
    public float ScrollOffset => _scrollOffset;
    public bool IsImpactFlash => _frame >= DecisionFrame && _lastResult != null && !_lastResult.IsSilence;
    public bool LastWaveWon => _lastResult != null && !_lastResult.IsSilence && _lastResult.PredictedK3 == _lastResult.GameClass;
    public bool ShuffleTimes { get; set; }
    public bool IncludeSilenceWaves { get; set; } = true;
    public double LastEvalK3 { get; private set; }
    public double LastEvalK1 { get; private set; }
    public double LastEvalShuffle { get; private set; }
    public int TotalWins => _totalWins;
    public int TotalRounds => _totalRounds;
    public float LastLoss => _lastResult?.LossK3 ?? 0f;
    public double LastLatencyMs => _lastResult != null ? _lastResult.LatencyUsK3 / 1000.0 : 0.0;
    public long LastHiddenEvents => _lastResult?.HiddenEventsK3 ?? 0;

    public NeuroGateEnvironment()
    {
        Reset();
    }

    public static float DoorCenterY(int doorIndex) => (doorIndex + 0.5f) / 4.0f;

    public void Reset(int? seed = null)
    {
        _frame = 0;
        StepCount = 0;
        IsEpisodeOver = false;
        _scoredThisWave = false;
        bool sil = IncludeSilenceWaves && (_waveIndex % 4 == 3);
        _lastResult = _core.StepRound(train: false, shuffleTimes: ShuffleTimes, simulateSilence: sil);
        _targetShipY = (_lastResult != null && !_lastResult.IsSilence && _lastResult.PredictedK3 >= 0)
            ? DoorCenterY(_lastResult.PredictedK3)
            : 0.5f;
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

    public float[] GetState() => new float[InputDim];

    public StepOutcome Step(int action) => AdvanceFrame(trainLive: true);

    public StepOutcome AdvanceFrame(bool trainLive)
    {
        StepCount++;
        _frame++;
        _scrollOffset = (_scrollOffset + 6.5f) % 10000f;
        IsEpisodeOver = false;

        // Smooth ship flight toward predicted door
        _shipY += (_targetShipY - _shipY) * 0.22f;

        if (_frame == DecisionFrame && !_scoredThisWave)
        {
            _scoredThisWave = true;
            bool sil = IncludeSilenceWaves && (_waveIndex % 4 == 3);
            _waveIndex++;
            _lastResult = _core.StepRound(train: trainLive && !ShuffleTimes, shuffleTimes: ShuffleTimes, simulateSilence: sil);

            if (!_lastResult.IsSilence)
            {
                _targetShipY = DoorCenterY(_lastResult.PredictedK3);
                _totalRounds++;
                bool won = _lastResult.PredictedK3 == _lastResult.GameClass;
                if (won) _totalWins++;
                return new StepOutcome(won ? 1f : -0.5f, false, won, _totalWins);
            }
            _targetShipY = 0.5f;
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

    public void TrainBatchAndEval(int rounds, bool train, float lr = 0.002f)
    {
        if (train)
            _core.TrainBatch(rounds, learningRate: lr);
        var eval = _core.Evaluate(200);
        LastEvalK3 = eval.AccuracyK3;
        LastEvalK1 = eval.AccuracyK1;
        LastEvalShuffle = eval.ShuffledAccuracyK3;
        _lastResult = _core.StepRound(train: false, shuffleTimes: ShuffleTimes);
        _targetShipY = _lastResult != null && !_lastResult.IsSilence ? DoorCenterY(_lastResult.PredictedK3) : 0.5f;
        _shipY = _targetShipY;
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
