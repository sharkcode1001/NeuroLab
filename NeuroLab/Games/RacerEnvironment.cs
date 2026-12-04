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

public sealed class CollisionSpark
{
    public float X { get; init; }
    public float Y { get; init; }
    public int TicksLeft { get; set; }
}

public sealed class RacerCar
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string ColorHex { get; init; } = "#22D3EE";
    public bool IsAiAgent { get; init; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Angle { get; set; }
    public float Speed { get; set; }
    public float BumpVx { get; set; }
    public float BumpVy { get; set; }
    public float[] RayDistances { get; } = new float[5];
    public float RivalAheadSignal { get; set; }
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
    public int Position { get; set; } = 1;
    public int FinishOrder { get; set; }
    public int TotalPoints { get; set; }
    public int LastRacePoints { get; set; }
    public double TotalRaceProgress => LapsCompleted + TrackProgress;
}

/// <summary>
/// NeuroRacer: 3 independent 103KNN neural networks competing on a large circuit.
/// Each lap is 1 episode: eliminated cars wait for the remaining cars to finish before all restart together.
/// Includes Turbo Boost pads, Oil slicks, car-to-car collisions with sparks, and procedural tracks.
/// </summary>
public sealed class RacerEnvironment : IGameEnvironment
{
    public string Id => "racer";
    public string DisplayName => "NeuroRacer";
    public string Description => "3 Redes 103KNN por vuelta: turbos, aceite, choques y pista procedural.";
    public int InputDim => 7;
    public int OutputDim => 4;
    public string[] InputLabels => new[] { "Ray -60°", "Ray -30°", "Ray 0°", "Ray +30°", "Ray +60°", "Speed", "Rival" };
    public string[] ActionLabels => new[] { "Acelerar", "Girar Izq", "Girar Der", "Frenar" };

    public const float TrackHalfWidth = 0.062f;
    public const float MaxRayDistance = 0.26f;
    public const float MaxSpeed = 0.0110f;
    public const float MinSpeed = 0.0028f;
    public const float CarRadius = 0.015f;

    private static readonly float[] RayAnglesDeg = { -60f, -30f, 0f, 30f, 60f };

    private readonly List<(float X, float Y)> _waypoints = new();
    public IReadOnlyList<(float X, float Y)> Waypoints => _waypoints;

    private readonly List<RacerCar> _cars = new();
    public IReadOnlyList<RacerCar> Cars => _cars;

    private readonly List<TrackHazardZone> _zones = new();
    public IReadOnlyList<TrackHazardZone> Zones => _zones;

    private readonly List<CollisionSpark> _sparks = new();
    public IReadOnlyList<CollisionSpark> Sparks => _sparks;

    private readonly int[] _championshipPoints = new int[3];
    private readonly int[] _lastRacePoints = new int[3];
    private int _finishCounter;

    // Convenience properties bound to Primary Car (Cars[0])
    public float CarX => _cars.Count > 0 ? _cars[0].X : 0.5f;
    public float CarY => _cars.Count > 0 ? _cars[0].Y : 0.5f;
    public float CarAngle => _cars.Count > 0 ? _cars[0].Angle : 0f;
    public float CarSpeed => _cars.Count > 0 ? _cars[0].Speed : 0f;
    public float[] LastRayDistances => _cars.Count > 0 ? _cars[0].RayDistances : new float[5];

    public int LapsCompleted => _cars.Count > 0 ? _cars[0].LapsCompleted : 0;
    public int BestLaps { get; private set; }
    public double TrackProgress => _cars.Count > 0 ? _cars[0].TrackProgress : 0.0;
    public int LastLapSteps => _cars.Count > 0 ? _cars[0].LastLapSteps : 0;
    public int BestLapSteps { get; private set; }
    public int AiPosition => _cars.Count > 0 ? _cars[0].Position : 1;
    public bool LapJustCompleted { get; private set; }
    public string LastLapSummary { get; private set; } = "Carrera en curso";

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

    public double CurrentScore => LapsCompleted * 100.0 + TrackProgress * 100.0;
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
        int n = 112; // Large, smooth, high-resolution circuit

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

                default: // Circuit (Large Grand Prix layout)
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

