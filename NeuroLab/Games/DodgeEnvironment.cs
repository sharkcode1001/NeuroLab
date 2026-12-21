using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

public sealed class DodgeBolt
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float Radius { get; set; } = 0.018f;
}

/// <summary>
/// NeuroDodge: Real-time projectile evasion & energy orb collection arena.
/// Watch the 103KNN SNN progress from immediate hits to fluid dodging and orb foraging.
/// </summary>
public sealed class DodgeEnvironment : IGameEnvironment
{
    public const int MaxSteps = 450;
    public const float PlayerRadius = 0.026f;
    private const float PlayerSpeed = 0.022f;

    private Random _rng = new(103);
    private float _prevOrbDist;

    public string Id => "dodge";
    public string DisplayName => "NeuroDodge";
    public string Description => "[103KNN.Neuromorphic.Core — Event-Driven CE+Adam mini-batch] Real-time projectile evasion: weave through incoming plasma bolts while collecting glowing energy orbs.";
    public NeuromorphicPackageKind PackageKind => NeuromorphicPackageKind.EventCore;
    public int InputDim => 8;
    public int OutputDim => 5;

    public string[] InputLabels { get; } =
    {
        "OrbDx", "OrbDy", "Threat1Dx", "Threat1Dy", "Threat1Dist", "Threat2Dist", "WallX", "WallY"
    };

    public string[] ActionLabels { get; } =
    {
        "Stay", "Up", "Down", "Left", "Right"
    };

    public double CurrentScore { get; private set; }
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    public float PlayerX { get; private set; }
    public float PlayerY { get; private set; }
    public float OrbX { get; private set; }
    public float OrbY { get; private set; }

    public int OrbsCollected { get; private set; }
    public int BestOrbs { get; private set; }
    public int WavesCleared { get; private set; }
    public bool HitByBolt { get; private set; }
    public string LastOutcomeSummary { get; private set; } = "Weave & collect";

    public List<DodgeBolt> Bolts { get; } = new();
    public List<(float X, float Y)> Trail { get; } = new(24);

    public DodgeEnvironment()
    {
        Reset(103);
    }

    public void Reset(int? seed = null)
    {
        if (seed.HasValue)
            _rng = new Random(seed.Value);

        PlayerX = 0.5f;
        PlayerY = 0.5f;
        SpawnOrb();

        Bolts.Clear();
        Trail.Clear();
        Trail.Add((PlayerX, PlayerY));

        OrbsCollected = 0;
        HitByBolt = false;
        StepCount = 0;
        CurrentScore = 0;
        IsEpisodeOver = false;

        // Spawn 4 initial bolts from edges
        for (int i = 0; i < 4; i++)
            SpawnBolt();

        _prevOrbDist = Dist(PlayerX, PlayerY, OrbX, OrbY);
    }

    private void SpawnOrb()
    {
        OrbX = 0.14f + (float)_rng.NextDouble() * 0.72f;
        OrbY = 0.14f + (float)_rng.NextDouble() * 0.72f;
    }

    private void SpawnBolt()
    {
        int edge = _rng.Next(4);
        float x = 0f, y = 0f;
        switch (edge)
        {
            case 0: x = (float)_rng.NextDouble(); y = 0.02f; break;
            case 1: x = 0.98f; y = (float)_rng.NextDouble(); break;
            case 2: x = (float)_rng.NextDouble(); y = 0.98f; break;
            default: x = 0.02f; y = (float)_rng.NextDouble(); break;
        }

        // Aim roughly toward player with slight angular spread
        float tx = PlayerX + ((float)_rng.NextDouble() - 0.5f) * 0.30f;
        float ty = PlayerY + ((float)_rng.NextDouble() - 0.5f) * 0.30f;
        float dx = tx - x;
        float dy = ty - y;
        float len = MathF.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
        float speed = 0.011f + Math.Min(0.009f, StepCount * 0.00002f) + (float)_rng.NextDouble() * 0.004f;

        Bolts.Add(new DodgeBolt
        {
            X = x,
            Y = y,
            Vx = dx / len * speed,
            Vy = dy / len * speed,
            Radius = 0.017f
        });
    }

