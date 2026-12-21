using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

public sealed class LaserGate
{
    public float X { get; set; }
    public float GapCenterY { get; set; }
    public float GapHalfHeight { get; set; } = 0.135f;
    public bool Passed { get; set; }
}

/// <summary>
/// NeuroDrone: Autonomous cyber-drone flying through scrolling laser gates.
/// Watch the 103KNN SNN progress from immediate crashes to chaining dozens of gates.
/// </summary>
public sealed class DroneEnvironment : IGameEnvironment
{
    public const float DroneX = 0.24f;
    public const float DroneRadius = 0.024f;
    private const float GateSpacing = 0.42f;
    private const float GateWidth = 0.045f;

    private Random _rng = new(103);
    private float _prevGapErr;

    public string Id => "drone";
    public string DisplayName => "NeuroDrone";
    public string Description => "[103KNN.Temporal — K=3 multi-tau compartments] Autonomous cyber-drone flight: regulate thrust and hover to weave through scrolling laser gates.";
    public NeuromorphicPackageKind PackageKind => NeuromorphicPackageKind.Temporal;
    public int InputDim => 6;
    public int OutputDim => 3;

    public string[] InputLabels { get; } =
    {
        "DroneY", "VelY", "GateDistX", "GapDy", "NextGapDy", "InGap"
    };

    public string[] ActionLabels { get; } =
    {
        "Thrust Up", "Hover", "Drop"
    };

    public double CurrentScore { get; private set; }
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    public float DroneY { get; private set; } = 0.5f;
    public float VelY { get; private set; }
    public int LastAction { get; private set; } = 1;
    public int GatesCleared { get; private set; }
    public int BestGates { get; private set; }
    public bool Crashed { get; private set; }
    public string LastOutcomeSummary { get; private set; } = "Fly through gates";

    public List<LaserGate> Gates { get; } = new();
    public List<(float X, float Y)> Trail { get; } = new(24);

    public DroneEnvironment()
    {
        Reset(103);
    }

    public void Reset(int? seed = null)
    {
        if (seed.HasValue)
            _rng = new Random(seed.Value);

        DroneY = 0.5f;
        VelY = 0f;
        LastAction = 1;
        GatesCleared = 0;
        Crashed = false;
        StepCount = 0;
        CurrentScore = 0;
        IsEpisodeOver = false;

        Gates.Clear();
        Trail.Clear();
        Trail.Add((DroneX, DroneY));

        for (int i = 0; i < 3; i++)
        {
            Gates.Add(new LaserGate
            {
                X = 0.68f + i * GateSpacing,
                GapCenterY = 0.25f + (float)_rng.NextDouble() * 0.50f,
                GapHalfHeight = 0.135f
            });
        }

        _prevGapErr = MathF.Abs(Gates[0].GapCenterY - DroneY);
    }

    private (LaserGate? Next, LaserGate? Second) GetUpcomingGates()
    {
        LaserGate? first = null;
        LaserGate? second = null;
        foreach (var g in Gates)
        {
            if (g.X + GateWidth * 0.5f < DroneX - DroneRadius) continue;
            if (first == null) first = g;
            else { second = g; break; }
        }
        return (first, second);
    }

    public float[] GetState()
    {
        var (next, second) = GetUpcomingGates();
        float y = Math.Clamp(DroneY, 0f, 1f);
        // Full dynamic range for VelY in [-0.025, +0.025] -> [0, 1] (previously *8 only used [0.24, 0.76])
        float vy = 0.5f + Math.Clamp(VelY * 20.0f, -0.5f, 0.5f);
        float dist = next != null ? Math.Clamp((next.X - DroneX) / 0.70f, 0f, 1f) : 1f;
        float gapDy = next != null ? 0.5f + Math.Clamp((next.GapCenterY - DroneY) * 2.0f, -0.5f, 0.5f) : 0.5f;
        float nextGapDy = second != null ? 0.5f + Math.Clamp((second.GapCenterY - DroneY) * 2.0f, -0.5f, 0.5f) : gapDy;
        // Clearance margin inside the upcoming gate gap: 1.0 = centered, 0.5 = at lip, 0.0 = outside
        float gapClearance = next != null
            ? Math.Clamp(1.0f - MathF.Abs(next.GapCenterY - DroneY) / (next.GapHalfHeight * 2.0f), 0f, 1f)
            : 1f;

        return new[] { y, vy, dist, gapDy, nextGapDy, gapClearance };
    }

