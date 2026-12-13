using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

public enum RacerTrackPreset
{
    Circuit,
    Technical,
    Oval,
    Random
}

public sealed class TrackHazardZone
{
    public float X { get; init; }
    public float Y { get; init; }
    public float Angle { get; init; }
    public float Radius { get; init; }
    public bool IsBoost { get; init; } // true = Turbo Boost Pad, false = Oil Slick
}

public sealed class RacerCar
{
    public int Id { get; init; }
    public string Name { get; init; } = "103KNN Racer";
    public string ColorHex { get; init; } = "#22D3EE";
    public bool IsAiAgent { get; init; } = true;
    public float X { get; set; }
    public float Y { get; set; }
    public float Angle { get; set; }
    public float AngularVel { get; set; }
    public float Speed { get; set; }
    public float[] RayDistances { get; } = new float[5];
    public List<(float X, float Y, bool Boosting, bool Sliding)> Trail { get; } = new();
    public int LapsCompleted { get; set; }
    public int LastSegmentIndex { get; set; }
    public int MaxSegmentReached { get; set; }
    public double TrackProgress { get; set; }
    public bool IsEliminated { get; set; }
    public bool FinishedLap { get; set; }
    public int BoostTicks { get; set; }
    public int OilTicks { get; set; }
    public int OffTrackCount { get; set; }
    public int LastLapSteps { get; set; }
    public int BestLapSteps { get; set; }
    public int CurrentLapStartStep { get; set; }
    public int BackwardSteps { get; set; }
    public float LastReward { get; set; }
}

/// <summary>
/// NeuroRacer: Single-car autonomous racing controlled by 103KNN.
/// Uses 5 forward/lateral raycast sensors + speed to navigate procedural circuits,
/// turbo boost pads, and oil slicks.
/// </summary>
public sealed class RacerEnvironment : IGameEnvironment
{
    public string Id => "racer";
    public string DisplayName => "NeuroRacer";
    public string Description => "Autonomous 103KNN racer: 5 lidar rays, turbos, oil slicks, and procedural tracks.";
    public NeuromorphicPackageKind PackageKind => NeuromorphicPackageKind.Tasks;
    public int InputDim => 6;
    public int OutputDim => 4;
    public string[] InputLabels => new[] { "Ray -60°", "Ray -30°", "Ray 0°", "Ray +30°", "Ray +60°", "Speed" };
    public string[] ActionLabels => new[] { "Accelerate", "Turn Left", "Turn Right", "Brake" };

    public const float TrackHalfWidth = 0.048f;
    public const float MaxRayDistance = 0.24f;
    public const float MaxSpeed = 0.0135f;
    public const float MinSpeed = 0.0032f;

    private static readonly float[] RayAnglesDeg = { -60f, -30f, 0f, 30f, 60f };

    private readonly List<(float X, float Y)> _waypoints = new();
    public IReadOnlyList<(float X, float Y)> Waypoints => _waypoints;

    private readonly List<RacerCar> _cars = new();
    public IReadOnlyList<RacerCar> Cars => _cars;

    private readonly List<TrackHazardZone> _zones = new();
    public IReadOnlyList<TrackHazardZone> Zones => _zones;

    public float CarX => _cars.Count > 0 ? _cars[0].X : 0.5f;
    public float CarY => _cars.Count > 0 ? _cars[0].Y : 0.5f;
    public float CarAngle => _cars.Count > 0 ? _cars[0].Angle : 0f;
    public float CarSpeed => _cars.Count > 0 ? _cars[0].Speed : 0f;
    public float[] LastRayDistances => _cars.Count > 0 ? _cars[0].RayDistances : new float[5];

    public int LapsCompleted { get; private set; }
    public int BestLaps { get; private set; }
    public double TrackProgress => _cars.Count > 0 ? _cars[0].TrackProgress : 0.0;
    public int LastLapSteps { get; private set; }
    public int BestLapSteps { get; private set; }
    public bool LapJustCompleted { get; private set; }
    public string LastLapSummary { get; private set; } = "Race in progress";

    private RacerTrackPreset _trackPreset = RacerTrackPreset.Circuit;
    public RacerTrackPreset TrackPreset
    {
        get => _trackPreset;
        set
        {
            if (_trackPreset != value)
            {
                _trackPreset = value;
                BuildTrack(_trackPreset);
                Reset();
            }
        }
    }

    public double CurrentScore
    {
        get
        {
            if (_cars.Count == 0) return 0.0;
            var car = _cars[0];
            return car.FinishedLap ? 100.0 : Math.Min(85.0, car.TrackProgress * 85.0);
        }
    }

    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    private Random _rng = new(103);

    public RacerEnvironment()
    {
        BuildTrack(_trackPreset);
        Reset();
    }

