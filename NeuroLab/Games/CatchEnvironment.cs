using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

public enum FallingItemKind
{
    Orb,
    BonusStar,
    Bomb
}

public sealed class FallingItem
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Vy { get; set; }
    public FallingItemKind Kind { get; set; }
}

/// <summary>
/// NeuroCatch: Arcade sky-catch arena.
/// Slide the catcher paddle to collect falling energy orbs &amp; stars while dodging plasma bombs.
/// </summary>
public sealed class CatchEnvironment : IGameEnvironment
{
    public const float PaddleY = 0.88f;
    public const float PaddleHalfWidth = 0.085f;
    private const float PaddleSpeed = 0.026f;

    private Random _rng = new(103);
    private float _prevTargetDist;

    public string Id => "catch";
    public string DisplayName => "NeuroCatch";
    public string Description => "Slide the energy catcher left/right to collect falling orbs and bonus stars while dodging plasma bombs.";
    public int InputDim => 6;
    public int OutputDim => 3;

    public string[] InputLabels { get; } =
    {
        "OrbDx", "OrbY", "BombDx", "BombThreat", "PaddleX", "Aligned"
    };

    public string[] ActionLabels { get; } =
    {
        "Move Left", "Stay", "Move Right"
    };

    public double CurrentScore { get; private set; }
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    public float PaddleX { get; private set; } = 0.5f;
    public int Lives { get; private set; } = 3;
    public int OrbsCaught { get; private set; }
    public int BestOrbs { get; private set; }
    public string LastOutcomeSummary { get; private set; } = "Catch orbs, dodge bombs";

    public List<FallingItem> Items { get; } = new();

    public CatchEnvironment()
    {
        Reset(103);
    }

    public void Reset(int? seed = null)
    {
        if (seed.HasValue)
            _rng = new Random(seed.Value);

        PaddleX = 0.5f;
        Lives = 3;
        OrbsCaught = 0;
        StepCount = 0;
        CurrentScore = 0;
        IsEpisodeOver = false;
        Items.Clear();

        SpawnItem(forceGood: true, initialY: 0.16f);
        SpawnItem(forceGood: true, initialY: 0.38f);
        _prevTargetDist = ComputeTargetDist(PaddleX);
    }

    private void SpawnItem(bool forceGood = false, float initialY = 0.06f)
    {
        FallingItemKind kind;
        if (forceGood)
        {
            kind = _rng.NextDouble() < 0.2 ? FallingItemKind.BonusStar : FallingItemKind.Orb;
        }
        else
        {
            double roll = _rng.NextDouble();
            kind = roll < 0.34 ? FallingItemKind.Bomb : (roll < 0.48 ? FallingItemKind.BonusStar : FallingItemKind.Orb);
        }

        Items.Add(new FallingItem
        {
            X = 0.10f + (float)_rng.NextDouble() * 0.80f,
            Y = initialY,
            Vy = 0.011f + (float)_rng.NextDouble() * 0.007f + Math.Min(0.005f, StepCount * 0.000012f),
            Kind = kind
        });
    }

    private FallingItem? FindLowestGoodItem()
    {
        FallingItem? best = null;
        float maxY = -1f;
        foreach (var item in Items)
        {
            if (item.Kind != FallingItemKind.Bomb && item.Y > maxY)
            {
                maxY = item.Y;
                best = item;
            }
        }
        return best;
    }

    private (FallingItem? Bomb, float ThreatDist) FindClosestBomb(float px)
    {
        FallingItem? best = null;
        float minD = 1.5f;
        foreach (var item in Items)
        {
            if (item.Kind != FallingItemKind.Bomb) continue;
            float dx = item.X - px;
            float dy = PaddleY - item.Y;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            if (d < minD)
            {
                minD = d;
                best = item;
            }
        }
        return (best, minD);
    }

    private float ComputeTargetDist(float px)
    {
        var target = FindLowestGoodItem();
        return target != null ? MathF.Abs(target.X - px) : 0f;
    }

