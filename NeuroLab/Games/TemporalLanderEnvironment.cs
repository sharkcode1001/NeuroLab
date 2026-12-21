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
    public const int TotalFramesPerWave = 72;
    public const int DecisionFrame = 48;
    public const float PadY = 0.84f;
    public const float PadHalfWidth = 0.095f;

    private readonly NeuroPulseGame _core = new(seed: 103);
    private readonly Random _terrainRng = new(707);
    private TemporalRoundResult? _lastResult;
    private int _frame;
    private int _waveIndex;
    private int _totalWins;
    private int _totalRounds;
    private bool _scoredThisWave;
    private bool _isSilenceWave;

    // Full lunar terrain + sensor raycasts (matching classic NeuroLander visuals)
    public float[] TerrainHeights { get; } = new float[32];
    public float PadX { get; private set; } = 0.50f;
    public List<(float X, float Y)> Trail { get; } = new();
    public (float X, float Y, float Prox, bool HitPad)[] LastRayHits { get; } = new (float, float, float, bool)[5];

    // Rocket physics state (normalized 0..1)
    public float RocketX { get; private set; } = 0.5f;
    public float RocketY { get; private set; } = 0.14f;
    public float Vx { get; private set; }
    public float Vy { get; private set; }
    public float Fuel { get; private set; } = 1.0f;
    public float RocketTiltDeg { get; private set; }
    public float MainFlame { get; private set; }
    public float SideThrusterDir { get; private set; } // -1 = left burn, +1 = right burn
    public float TargetPadX { get; private set; } = 0.5f;
    public float StartX { get; private set; } = 0.5f;
    public bool Landed { get; private set; }
    public bool Crashed { get; private set; }
    public string LastOutcomeSummary { get; private set; } = "READY";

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
            StartX = _lastResult.GameClass switch
            {
                2 => Math.Clamp(PadX + 0.19f, 0.16f, 0.84f), // Needs SHIFT LEFT
                3 => Math.Clamp(PadX - 0.19f, 0.16f, 0.84f), // Needs SHIFT RIGHT
                _ => PadX                                     // Centered over pad
            };
        }
        else
        {
            StartX = PadX;
        }
        GenerateTerrain();
        Trail.Clear();
        RocketX = StartX;
        RocketY = 0.14f;
        Vx = 0f;
        Vy = 0f;
        Fuel = 1.0f;
        RocketTiltDeg = 0f;
        MainFlame = 0f;
        SideThrusterDir = 0f;
        TargetPadX = PadX;
        Landed = false;
        Crashed = false;
        UpdateSensorRays();
    }

    private void GenerateTerrain()
    {
        PadX = 0.30f + (float)_terrainRng.NextDouble() * 0.40f;
        int n = TerrainHeights.Length;
        for (int i = 0; i < n; i++)
        {
            float nx = i / (float)(n - 1);
            if (MathF.Abs(nx - PadX) <= PadHalfWidth * 1.15f)
            {
                TerrainHeights[i] = PadY;
            }
            else
            {
                float dist = MathF.Abs(nx - PadX);
                float hill = 0.04f + MathF.Min(0.16f, dist * 0.22f);
                TerrainHeights[i] = Math.Clamp(PadY - hill * (0.4f + (float)_terrainRng.NextDouble() * 0.8f), 0.56f, 0.90f);
            }
        }
    }

    private float SampleTerrainHeight(float nx)
    {
        int n = TerrainHeights.Length;
        float pos = Math.Clamp(nx, 0f, 1f) * (n - 1);
        int i0 = Math.Clamp((int)pos, 0, n - 1);
        int i1 = Math.Clamp(i0 + 1, 0, n - 1);
        float f = pos - i0;
        return TerrainHeights[i0] * (1f - f) + TerrainHeights[i1] * f;
    }

    private void UpdateSensorRays()
    {
        // 5 lower-180° raycast sensors every 45° (matches classic NeuroLander visuals)
        float[] angles = { MathF.PI, MathF.PI * 0.75f, MathF.PI * 0.5f, MathF.PI * 0.25f, 0f };
        const float maxRange = 0.42f;
        for (int r = 0; r < 5; r++)
        {
            float dx = MathF.Cos(angles[r]);
            float dy = MathF.Sin(angles[r]);
            float hitX = RocketX + dx * maxRange;
            float hitY = RocketY + dy * maxRange;
            float prox = 0f;
            bool hitPad = false;
            for (int s = 1; s <= 24; s++)
            {
                float d = maxRange * s / 24f;
                float px = RocketX + dx * d;
                float py = RocketY + dy * d;
                if (px < 0f || px > 1f || py > 1f) break;
                float th = SampleTerrainHeight(px);
                if (py >= th)
                {
                    hitX = px;
                    hitY = py;
                    prox = 1f - d / maxRange;
                    hitPad = MathF.Abs(px - PadX) <= PadHalfWidth && MathF.Abs(th - PadY) < 0.02f;
                    break;
                }
            }
            LastRayHits[r] = (hitX, hitY, prox, hitPad);
        }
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

        float prevX = RocketX;
        float prevY = RocketY;
        float t = Math.Clamp(_frame / (float)DecisionFrame, 0f, 1f);
        // Smooth gravity easing (fast drop -> braking curve if won)
        if (_lastResult != null && !_lastResult.IsSilence)
        {
            int pred = _lastResult.PredictedK3;
            bool won = pred == _lastResult.GameClass;
            float predDeltaX = pred switch
            {
                2 => -0.19f, // SHIFT LEFT
                3 => +0.19f, // SHIFT RIGHT
                _ => 0f
            };
            float smooth = t * t * (3f - 2f * t);
            RocketX = Math.Clamp(StartX + predDeltaX * smooth, 0.08f, 0.92f);

            float yCurve = (_lastResult.GameClass == 1) ? MathF.Pow(t, 1.30f) : smooth;
            RocketY = 0.14f + (PadY - 0.175f) * yCurve;

            SideThrusterDir = pred switch
            {
                2 => 1f,
                3 => -1f,
                _ => 0f
            };
            RocketTiltDeg = pred switch
            {
                2 => -14f * (1f - MathF.Max(0f, (t - 0.72f) / 0.28f)),
                3 => 14f * (1f - MathF.Max(0f, (t - 0.72f) / 0.28f)),
                _ => won ? 0f : (pred == 1 ? -18f * t : 12f * t)
            };
            MainFlame = _frame <= DecisionFrame
                ? (pred == 1 ? 1.0f : (0.45f + 0.35f * t))
                : 0f;
            Fuel = Math.Max(0.05f, 1.0f - t * (pred == 1 ? 0.78f : 0.52f));
        }
        else
        {
            RocketX = PadX + MathF.Sin(_frame * 0.12f) * 0.015f;
            RocketY = 0.14f + 0.48f * t;
            RocketTiltDeg = 0f;
            MainFlame = 0f;
            SideThrusterDir = 0f;
            Fuel = 1.0f;
        }
        Vx = (RocketX - prevX) * 6.0f;
        Vy = (RocketY - prevY) * 6.0f;
        if (_frame % 2 == 0)
        {
            Trail.Add((RocketX, RocketY));
            if (Trail.Count > 36) Trail.RemoveAt(0);
        }
        UpdateSensorRays();

        if (_frame == DecisionFrame && !_scoredThisWave)
        {
            _scoredThisWave = true;
            if (_lastResult != null && !_lastResult.IsSilence)
            {
                _totalRounds++;
                bool won = _lastResult.PredictedK3 == _lastResult.GameClass;
                if (won) _totalWins++;
                Landed = won;
                Crashed = !won;
                LastOutcomeSummary = won ? $"LANDED ({ActionLabels[_lastResult.GameClass]})" : $"CRASH (needed {ActionLabels[_lastResult.GameClass]})";
                if (trainLive && !ShuffleTimes)
                    _core.TrainBatch(1, learningRate: 0.002f);
                return new StepOutcome(won ? 1f : -0.5f, false, won, _totalWins);
            }
            LastOutcomeSummary = "QUIET CRUISE (0 SynOps)";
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