    private void BuildTrack(RacerTrackPreset preset)
    {
        _waypoints.Clear();
        int n = 112;

        double a2 = 0.08 + _rng.NextDouble() * 0.06;
        double a3 = 0.06 + _rng.NextDouble() * 0.07;
        double a4 = 0.03 + _rng.NextDouble() * 0.04;
        double p2 = _rng.NextDouble() * Math.PI * 2;
        double p3 = _rng.NextDouble() * Math.PI * 2;

        for (int i = 0; i < n; i++)
        {
            double t = 2.0 * Math.PI * i / n;
            double x, y;

            switch (preset)
            {
                case RacerTrackPreset.Oval:
                    x = 0.5 + 0.43 * Math.Cos(t);
                    y = 0.5 + 0.37 * Math.Sin(t);
                    break;

                case RacerTrackPreset.Technical:
                    x = 0.5 + (0.30 + 0.12 * Math.Cos(3 * t) + 0.04 * Math.Sin(5 * t)) * Math.Cos(t);
                    y = 0.5 + (0.30 + 0.11 * Math.Sin(2 * t) + 0.04 * Math.Cos(4 * t)) * Math.Sin(t);
                    break;

                case RacerTrackPreset.Random:
                    x = 0.5 + (0.30 + a2 * Math.Cos(2 * t + p2) + a3 * Math.Sin(3 * t + p3)) * Math.Cos(t);
                    y = 0.5 + (0.30 + a3 * Math.Sin(2 * t + p3) + a4 * Math.Cos(4 * t + p2)) * Math.Sin(t);
                    break;

                default: // Circuit
                    x = 0.5 + (0.32 + 0.10 * Math.Sin(2 * t) + 0.04 * Math.Cos(4 * t)) * Math.Cos(t);
                    y = 0.5 + (0.32 + 0.09 * Math.Cos(3 * t) + 0.04 * Math.Sin(5 * t)) * Math.Sin(t);
                    break;
            }

            _waypoints.Add(((float)Math.Clamp(x, 0.07, 0.93), (float)Math.Clamp(y, 0.07, 0.93)));
        }

        BuildHazardZones();
    }

    private void BuildHazardZones()
    {
        _zones.Clear();
        int count = _waypoints.Count;
        if (count < 20) return;

        int[] boostSegs = { count / 6, count * 2 / 5, count * 3 / 5, count * 5 / 6 };
        foreach (int seg in boostSegs)
        {
            var p0 = _waypoints[seg];
            var p1 = _waypoints[(seg + 1) % count];
            _zones.Add(new TrackHazardZone
            {
                X = p0.X,
                Y = p0.Y,
                Angle = MathF.Atan2(p1.Y - p0.Y, p1.X - p0.X),
                Radius = 0.026f,
                IsBoost = true
            });
        }

        int[] oilSegs = { count / 4, count / 2, count * 3 / 4 };
        foreach (int seg in oilSegs)
        {
            var p0 = _waypoints[seg];
            var p1 = _waypoints[(seg + 1) % count];
            float ang = MathF.Atan2(p1.Y - p0.Y, p1.X - p0.X);
            float side = ((seg % 2 == 0) ? 1f : -1f) * 0.018f;
            _zones.Add(new TrackHazardZone
            {
                X = p0.X - MathF.Sin(ang) * side,
                Y = p0.Y + MathF.Cos(ang) * side,
                Angle = ang,
                Radius = 0.022f,
                IsBoost = false
            });
        }
    }

    public void Reset(int? seed = null)
    {
        _rng = seed.HasValue ? new Random(seed.Value) : new Random(Environment.TickCount ^ 7919);
        if (_trackPreset == RacerTrackPreset.Random || _waypoints.Count < 2)
            BuildTrack(_trackPreset);

        _cars.Clear();
        int count = _waypoints.Count;
        int startSeg = 1 % count;
        var p0 = _waypoints[startSeg];
        var p1 = _waypoints[(startSeg + 1) % count];
        float ang = MathF.Atan2(p1.Y - p0.Y, p1.X - p0.X);

        _cars.Add(new RacerCar
        {
            Id = 0,
            Name = "103KNN Racer",
            ColorHex = "#22D3EE",
            IsAiAgent = true,
            X = p0.X,
            Y = p0.Y,
            Angle = ang,
            Speed = 0.0055f,
            LastSegmentIndex = startSeg,
            MaxSegmentReached = 0,
            TrackProgress = 0.0
        });

        StepCount = 0;
        LapJustCompleted = false;
        IsEpisodeOver = false;
        UpdateRaysForCar(_cars[0]);
    }