        // 4 Turbo Boost Pads + 3 Oil Slicks distributed around the circuit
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
        _sparks.Clear();
        _finishCounter = 0;
        int count = _waypoints.Count;

        // Staggered 3-car starting grid just after segment 0 (so all start at ~1-3% progress, never 98%)
        var specs = new[]
        {
            (Id: 0, Name: "Red #1 (Cyan)", Color: "#22D3EE", IsAi: true,  SegOffset: 2, LatOffset: -0.020f),
            (Id: 1, Name: "Red #2 (Rojo)", Color: "#F43F5E", IsAi: false, SegOffset: 1, LatOffset:  0.020f),
            (Id: 2, Name: "Red #3 (Ámbar)", Color: "#F59E0B", IsAi: false, SegOffset: 0, LatOffset: -0.015f)
        };

        foreach (var s in specs)
        {
            int seg = s.SegOffset % count;
            var p0 = _waypoints[seg];
            var p1 = _waypoints[(seg + 1) % count];
            float ang = MathF.Atan2(p1.Y - p0.Y, p1.X - p0.X);
            float perpX = -MathF.Sin(ang);
            float perpY = MathF.Cos(ang);

            _cars.Add(new RacerCar
            {
                Id = s.Id,
                Name = s.Name,
                ColorHex = s.Color,
                IsAiAgent = s.IsAi,
                X = p0.X + perpX * s.LatOffset,
                Y = p0.Y + perpY * s.LatOffset,
                Angle = ang,
                Speed = 0.0055f,
                LastSegmentIndex = seg,
                MaxSegmentReached = 0,
                TrackProgress = 0.0,
                Position = s.Id + 1,
                TotalPoints = _championshipPoints[s.Id],
                LastRacePoints = _lastRacePoints[s.Id]
            });
        }

        StepCount = 0;
        LapJustCompleted = false;
        IsEpisodeOver = false;
        foreach (var c in _cars) UpdateRaysForCar(c);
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

    private (float Dist, bool HitRival) CastRayForCar(RacerCar car, float angleRad)
    {
        const int steps = 20;
        float stepSize = MaxRayDistance / steps;
        float cos = MathF.Cos(angleRad);
        float sin = MathF.Sin(angleRad);

        for (int s = 1; s <= steps; s++)
        {
            float d = s * stepSize;
            float rx = car.X + cos * d;
            float ry = car.Y + sin * d;
            if (rx < 0.01f || rx > 0.99f || ry < 0.01f || ry > 0.99f)
                return (d, false);
            var (trackDist, _) = DistanceToTrack(rx, ry);
            if (trackDist > TrackHalfWidth)
                return (d, false);

            foreach (var other in _cars)
            {
                if (other.Id == car.Id || other.IsEliminated) continue;
                float dx = rx - other.X;
                float dy = ry - other.Y;
                if (dx * dx + dy * dy <= CarRadius * CarRadius)
                    return (d, true);
            }
        }
        return (MaxRayDistance, false);
    }

    private void UpdateRaysForCar(RacerCar car)
    {
        float rivalSig = 0f;
        for (int i = 0; i < RayAnglesDeg.Length; i++)
        {
            float rad = car.Angle + RayAnglesDeg[i] * (MathF.PI / 180f);
            var (dist, hitRival) = CastRayForCar(car, rad);
            car.RayDistances[i] = dist;
            if (hitRival)
            {
                float prox = 1f - Math.Clamp(dist / MaxRayDistance, 0f, 1f);
                if (prox > rivalSig) rivalSig = prox;
            }
        }
        car.RivalAheadSignal = rivalSig;
    }

    public float[] GetState() => GetStateForCar(0);

    public float[] GetStateForCar(int carIndex)
    {
        var car = _cars[carIndex];
        UpdateRaysForCar(car);
        return new[]
        {
            Math.Clamp(car.RayDistances[0] / MaxRayDistance, 0f, 1f),
            Math.Clamp(car.RayDistances[1] / MaxRayDistance, 0f, 1f),
            Math.Clamp(car.RayDistances[2] / MaxRayDistance, 0f, 1f),
            Math.Clamp(car.RayDistances[3] / MaxRayDistance, 0f, 1f),
            Math.Clamp(car.RayDistances[4] / MaxRayDistance, 0f, 1f),
            Math.Clamp(car.Speed / MaxSpeed, 0f, 1f),
            car.RivalAheadSignal
        };
    }

