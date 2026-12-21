using System;
using NeuroLab.TemporalGames;

namespace NeuroLab.Games;

/// <summary>
/// Classic arcade meteorite-belt runner built natively for 103KNN.Temporal (K=3).
/// Three radar beacons flash before each asteroid shower.
/// ONLY their order (TOP→MID→BOT vs BOT→MID→TOP) and timing (early vs late)
/// tell your starfighter which 1 of the 4 space lanes stays clear of meteors.
/// Every 4th wave is a brief quiet starfield cruise (0 SynOps) before the next shower arrives.
/// </summary>
public sealed class NeuroMeteorEnvironment : IGameEnvironment
{
    public const int TotalFramesPerWave = 46;
    public const int DecisionFrame = 30;

    private readonly NeuroPulseGame _core = new(seed: 103);
    private TemporalRoundResult? _lastResult;
    private int _frame;
    private int _waveIndex;
    private int _totalWins;
    private int _totalRounds;
    private bool _scoredThisWave;
    private float _shipY = 0.375f;
    private float _targetShipY = 0.375f;
    private float _scrollOffset;
    private float _laserTimer;

    public string Id => "meteor";
    public string DisplayName => "NeuroMeteor";
    public string Description => "[103KNN.Temporal K=3] Pilot your starfighter through 4 asteroid lanes! Read the 3 radar beacon flashes (order + timing) to dodge incoming fiery meteors.";
    public int InputDim => _core.InputDim;
    public int OutputDim => _core.OutputDim;
    public string[] InputLabels { get; } = { "SYNC", "TOP", "MID", "BOT", "END" };
    public string[] ActionLabels { get; } = { "LANE 1 (Early ↓)", "LANE 2 (Late ↓)", "LANE 3 (Early ↑)", "LANE 4 (Late ↑)" };

    public double CurrentScore => _totalWins;
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }
    public NeuromorphicPackageKind PackageKind => NeuromorphicPackageKind.Core;

    // Visual & telemetry state
    public NeuroPulseGame Core => _core;
    public TemporalRoundResult? LastResult => _lastResult;
    public int WaveFrame => _frame;
    public float WaveProgress => Math.Clamp(_frame / (float)DecisionFrame, 0f, 1f);
    public float MeteorProgress => Math.Clamp(_frame / (float)(DecisionFrame + 6), 0f, 1.15f);
    public float ShipY => _shipY;
    public float ScrollOffset => _scrollOffset;
    public bool LaserActive => _laserTimer > 0f;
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

    public NeuroMeteorEnvironment()
    {
        Reset();
    }

    public static float LaneCenterY(int laneIndex) => (laneIndex + 0.5f) / 4.0f;

    public void Reset(int? seed = null)
    {
        _frame = 0;
        StepCount = 0;
        IsEpisodeOver = false;
        _scoredThisWave = false;
        bool sil = IncludeSilenceWaves && (_waveIndex % 4 == 3);
        _lastResult = _core.StepRound(train: false, shuffleTimes: ShuffleTimes, simulateSilence: sil);
        _targetShipY = (_lastResult != null && !_lastResult.IsSilence && _lastResult.PredictedK3 >= 0)
            ? LaneCenterY(_lastResult.PredictedK3)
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
        _scrollOffset = (_scrollOffset + 8.0f) % 10000f;
        if (_laserTimer > 0f) _laserTimer = Math.Max(0f, _laserTimer - 0.14f);
        IsEpisodeOver = false;

        // Smooth ship banking into predicted safe lane
        _shipY += (_targetShipY - _shipY) * 0.24f;

        if (_frame == 12) _laserTimer = 1.0f;

        if (_frame == DecisionFrame && !_scoredThisWave)
        {
            _scoredThisWave = true;
            bool sil = IncludeSilenceWaves && (_waveIndex % 4 == 3);
            _waveIndex++;
            _lastResult = _core.StepRound(train: trainLive && !ShuffleTimes, shuffleTimes: ShuffleTimes, simulateSilence: sil);

            if (!_lastResult.IsSilence)
            {
                _targetShipY = LaneCenterY(_lastResult.PredictedK3);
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
        _targetShipY = _lastResult != null && !_lastResult.IsSilence ? LaneCenterY(_lastResult.PredictedK3) : 0.5f;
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