    public float[] GetState()
    {
        var orb = FindLowestGoodItem();
        float orbDx = orb != null ? 0.5f + Math.Clamp((orb.X - PaddleX) * 1.4f, -0.5f, 0.5f) : 0.5f;
        float orbY = orb != null ? Math.Clamp(orb.Y, 0f, 1f) : 0f;

        var (bomb, bombDist) = FindClosestBomb(PaddleX);
        float bombDx = bomb != null ? 0.5f + Math.Clamp((bomb.X - PaddleX) * 1.8f, -0.5f, 0.5f) : 0.5f;
        float bombThreat = 1f - Math.Clamp(bombDist / 0.38f, 0f, 1f);

        float paddleX = Math.Clamp(PaddleX, 0f, 1f);
        float aligned = orb != null ? 1f - Math.Clamp(MathF.Abs(orb.X - PaddleX) / PaddleHalfWidth, 0f, 1f) : 1f;

        return new[] { orbDx, orbY, bombDx, bombThreat, paddleX, aligned };
    }

    public StepOutcome Step(int action)
    {
        if (IsEpisodeOver)
            return new StepOutcome(0f, true, OrbsCaught >= 8, CurrentScore);

        StepCount++;

        if (action == 0) PaddleX -= PaddleSpeed;
        else if (action == 2) PaddleX += PaddleSpeed;
        PaddleX = Math.Clamp(PaddleX, PaddleHalfWidth + 0.02f, 1f - PaddleHalfWidth - 0.02f);

        float newDist = ComputeTargetDist(PaddleX);
        float reward = (_prevTargetDist - newDist) * 10f + 0.04f;
        _prevTargetDist = newDist;

        for (int i = Items.Count - 1; i >= 0; i--)
        {
            var item = Items[i];
            item.Y += item.Vy;

            bool inCatchY = item.Y >= PaddleY - 0.03f && item.Y <= PaddleY + 0.03f;
            bool inCatchX = MathF.Abs(item.X - PaddleX) <= PaddleHalfWidth + 0.02f;

            if (inCatchY && inCatchX)
            {
                Items.RemoveAt(i);
                if (item.Kind == FallingItemKind.Bomb)
                {
                    Lives--;
                    reward -= 30f;
                    LastOutcomeSummary = $"Bomb hit! ({Lives} lives left)";
                }
                else
                {
                    OrbsCaught++;
                    if (OrbsCaught > BestOrbs) BestOrbs = OrbsCaught;
                    float pts = item.Kind == FallingItemKind.BonusStar ? 25f : 15f;
                    reward += pts;
                    LastOutcomeSummary = item.Kind == FallingItemKind.BonusStar
                        ? $"Bonus Star! ({OrbsCaught} caught)"
                        : $"Caught orb! ({OrbsCaught} caught)";
                }
            }
            else if (item.Y > 0.96f)
            {
                Items.RemoveAt(i);
                if (item.Kind != FallingItemKind.Bomb)
                    reward -= 4f;
            }
        }

        int desiredCount = Math.Min(7, 3 + StepCount / 85);
        if (Items.Count < desiredCount && StepCount % 14 == 0)
            SpawnItem();

        bool ended = false;
        bool success = false;

        if (Lives <= 0)
        {
            ended = true;
            success = OrbsCaught >= 8;
            reward -= 15f;
            LastOutcomeSummary = $"Out of lives ({OrbsCaught} caught)";
        }

        CurrentScore += reward;
        IsEpisodeOver = ended;

        return new StepOutcome(reward, ended, success, CurrentScore);
    }

    public float[]? GetOracleTarget()
    {
        var targetOrb = FindLowestGoodItem();
        int bestAction = 1;
        float bestScore = float.NegativeInfinity;

        for (int act = 0; act < 3; act++)
        {
            float nx = PaddleX + (act - 1) * PaddleSpeed;
            nx = Math.Clamp(nx, PaddleHalfWidth + 0.02f, 1f - PaddleHalfWidth - 0.02f);

            float score = targetOrb != null ? -MathF.Abs(targetOrb.X - nx) * 5.0f : 0f;

            foreach (var item in Items)
            {
                if (item.Kind != FallingItemKind.Bomb) continue;
                float dy = PaddleY - item.Y;
                if (dy > -0.02f && dy < 0.24f)
                {
                    float dx = MathF.Abs(item.X - nx);
                    if (dx < PaddleHalfWidth + 0.045f)
                        score -= (1f - dy / 0.24f) * 12f;
                }
            }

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