    public float[]? GetOracleTarget() => GetOracleTargetForCar(0);

    public float[]? GetOracleTargetForCar(int carIndex)
    {
        var car = _cars[carIndex];
        if (car.IsEliminated || car.FinishedLap)
            return new[] { 0f, 0f, 0f, 1f };

        var (_, segIdx) = DistanceToTrack(car.X, car.Y);
        var lookahead = _waypoints[(segIdx + 3) % _waypoints.Count];
        float desiredAngle = MathF.Atan2(lookahead.Y - car.Y, lookahead.X - car.X);
        float diff = NormalizeAngle(desiredAngle - car.Angle);

        if (diff < -0.13f) return new[] { 0f, 1f, 0f, 0f }; // Turn Left
        if (diff > 0.13f) return new[] { 0f, 0f, 1f, 0f };  // Turn Right
        if (car.RayDistances[2] < MaxRayDistance * 0.42f && car.Speed > MinSpeed * 2f)
            return new[] { 0f, 0f, 0f, 1f };                // Brake before tight turn / car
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

        float turnRate = car.OilTicks > 0 ? 0.055f : 0.11f;
        float topSpeed = car.BoostTicks > 0 ? MaxSpeed * 1.45f : (car.OilTicks > 0 ? MaxSpeed * 0.65f : MaxSpeed);

        switch (action)
        {
            case 0:
                car.Speed = Math.Min(topSpeed, car.Speed + 0.0011f);
                break;
            case 1:
                car.Angle -= turnRate;
                break;
            case 2:
                car.Angle += turnRate;
                break;
            case 3:
                car.Speed = Math.Max(MinSpeed, car.Speed - 0.0016f);
                break;
        }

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

        car.X += MathF.Cos(car.Angle) * car.Speed + car.BumpVx;
        car.Y += MathF.Sin(car.Angle) * car.Speed + car.BumpVy;
        car.BumpVx *= 0.80f;
        car.BumpVy *= 0.80f;
    }

    private void UpdateCarLapProgress(RacerCar car, int segIdx, int count, ref float reward)
    {
        int deltaSeg = (segIdx - car.LastSegmentIndex + count) % count;
        if (deltaSeg > 0 && deltaSeg < count / 2)
        {
            car.BackwardSteps = 0;
            reward += 0.35f;
            if (StepCount > 45 &&
                car.LastSegmentIndex > count * 0.80 &&
                segIdx < count * 0.20 &&
                car.MaxSegmentReached > count * 0.80)
            {
                car.LapsCompleted++;
                car.FinishedLap = true;
                car.FinishOrder = ++_finishCounter;
                car.LastLapSteps = StepCount - car.CurrentLapStartStep;
                car.CurrentLapStartStep = StepCount;
                if (car.BestLapSteps == 0 || car.LastLapSteps < car.BestLapSteps)
                    car.BestLapSteps = car.LastLapSteps;
                reward += 15f;

                if (car.IsAiAgent)
                {
                    if (car.LapsCompleted > BestLaps) BestLaps = car.LapsCompleted;
                    if (BestLapSteps == 0 || car.LastLapSteps < BestLapSteps)
                        BestLapSteps = car.LastLapSteps;
                }

                LapJustCompleted = true;
                LastLapSummary = $"🏁 {car.Name} cruzó la meta en {car.LastLapSteps} pasos!";
            }
            if (segIdx > car.MaxSegmentReached) car.MaxSegmentReached = segIdx;
            car.LastSegmentIndex = segIdx;
        }
        else if (deltaSeg > count / 2)
        {
            // Strong penalty for driving backward on the track
            car.BackwardSteps++;
            reward -= 2.5f;
            if (car.BackwardSteps >= 10)
            {
                car.IsEliminated = true;
                car.Speed = 0f;
                reward = -10f;
            }
        }

        car.TrackProgress = car.FinishedLap ? 1.0 : (double)car.MaxSegmentReached / count;
    }

    public StepOutcome Step(int action) => StepAll(action, 0, 0);

