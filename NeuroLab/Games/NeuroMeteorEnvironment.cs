using System;
using System.Collections.Generic;
using NeuroLab.TemporalGames;

namespace NeuroLab.Games;

public sealed class FreeMeteor
{
    public float StartX { get; set; }
    public float StartY { get; set; }
    public float VelX { get; set; }
    public float VelY { get; set; }
    public float Radius { get; set; }
    public float SpinSpeed { get; set; }
    public float InitialAngle { get; set; }
    public float DelayFrames { get; set; }
    public int ShapeSeed { get; set; }
}

/// <summary>
/// Free-roaming 2D arcade meteorite-dodge game built natively for 103KNN.Temporal (K=3).
/// Meteors enter from ANY angle/diagonal across the screen (not rigid lanes), while leaving
/// 1 of 4 safe shelter zones clear. Three radar beacons (TOP, MID, BOT) flash before each wave;
/// ONLY their order and timing reveal which safe zone remains open.
/// Every 4th wave is a brief quiet cruise (0 SynOps).
/// </summary>
public sealed class NeuroMeteorEnvironment : IGameEnvironment
{
    public const int TotalFramesPerWave = 64;
    public const int DecisionFrame = 38;

    private readonly NeuroPulseGame _core = new(seed: 103);
    private readonly Random _visRng = new(4242);
    private readonly List<FreeMeteor> _meteors = new();
    private TemporalRoundResult? _lastResult;
    private int _frame;
    private int _waveIndex;
    private int _totalWins;
    private int _totalRounds;
    private bool _scoredThisWave;
    private bool _isSilenceWave;
    private float _shipX = 0.22f;
    private float _shipY = 0.50f;
    private float _targetShipX = 0.22f;
    private float _targetShipY = 0.50f;
    private float _scrollOffset;
    private float _laserTimer;
    private float _hitFlashTimer;

    // 4 distinct 2D safe shelter pockets (normalized arena coords)
    private static readonly (float X, float Y)[] SafeZones =
    {
        (0.18f, 0.20f), // Zone 1: Upper-Left
        (0.32f, 0.40f), // Zone 2: Mid-Upper
        (0.20f, 0.65f), // Zone 3: Mid-Lower
        (0.34f, 0.84f)  // Zone 4: Lower-Right-ish
    };

    public string Id => "meteor";
    public string DisplayName => "NeuroMeteor";
    public string Description => "[103KNN.Temporal K=3] Free-roaming diagonal meteor shower! Read the 3 radar beacon flashes (order + timing) to fly into the 1 clear safe pocket.";
    public int InputDim => _core.InputDim;
    public int OutputDim => _core.OutputDim;
    public string[] InputLabels { get; } = { "SYNC", "TOP", "MID", "BOT", "END" };
    public string[] ActionLabels { get; } = { "ZONE 1 (Early ↓)", "ZONE 2 (Late ↓)", "ZONE 3 (Early ↑)", "ZONE 4 (Late ↑)" };