    private (float Dist, int SegIdx) DistanceToTrack(float px, float py)
    {
        float minDistSq = float.MaxValue;
        int bestSeg = 0;
        int count = _waypoints.Count;

        for (int i = 0; i < count; i++)
        {
            var a = _waypoints[i];
            var b = _waypoints[(i + 1) % count];
            float abx = b.X - a.X;
            float aby = b.Y - a.Y;
            float apx = px - a.X;
            float apy = py - a.Y;
            float abLenSq = abx * abx + aby * aby;
            float t = abLenSq > 1e-6f ? Math.Clamp((apx * abx + apy * aby) / abLenSq, 0f, 1f) : 0f;
            float cx = a.X + t * abx;
            float cy = a.Y + t * aby;
            float dx = px - cx;
            float dy = py - cy;
            float dSq = dx * dx + dy * dy;
            if (dSq < minDistSq)
            {
                minDistSq = dSq;
                bestSeg = i;
            }
        }

        return (MathF.Sqrt(minDistSq), bestSeg);
    }

    private float CastRayForCar(RacerCar car, float angleRad)
    {
        const int steps = 26;
        float stepSize = MaxRayDistance / steps;
        float cos = MathF.Cos(angleRad);
        float sin = MathF.Sin(angleRad);

        for (int s = 1; s <= steps; s++)
        {
            float d = s * stepSize;
            float rx = car.X + cos * d;
            float ry = car.Y + sin * d;
            if (rx < 0.01f || rx > 0.99f || ry < 0.01f || ry > 0.99f)
                return d;

            var (trackDist, _) = DistanceToTrack(rx, ry);
            if (trackDist > TrackHalfWidth)
                return d;
        }
        return MaxRayDistance;
    }

    private void UpdateRaysForCar(RacerCar car)
    {
        for (int i = 0; i < RayAnglesDeg.Length; i++)
        {
            float rad = car.Angle + RayAnglesDeg[i] * (MathF.PI / 180f);
            car.RayDistances[i] = CastRayForCar(car, rad);
        }
    }

    public float[] GetState()
    {
        if (_cars.Count == 0) return new float[InputDim];
        var car = _cars[0];
        UpdateRaysForCar(car);
        return new[]
        {
            Math.Clamp(car.RayDistances[0] / MaxRayDistance, 0f, 1f),
            Math.Clamp(car.RayDistances[1] / MaxRayDistance, 0f, 1f),
            Math.Clamp(car.RayDistances[2] / MaxRayDistance, 0f, 1f),
            Math.Clamp(car.RayDistances[3] / MaxRayDistance, 0f, 1f),
            Math.Clamp(car.RayDistances[4] / MaxRayDistance, 0f, 1f),
            Math.Clamp(car.Speed / MaxSpeed, 0f, 1f)
        };
    }

    public float[]? GetOracleTarget()
    {
        if (_cars.Count == 0) return null;
        var car = _cars[0];
        if (car.IsEliminated || car.FinishedLap)
            return new[] { 0f, 0f, 0f, 1f };

        var (_, segIdx) = DistanceToTrack(car.X, car.Y);
        var lookahead = _waypoints[(segIdx + 3) % _waypoints.Count];
        float desiredAngle = MathF.Atan2(lookahead.Y - car.Y, lookahead.X - car.X);
        float diff = NormalizeAngle(desiredAngle - car.Angle);

        if (diff < -0.13f) return new[] { 0f, 1f, 0f, 0f }; // Turn Left
        if (diff > 0.13f) return new[] { 0f, 0f, 1f, 0f };  // Turn Right
        if (car.RayDistances[2] < MaxRayDistance * 0.42f && car.Speed > MinSpeed * 2f)
            return new[] { 0f, 0f, 0f, 1f };                // Brake before tight corner
        return new[] { 1f, 0f, 0f, 0f };                    // Accelerate straight
    }

    private static float NormalizeAngle(float a)
    {
        while (a > MathF.PI) a -= 2f * MathF.PI;
        while (a < -MathF.PI) a += 2f * MathF.PI;
        return a;
    }