    public StepOutcome Step(int action)
    {
        if (IsEpisodeOver)
            return new StepOutcome(0f, true, GatesCleared >= 5, CurrentScore);

        StepCount++;
        LastAction = action;

        const float gravity = 0.0024f;
        if (action == 0)
            VelY -= 0.0056f; // Thrust Up
        else if (action == 1)
            VelY -= 0.0022f; // Hover (nearly cancels gravity)
        else
            VelY += 0.0018f; // Drop faster

        VelY = Math.Clamp(VelY + gravity, -0.032f, 0.032f);
        VelY *= 0.94f;
        DroneY += VelY;

        // Scroll trail left & add current point
        for (int i = 0; i < Trail.Count; i++)
            Trail[i] = (Trail[i].X - 0.014f, Trail[i].Y);
        Trail.Add((DroneX, DroneY));
        if (Trail.Count > 24)
            Trail.RemoveAt(0);

        float scrollSpeed = 0.013f + Math.Min(0.007f, GatesCleared * 0.0003f);
        foreach (var g in Gates)
            g.X -= scrollSpeed;

        if (Gates.Count > 0 && Gates[0].X < -0.08f)
        {
            Gates.RemoveAt(0);
            float lastX = Gates[^1].X;
            float halfGap = Math.Max(0.105f, 0.135f - GatesCleared * 0.0012f);
            Gates.Add(new LaserGate
            {
                X = lastX + GateSpacing,
                GapCenterY = 0.24f + (float)_rng.NextDouble() * 0.52f,
                GapHalfHeight = halfGap
            });
        }

        var (nextGate, _) = GetUpcomingGates();
        float gapErr = nextGate != null ? MathF.Abs(nextGate.GapCenterY - DroneY) : 0f;
        float reward = 0.08f + (_prevGapErr - gapErr) * 14f;
        _prevGapErr = gapErr;

        bool ended = false;
        bool success = false;

        // Check gate passing & collision
        foreach (var g in Gates)
        {
            if (!g.Passed && g.X < DroneX - GateWidth * 0.5f)
            {
                g.Passed = true;
                GatesCleared++;
                if (GatesCleared > BestGates) BestGates = GatesCleared;
                reward += 20f;
                LastOutcomeSummary = $"Cleared gate #{GatesCleared}";
            }

            if (MathF.Abs(g.X - DroneX) <= GateWidth * 0.5f + DroneRadius * 0.85f)
            {
                if (MathF.Abs(DroneY - g.GapCenterY) > g.GapHalfHeight - DroneRadius * 0.75f)
                {
                    ended = true;
                    Crashed = true;
                    success = GatesCleared >= 5;
                    reward -= 35f;
                    LastOutcomeSummary = $"Hit laser gate ({GatesCleared} cleared)";
                    break;
                }
            }
        }

        if (!ended && (DroneY <= 0.03f || DroneY >= 0.97f))
        {
            ended = true;
            Crashed = true;
            success = GatesCleared >= 5;
            reward -= 35f;
            LastOutcomeSummary = DroneY <= 0.03f
                ? $"Ceiling crash ({GatesCleared} cleared)"
                : $"Ground crash ({GatesCleared} cleared)";
        }

        CurrentScore += reward;
        IsEpisodeOver = ended;

        return new StepOutcome(reward, ended, success, CurrentScore);
    }

    public float[]? GetOracleTarget()
    {
        var (next, _) = GetUpcomingGates();
        float targetY = next != null ? next.GapCenterY : 0.5f;
        float desiredVy = Math.Clamp((targetY - DroneY) * 0.16f, -0.022f, 0.022f);

        int bestAction = 1; // Hover
        if (VelY > desiredVy + 0.0035f) bestAction = 0; // Thrust Up
        else if (VelY < desiredVy - 0.0035f) bestAction = 2; // Drop

        var target = new float[OutputDim];
        target[bestAction] = 1f;
        return target;
    }
}