    public double CurrentScore => _totalWins;
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }
    public NeuromorphicPackageKind PackageKind => NeuromorphicPackageKind.Core;

    // Visual & telemetry state
    public NeuroPulseGame Core => _core;
    public TemporalRoundResult? LastResult => _lastResult;
    public IReadOnlyList<FreeMeteor> Meteors => _meteors;
    public static (float X, float Y) GetSafeZone(int index) => SafeZones[Math.Clamp(index, 0, 3)];
    public int WaveFrame => _frame;
    public float WaveProgress => Math.Clamp(_frame / (float)TotalFramesPerWave, 0f, 1f);
    public float ImpactFraction => DecisionFrame / (float)TotalFramesPerWave;
    public float ShipX => _shipX;
    public float ShipY => _shipY;
    public float ScrollOffset => _scrollOffset;
    public bool LaserActive => _laserTimer > 0f;
    public bool IsImpactFlash => _scoredThisWave && _lastResult != null && !_lastResult.IsSilence;
    public float HitFlashIntensity => _hitFlashTimer;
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

    public void Reset(int? seed = null)
    {
        _frame = 0;
        StepCount = 0;
        IsEpisodeOver = false;
        _scoredThisWave = false;
        _hitFlashTimer = 0f;
        _laserTimer = 0f;

        _isSilenceWave = IncludeSilenceWaves && (_waveIndex % 4 == 3);
        _waveIndex++;
        _lastResult = _core.StepRound(train: false, shuffleTimes: ShuffleTimes, simulateSilence: _isSilenceWave);

        if (_lastResult != null && !_lastResult.IsSilence && _lastResult.PredictedK3 >= 0)
        {
            var sz = GetSafeZone(_lastResult.PredictedK3);
            _targetShipX = sz.X;
            _targetShipY = sz.Y;
            SpawnFreeMeteors(_lastResult.GameClass);
        }
        else
        {
            _targetShipX = 0.24f;
            _targetShipY = 0.50f;
            _meteors.Clear();
        }
    }

    private void SpawnFreeMeteors(int safeZoneIndex)
    {
        _meteors.Clear();
        var safe = GetSafeZone(safeZoneIndex);

        // 1) Three targeted meteors aimed squarely at the OTHER 3 zones (crossing them near DecisionFrame)
        for (int z = 0; z < 4; z++)
        {
            if (z == safeZoneIndex) continue;
            var target = GetSafeZone(z);
            float startX = 1.08f + (float)_visRng.NextDouble() * 0.14f;
            float startY = Math.Clamp(target.Y + (float)(_visRng.NextDouble() * 0.56 - 0.28), -0.06f, 1.06f);
            float framesToHit = DecisionFrame;
            _meteors.Add(new FreeMeteor
            {
                StartX = startX,
                StartY = startY,
                VelX = (target.X - startX) / framesToHit,
                VelY = (target.Y - startY) / framesToHit,
                Radius = 15f + (float)_visRng.NextDouble() * 6f,
                SpinSpeed = ((float)_visRng.NextDouble() * 0.18f + 0.08f) * (_visRng.Next(2) == 0 ? 1f : -1f),
                InitialAngle = (float)(_visRng.NextDouble() * Math.PI * 2.0),
                DelayFrames = 0f,
                ShapeSeed = _visRng.Next(1000)
            });
        }

        // 2) Five extra free-roaming diagonal meteors from arbitrary edges/angles (guaranteed to miss the safe zone!)
        int attempts = 0;
        while (_meteors.Count < 8 && attempts < 40)
        {
            attempts++;
            int edge = _visRng.Next(3); // 0=right, 1=top-right, 2=bottom-right
            float sx, sy, tx, ty;
            if (edge == 0)
            {
                sx = 1.12f;
                sy = (float)_visRng.NextDouble();
                tx = -0.15f;
                ty = (float)_visRng.NextDouble();
            }
            else if (edge == 1)
            {
                sx = 0.55f + (float)_visRng.NextDouble() * 0.55f;
                sy = -0.12f;
                tx = -0.10f + (float)_visRng.NextDouble() * 0.45f;
                ty = 1.15f;
            }
            else
            {
                sx = 0.55f + (float)_visRng.NextDouble() * 0.55f;
                sy = 1.12f;
                tx = -0.10f + (float)_visRng.NextDouble() * 0.45f;
                ty = -0.15f;
            }

            // Ensure trajectory never passes near the safe zone pocket
            float dx = tx - sx, dy = ty - sy;
            float lenSq = dx * dx + dy * dy;
            float tProj = Math.Clamp(((safe.X - sx) * dx + (safe.Y - sy) * dy) / Math.Max(lenSq, 1e-5f), 0f, 1f);
            float cx = sx + tProj * dx;
            float cy = sy + tProj * dy;
            float dist = MathF.Sqrt((cx - safe.X) * (cx - safe.X) + (cy - safe.Y) * (cy - safe.Y));
            if (dist < 0.14f) continue;

            float flight = 48f + (float)_visRng.NextDouble() * 20f;
            _meteors.Add(new FreeMeteor
            {
                StartX = sx,
                StartY = sy,
                VelX = dx / flight,
                VelY = dy / flight,
                Radius = 11f + (float)_visRng.NextDouble() * 8f,
                SpinSpeed = ((float)_visRng.NextDouble() * 0.22f + 0.06f) * (_visRng.Next(2) == 0 ? 1f : -1f),
                InitialAngle = (float)(_visRng.NextDouble() * Math.PI * 2.0),
                DelayFrames = (float)_visRng.NextDouble() * 10f,
                ShapeSeed = _visRng.Next(1000)
            });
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
        _scrollOffset = (_scrollOffset + 7.5f) % 100000f;
        if (_laserTimer > 0f) _laserTimer = Math.Max(0f, _laserTimer - 0.14f);
        if (_hitFlashTimer > 0f) _hitFlashTimer = Math.Max(0f, _hitFlashTimer - 0.07f);
        IsEpisodeOver = false;

        // Smooth 2D flight toward predicted safe shelter pocket
        float bob = _isSilenceWave ? MathF.Sin(_frame * 0.14f) * 0.018f : 0f;
        _shipX += (_targetShipX - _shipX) * 0.14f;
        _shipY += ((_targetShipY + bob) - _shipY) * 0.15f;

        if (!_isSilenceWave && _frame == 18)
            _laserTimer = 1.0f;

        if (_frame == DecisionFrame && !_scoredThisWave)
        {
            _scoredThisWave = true;
            if (_lastResult != null && !_lastResult.IsSilence)
            {
                _totalRounds++;
                bool won = _lastResult.PredictedK3 == _lastResult.GameClass;
                if (won) _totalWins++;
                _hitFlashTimer = 1.0f;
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
            var sz = GetSafeZone(_lastResult.PredictedK3);
            _targetShipX = sz.X;
            _targetShipY = sz.Y;
            _shipX = sz.X;
            _shipY = sz.Y;
            SpawnFreeMeteors(_lastResult.GameClass);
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