    private static float Dist(float x1, float y1, float x2, float y2)
    {
        float dx = x2 - x1;
        float dy = y2 - y1;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private (DodgeBolt? First, float Dist1, float Dist2) FindClosestThreats(float px, float py)
    {
        DodgeBolt? first = null;
        float d1 = 1.5f, d2 = 1.5f;

        foreach (var b in Bolts)
        {
            float d = Dist(px, py, b.X, b.Y);
            if (d < d1)
            {
                d2 = d1;
                d1 = d;
                first = b;
            }
            else if (d < d2)
            {
                d2 = d;
            }
        }

        return (first, d1, d2);
    }

    public float[] GetState()
    {
        float orbDx = 0.5f + Math.Clamp((OrbX - PlayerX) * 1.4f, -0.5f, 0.5f);
        float orbDy = 0.5f + Math.Clamp((OrbY - PlayerY) * 1.4f, -0.5f, 0.5f);

        var (t1, d1, d2) = FindClosestThreats(PlayerX, PlayerY);
        float t1Dx = t1 != null ? 0.5f + Math.Clamp((t1.X - PlayerX) * 2.2f, -0.5f, 0.5f) : 0.5f;
        float t1Dy = t1 != null ? 0.5f + Math.Clamp((t1.Y - PlayerY) * 2.2f, -0.5f, 0.5f) : 0.5f;
        float t1Dist = Math.Clamp(d1 / 0.45f, 0f, 1f);
        float t2Dist = Math.Clamp(d2 / 0.45f, 0f, 1f);

        float wallX = Math.Clamp(MathF.Min(PlayerX, 1f - PlayerX) * 2f, 0f, 1f);
        float wallY = Math.Clamp(MathF.Min(PlayerY, 1f - PlayerY) * 2f, 0f, 1f);

        return new[] { orbDx, orbDy, t1Dx, t1Dy, t1Dist, t2Dist, wallX, wallY };
    }

    public StepOutcome Step(int action)
    {
        if (IsEpisodeOver)
            return new StepOutcome(0f, true, !HitByBolt || OrbsCollected >= 5, CurrentScore);

        StepCount++;

        switch (action)
        {
            case 1: PlayerY -= PlayerSpeed; break;
            case 2: PlayerY += PlayerSpeed; break;
            case 3: PlayerX -= PlayerSpeed; break;
            case 4: PlayerX += PlayerSpeed; break;
        }

        PlayerX = Math.Clamp(PlayerX, 0.05f, 0.95f);
        PlayerY = Math.Clamp(PlayerY, 0.05f, 0.95f);

        Trail.Add((PlayerX, PlayerY));
        if (Trail.Count > 18)
            Trail.RemoveAt(0);

        // Move bolts and remove out-of-bounds
        for (int i = Bolts.Count - 1; i >= 0; i--)
        {
            var b = Bolts[i];
            b.X += b.Vx;
            b.Y += b.Vy;
            if (b.X < -0.04f || b.X > 1.04f || b.Y < -0.04f || b.Y > 1.04f)
                Bolts.RemoveAt(i);
        }

        int desiredBolts = Math.Min(14, 5 + StepCount / 45);
        if (Bolts.Count < desiredBolts && StepCount % 9 == 0)
            SpawnBolt();

        float orbDist = Dist(PlayerX, PlayerY, OrbX, OrbY);
        float reward = 0.05f + (_prevOrbDist - orbDist) * 18f;
        _prevOrbDist = orbDist;

        if (orbDist <= PlayerRadius + 0.025f)
        {
            OrbsCollected++;
            if (OrbsCollected > BestOrbs) BestOrbs = OrbsCollected;
            reward += 15f;
            SpawnOrb();
            _prevOrbDist = Dist(PlayerX, PlayerY, OrbX, OrbY);
        }

        var (_, nearestDist, _) = FindClosestThreats(PlayerX, PlayerY);
        if (nearestDist < 0.09f)
            reward -= 0.25f;

        bool ended = false;
        bool success = false;

        if (nearestDist <= PlayerRadius + 0.014f)
        {
            ended = true;
            HitByBolt = true;
            success = OrbsCollected >= 5;
            reward -= 35f;
            LastOutcomeSummary = $"Hit at step {StepCount} ({OrbsCollected} orbs)";
        }
        else if (StepCount >= MaxSteps)
        {
            ended = true;
            success = true;
            WavesCleared++;
            reward += 50f;
            LastOutcomeSummary = $"Wave cleared! ({OrbsCollected} orbs)";
        }

        CurrentScore += reward;
        IsEpisodeOver = ended;

        return new StepOutcome(reward, ended, success, CurrentScore);
    }

    public float[]? GetOracleTarget()
    {
        ReadOnlySpan<(int Action, float Dx, float Dy)> candidates = stackalloc (int, float, float)[]
        {
            (0, 0f, 0f),
            (1, 0f, -PlayerSpeed),
            (2, 0f, PlayerSpeed),
            (3, -PlayerSpeed, 0f),
            (4, PlayerSpeed, 0f)
        };

        int bestAction = 0;
        float bestScore = float.NegativeInfinity;

        foreach (var (act, dx, dy) in candidates)
        {
            float nx = Math.Clamp(PlayerX + dx, 0.05f, 0.95f);
            float ny = Math.Clamp(PlayerY + dy, 0.05f, 0.95f);

            float minThreat = 1.5f;
            foreach (var b in Bolts)
            {
                // Look 1 step ahead for bolt position
                float d = Dist(nx, ny, b.X + b.Vx, b.Y + b.Vy);
                if (d < minThreat) minThreat = d;
            }

            float orbDist = Dist(nx, ny, OrbX, OrbY);
            float wallMargin = MathF.Min(MathF.Min(nx, 1f - nx), MathF.Min(ny, 1f - ny));

            float score = -orbDist * 2.2f + Math.Clamp(minThreat, 0f, 0.28f) * 4.5f;
            if (minThreat < 0.10f) score -= 4.0f;
            if (wallMargin < 0.08f) score -= 0.8f;

            if (score > bestScore)
            {
                bestScore = score;
                bestAction = act;
            }
        }

        var target = new float[OutputDim];
        target[bestAction] = 1f;
        return target;
    }
}
