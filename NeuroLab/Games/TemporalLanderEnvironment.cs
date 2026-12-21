using System;
using NeuroLab.TemporalGames;

namespace NeuroLab.Games;

/// <summary>
/// Lunar lander game built natively for 103KNN.Temporal (K=3).
/// During descent, the rocket receives 3 telemetry pulses (ALT, DRIFT, VEL) over 0.50 s.
/// ONLY their arrival order and timing reveal the required landing maneuver (4 profiles):
///   0: SOFT BRAKE (gentle centered descent)
///   1: HARD BURN  (high-speed drop requiring strong braking burn)
///   2: SHIFT LEFT (wind pushing right -> fire right thruster to drift left)
///   3: SHIFT RIGHT (wind pushing left -> fire left thruster to drift right)
/// Every 4th drop is a quiet free-fall cruise (0 SynOps).
/// </summary>
public sealed class TemporalLanderEnvironment : IGameEnvironment
{
    public const int TotalFramesPerWave = 68;
    public const int DecisionFrame = 42;

    private readonly NeuroPulseGame _core = new(seed: 103);
    private TemporalRoundResult? _lastResult;
    private int _frame;
    private int _waveIndex;
    private int _totalWins;
    private int _totalRounds;
    private bool _scoredThisWave;
    private bool _isSilenceWave;

    // Rocket physics state (normalized 0..1)
    public float RocketX { get; private set; } = 0.5f;
    public float RocketY { get; private set; } = 0.14f;
    public float RocketTiltDeg { get; private set; }
    public float MainFlame { get; private set; }
    public float SideThrusterDir { get; private set; } // -1 = left burn, +1 = right burn
    public float TargetPadX { get; private set; } = 0.5f;
    public float StartX { get; private set; } = 0.5f;

    public string Id => "tlander";
    public string DisplayName => "NeuroLander [T]";
    public string Description => "[103KNN.Temporal K=3] Read the 3 telemetry pulses (ALT, DRIFT, VEL) during descent to pick the right landing burn and touch down safely!";
    public int InputDim => _core.InputDim;
    public int OutputDim => _core.OutputDim;
    public string[] InputLabels { get; } = { "SYNC", "ALT", "DRIFT", "VEL", "END" };
    public string[] ActionLabels { get; } = { "SOFT BRAKE", "HARD BURN", "SHIFT LEFT", "SHIFT RIGHT" };

    public double CurrentScore => _totalWins;
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }
    public NeuromorphicPackageKind PackageKind => NeuromorphicPackageKind.Core;

    public NeuroPulseGame Core => _core;
    public TemporalRoundResult? LastResult => _lastResult;
    public int WaveFrame => _frame;
    public float WaveProgress => Math.Clamp(_frame / (float)TotalFramesPerWave, 0f, 1f);
    public bool IsImpactFlash => _scoredThisWave && _lastResult != null && !_lastResult.IsSilence;
    public bool LastWaveWon => _lastResult != null && !_lastResult.IsSilence && _lastResult.PredictedK3 == _lastResult.GameClass;
    public bool IsSilenceWave => _isSilenceWave;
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

    public TemporalLanderEnvironment()
    {
        Reset();
    }

    public void Reset(int? seed = null)
    {
        _frame = 0;
        StepCount = 0;
        IsEpisodeOver = false;
        _scoredThisWave = false;

        _isSilenceWave = IncludeSilenceWaves && (_waveIndex % 4 == 3);
        _waveIndex++;
        _lastResult = _core.StepRound(train: false, shuffleTimes: ShuffleTimes, simulateSilence: _isSilenceWave);

        if (_lastResult != null && !_lastResult.IsSilence)
        {
            // Place rocket offset matching the true drift/profile so visual motion matches the telemetry!
            StartX = _lastResult.GameClass switch
            {
                2 => 0.68f, // Needs SHIFT LEFT
                3 => 0.32f, // Needs SHIFT RIGHT
                _ => 0.50f  // Centered
            };
        }
        else
        {
            StartX = 0.50f;
        }
        RocketX = StartX;
        RocketY = 0.14f;
        RocketTiltDeg = 0f;
        MainFlame = 0f;
        SideThrusterDir = 0f;
        TargetPadX = 0.50f;
    }

    public void ResetStats()
    {
        _totalWins = 0;
        _totalRounds = 0;
        _waveIndex = 0;
        Reset();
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
        IsEpisodeOver = false;

        float t = Math.Clamp(_frame / (float)DecisionFrame, 0f, 1f);
        // Smooth gravity easing (fast drop -> braking curve if won)
        if (_lastResult != null && !_lastResult.IsSilence)
        {
            int pred = _lastResult.PredictedK3;
            bool won = pred == _lastResult.GameClass;
            // Rocket moves horizontally according to the PREDICTED maneuver (honest visual!)
            float predDeltaX = pred switch
            {
                2 => -0.18f, // SHIFT LEFT
                3 => +0.18f, // SHIFT RIGHT
                _ => 0f
            };
            float smooth = t * t * (3f - 2f * t);
            RocketX = StartX + predDeltaX * smooth;

            // Vertical descent: hard burn has steeper initial drop
            float yCurve = (_lastResult.GameClass == 1) ? MathF.Pow(t, 1.35f) : smooth;
            RocketY = 0.14f + 0.68f * yCurve;

            SideThrusterDir = pred switch
            {
                2 => 1f,  // Right jet fires to push left
                3 => -1f, // Left jet fires to push right
                _ => 0f
            };
            RocketTiltDeg = pred switch
            {
                2 => -14f * (1f - MathF.Max(0f, (t - 0.7f) / 0.3f)),
                3 => 14f * (1f - MathF.Max(0f, (t - 0.7f) / 0.3f)),
                _ => won ? 0f : (pred == 1 ? -18f * t : 12f * t)
            };
            MainFlame = _frame <= DecisionFrame
                ? (pred == 1 ? 1.0f : (0.45f + 0.35f * t))
                : 0f;
        }
        else
        {
            // Quiet free-fall cruise
            RocketX = 0.50f + MathF.Sin(_frame * 0.12f) * 0.015f;
            RocketY = 0.14f + 0.52f * t;
            RocketTiltDeg = 0f;
            MainFlame = 0f;
            SideThrusterDir = 0f;
        }

        if (_frame == DecisionFrame && !_scoredThisWave)
        {
            _scoredThisWave = true;
            if (_lastResult != null && !_lastResult.IsSilence)
            {
                _totalRounds++;
                bool won = _lastResult.PredictedK3 == _lastResult.GameClass;
                if (won) _totalWins++;
                if (trainLive && !ShuffleTimes)
                    _core.TrainBatch(1, learningRate: 0.002f);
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

    public void TrainBatchAndEval(int rounds, bool train, float lr = 0.002f)
    {
        if (train)
            _core.TrainBatch(rounds, learningRate: lr);
        var eval = _core.Evaluate(200);
        LastEvalK3 = eval.AccuracyK3;
        LastEvalK1 = eval.AccuracyK1;
        LastEvalShuffle = eval.ShuffledAccuracyK3;
        _lastResult = _core.StepRound(train: false, shuffleTimes: ShuffleTimes);
        if (_lastResult != null && !_lastResult.IsSilence)
        {
            StartX = _lastResult.GameClass switch { 2 => 0.68f, 3 => 0.32f, _ => 0.50f };
            float predDelta = _lastResult.PredictedK3 switch { 2 => -0.18f, 3 => 0.18f, _ => 0f };
            RocketX = StartX + predDelta;
            RocketY = 0.82f;
        }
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