    public StepOutcome StepAll(int action0, int action1, int action2)
    {
        StepCount++;
        LapJustCompleted = false;

        // Age collision sparks
        for (int s = _sparks.Count - 1; s >= 0; s--)
        {
            _sparks[s].TicksLeft--;
            if (_sparks[s].TicksLeft <= 0) _sparks.RemoveAt(s);
        }

        int[] actions = { action0, action1, action2 };
        for (int i = 0; i < _cars.Count; i++)
        {
            ApplyCarAction(_cars[i], actions[i]);
        }

        // Car-to-Car Collision & Bump-Off-Track Physics
        const float minCarDist = CarRadius * 2f;
        for (int i = 0; i < _cars.Count; i++)
        {
            for (int j = i + 1; j < _cars.Count; j++)
            {
                var a = _cars[i];
                var b = _cars[j];
                if (a.IsEliminated || b.IsEliminated || a.FinishedLap || b.FinishedLap) continue;

                float dx = b.X - a.X;
                float dy = b.Y - a.Y;
                float distSq = dx * dx + dy * dy;
                if (distSq < minCarDist * minCarDist && distSq > 1e-8f)
                {
                    float dist = MathF.Sqrt(distSq);
                    float nx = dx / dist;
                    float ny = dy / dist;
                    float overlap = (minCarDist - dist) * 0.55f;

                    a.X -= nx * overlap;
                    a.Y -= ny * overlap;
                    b.X += nx * overlap;
                    b.Y += ny * overlap;

                    const float bumpImpulse = 0.0095f;
                    a.BumpVx -= nx * bumpImpulse;
                    a.BumpVy -= ny * bumpImpulse;
                    b.BumpVx += nx * bumpImpulse;
                    b.BumpVy += ny * bumpImpulse;

                    a.Speed *= 0.92f;
                    b.Speed *= 0.92f;

                    _sparks.Add(new CollisionSpark
                    {
                        X = (a.X + b.X) * 0.5f,
                        Y = (a.Y + b.Y) * 0.5f,
                        TicksLeft = 10
                    });
                }
            }
        }

        int count = _waypoints.Count;
        int activeCars = 0;

        for (int i = 0; i < _cars.Count; i++)
        {
            var car = _cars[i];
            if (car.IsEliminated || car.FinishedLap) continue;

            // Check Boost & Oil Zones (physical speed/steering effects only, no direct reward bonus)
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

            var (distFromCenter, segIdx) = DistanceToTrack(car.X, car.Y);

            if (distFromCenter > TrackHalfWidth || car.X < 0.01f || car.X > 0.99f || car.Y < 0.01f || car.Y > 0.99f)
            {
                // Off-track: eliminate ONLY this car for the current lap/episode; it waits for the rest!
                car.IsEliminated = true;
                car.Speed = 0f;
                car.OffTrackCount++;
                car.LastReward = -10f;
            }
            else
            {
                float reward = 0.05f + 0.15f * (car.Speed / MaxSpeed);
                UpdateCarLapProgress(car, segIdx, count, ref reward);
                car.LastReward = reward;
            }

            if (!car.IsEliminated && !car.FinishedLap)
                activeCars++;

            UpdateRaysForCar(car);
        }

        // Compute race standings (1st, 2nd, 3rd)
        for (int i = 0; i < _cars.Count; i++)
        {
            int pos = 1;
            for (int j = 0; j < _cars.Count; j++)
            {
                if (i != j && _cars[j].TotalRaceProgress > _cars[i].TotalRaceProgress)
                    pos++;
            }
            _cars[i].Position = pos;
        }

        // Each lap is 1 episode: episode ends ONLY when all 3 cars have finished the lap or been eliminated!
        if (activeCars == 0 || StepCount >= 1800)
        {
            foreach (var car in _cars)
            {
                int pts = car.FinishedLap ? (car.FinishOrder switch { 1 => 10, 2 => 6, _ => 3 }) : 0;
                _lastRacePoints[car.Id] = pts;
                _championshipPoints[car.Id] += pts;
                car.LastRacePoints = pts;
                car.TotalPoints = _championshipPoints[car.Id];
            }
            IsEpisodeOver = true;
            return new StepOutcome(_cars[0].LastReward, true, _cars[0].FinishedLap, CurrentScore);
        }

        return new StepOutcome(_cars[0].LastReward, false, _cars[0].FinishedLap, CurrentScore);
    }
}