    private void ApplyCarAction(RacerCar car, int action)
    {
        if (car.IsEliminated || car.FinishedLap) return;

        float turnImpulse = car.OilTicks > 0 ? 0.036f : 0.068f;
        float angularDamping = car.OilTicks > 0 ? 0.84f : 0.50f;
        float topSpeed = car.BoostTicks > 0 ? MaxSpeed * 1.45f : (car.OilTicks > 0 ? MaxSpeed * 0.65f : MaxSpeed);

        switch (action)
        {
            case 0:
                car.Speed = Math.Min(topSpeed, car.Speed + 0.0011f);
                break;
            case 1:
                car.AngularVel -= turnImpulse;
                break;
            case 2:
                car.AngularVel += turnImpulse;
                break;
            case 3:
                car.Speed = Math.Max(MinSpeed, car.Speed - 0.0016f);
                break;
        }

        car.AngularVel = Math.Clamp(car.AngularVel, -0.14f, 0.14f);
        car.Angle += car.AngularVel;
        car.AngularVel *= angularDamping;

        if (car.BoostTicks > 0)
        {
            car.BoostTicks--;
            car.Speed = Math.Min(topSpeed, Math.Max(car.Speed, MaxSpeed * 1.25f));
        }
        if (car.OilTicks > 0)
        {
            car.OilTicks--;
            car.Speed = Math.Min(car.Speed, MaxSpeed * 0.65f);
        }

        if (car.Trail.Count >= 18) car.Trail.RemoveAt(0);
        car.Trail.Add((car.X, car.Y, car.BoostTicks > 0, car.OilTicks > 0 || MathF.Abs(car.AngularVel) > 0.075f));

        car.X += MathF.Cos(car.Angle) * car.Speed;
        car.Y += MathF.Sin(car.Angle) * car.Speed;
    }

    private void UpdateCarLapProgress(RacerCar car, int segIdx, int count, ref float reward)
    {
        int deltaSeg = (segIdx - car.LastSegmentIndex + count) % count;
        if (deltaSeg > 0 && deltaSeg < count / 2)
        {
            car.BackwardSteps = 0;
            reward += 0.30f + 0.35f * ((float)segIdx / count);
            if (StepCount > 45 &&
                car.LastSegmentIndex > count * 0.80 &&
                segIdx < count * 0.20 &&
                car.MaxSegmentReached > count * 0.80)
            {
                LapsCompleted++;
                car.LapsCompleted = LapsCompleted;
                car.FinishedLap = true;
                LastLapSteps = StepCount - car.CurrentLapStartStep;
                car.LastLapSteps = LastLapSteps;
                car.CurrentLapStartStep = StepCount;
                if (LapsCompleted > BestLaps) BestLaps = LapsCompleted;
                if (BestLapSteps == 0 || LastLapSteps < BestLapSteps)
                    BestLapSteps = LastLapSteps;

                reward += 15f;
                LapJustCompleted = true;
                LastLapSummary = $"🏁 Finished lap in {LastLapSteps} steps!";
            }
            if (segIdx > car.MaxSegmentReached) car.MaxSegmentReached = segIdx;
            car.LastSegmentIndex = segIdx;
        }
        else if (deltaSeg > count / 2)
        {
            car.BackwardSteps++;
            reward -= 2.5f;
            if (car.BackwardSteps >= 10)
            {
                car.IsEliminated = true;
                car.Speed = 0f;
                reward = -10.0f + 8.5f * (float)car.TrackProgress;
            }
        }

        car.TrackProgress = car.FinishedLap ? 1.0 : (double)car.MaxSegmentReached / count;
    }

    public StepOutcome Step(int action)
    {
        StepCount++;
        LapJustCompleted = false;

        var car = _cars[0];
        if (car.IsEliminated || car.FinishedLap)
            return new StepOutcome(car.LastReward, true, car.FinishedLap, CurrentScore);

        ApplyCarAction(car, action);

        foreach (var z in _zones)
        {
            float dx = car.X - z.X;
            float dy = car.Y - z.Y;
            if (dx * dx + dy * dy <= z.Radius * z.Radius)
            {
                if (z.IsBoost) car.BoostTicks = 18;
                else car.OilTicks = 16;
            }
        }

        UpdateRaysForCar(car);
        var (distFromCenter, segIdx) = DistanceToTrack(car.X, car.Y);

        if (distFromCenter > TrackHalfWidth || car.X < 0.01f || car.X > 0.99f || car.Y < 0.01f || car.Y > 0.99f)
        {
            car.IsEliminated = true;
            car.Speed = 0f;
            car.OffTrackCount++;
            car.LastReward = -10.0f + 8.5f * (float)car.TrackProgress;
            IsEpisodeOver = true;
            return new StepOutcome(car.LastReward, true, false, CurrentScore);
        }

        // Pure progress & speed reward (let discounted return G_t learn cornering naturally)
        float reward = -0.02f + 0.14f * (car.Speed / MaxSpeed);
        if (distFromCenter > TrackHalfWidth * 0.78f)
            reward -= 0.18f;

        UpdateCarLapProgress(car, segIdx, _waypoints.Count, ref reward);
        car.LastReward = reward;

        if (car.FinishedLap || car.IsEliminated || StepCount >= 1800)
        {
            IsEpisodeOver = true;
            return new StepOutcome(car.LastReward, true, car.FinishedLap, CurrentScore);
        }

        return new StepOutcome(car.LastReward, false, false, CurrentScore);
    }
}
