using System;
using System.Collections.Generic;
using _103KNN.Neuromorphic.Core;
using _103KNN.Neuromorphic.Training;
using NeuroLab.Learning;

namespace NeuroLab.Games;

public enum RoyaleWeapon
{
    Blaster,
    Plasma,
    Scatter,
    Railgun
}

public enum RoyaleLootKind
{
    Weapon,
    Shield,
    Medkit
}

public sealed class RoyaleLoot
{
    public float X { get; set; }
    public float Y { get; set; }
    public RoyaleLootKind Kind { get; set; }
}

public sealed class RoyaleProjectile
{
    public int OwnerId { get; init; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float Damage { get; set; }
    public RoyaleWeapon Weapon { get; init; }
}

public sealed class RoyaleBot : IDisposable
{
    public int Id { get; init; }
    public string Tag => $"R{Id + 1:D2}";
    public NeuromorphicTrainableNetwork Brain { get; }
    public ExperienceBuffer Buffer { get; } = new(256);

    public float X { get; set; }
    public float Y { get; set; }
    public float Angle { get; set; }
    public float Hp { get; set; } = 100f;
    public float MaxHp { get; set; } = 100f;
    public float Shield { get; set; }
    public RoyaleWeapon Weapon { get; set; } = RoyaleWeapon.Blaster;
    public int WeaponTier { get; set; } = 1;
    public int Cooldown { get; set; }
    public int Kills { get; set; }
    public int TotalKills { get; set; }
    public int TotalWins { get; set; }
    public int TotalScore { get; set; }
    public int TotalRankSum { get; set; }
    public int Generation { get; set; } = 1;
    public int EliminationRank { get; set; } = 1;
    public int SurvivedSteps { get; set; }
    public bool Alive { get; set; } = true;
    public int LastAction { get; set; }
    public long LastSpikes { get; set; }
    public float LastLoss { get; set; }

    public RoyaleBot(int id, Random rng)
    {
        Id = id;
        var maps = new List<NeuromorphicLayerMap>
        {
            new(8, 16),
            new(16, 5)
        };
        var cfg = new CognitiveConfig
        {
            BaseThreshold = 0.20f + (float)rng.NextDouble() * 0.14f,
            MembraneDecay = 0.85f + (float)rng.NextDouble() * 0.10f,
            LateralInhibitionFactor = 0.05f,
            ThresholdAdaptationRate = 0.02f,
            TimeWindow = 1.0f,
            ExecutionMode = NeuromorphicExecutionMode.Hybrid,
            EncodingMode = TimeToFirstSpikeMode.GlobalScale,
            GlobalEncodingScale = 1.0f
        };
        Brain = new NeuromorphicTrainableNetwork(maps, cfg, seed: 1000 + id * 37);
    }

    public void Dispose() => Brain.Dispose();
}

public sealed record RoyaleRankEntry(
    int Rank,
    string Tag,
    int TotalScore,
    int TotalWins,
    int TotalKills,
    double AvgRank);

/// <summary>
/// NeuroRoyale: 30 autonomous robots each powered by its own 103KNN SNN instance.
/// They loot finite weapons/upgrades, fight in a shrinking arena, learn from matches, and record rankings.
/// </summary>
public sealed class BattleRoyaleEnvironment : IGameEnvironment, IDisposable
{
    public string Id => "royale";
    public string DisplayName => "NeuroRoyale (30 Bots)";
    public string Description => "30 robots con cerebros 103KNN independientes, zona que se cierra y evolución.";
    public int InputDim => 8;
    public int OutputDim => 5;
    public string[] InputLabels => new[]
    {
        "HP", "Shield", "Enemy Dist", "Enemy Ang",
        "Loot Dist", "Loot Ang", "Zone Ratio", "Weapon"
    };
    public string[] ActionLabels => new[] { "Cazar", "Botín", "Zona", "Esquivar", "Disparar" };

    public const int BotCount = 30;
    private readonly List<RoyaleBot> _bots = new();
    private readonly List<RoyaleLoot> _loots = new();
    private readonly List<RoyaleProjectile> _projectiles = new();
    private readonly List<string> _survivorLog = new();
    private readonly List<RoyaleRankEntry> _lastRoundRanking = new();

    public IReadOnlyList<RoyaleBot> Bots => _bots;
    public IReadOnlyList<RoyaleLoot> Loots => _loots;
    public IReadOnlyList<RoyaleProjectile> Projectiles => _projectiles;
    public IReadOnlyList<string> SurvivorLog => _survivorLog;
    public IReadOnlyList<RoyaleRankEntry> LastRoundRanking => _lastRoundRanking;
    public int LastRankedMatch { get; private set; }

    public float ZoneRadius { get; private set; } = 0.56f;
    public int AliveCount { get; private set; } = BotCount;
    public int MatchNumber { get; private set; } = 1;
    public string LastWinner { get; private set; } = "—";

    public double CurrentScore => MatchNumber * 100 + (BotCount - AliveCount);
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    private Random _rng = new(103);

    public BattleRoyaleEnvironment()
    {
        for (int i = 0; i < BotCount; i++)
            _bots.Add(new RoyaleBot(i, _rng));

        PretrainDiversePersonalities();
        ResetRound();
    }

    private void PretrainDiversePersonalities()
    {
        // Give each of the 30 brains a slightly different initial experience bias (aggressive focus)
        for (int i = 0; i < _bots.Count; i++)
        {
            var bot = _bots[i];
            int preferredStyle = (i % 3 == 0) ? 0 : 4; // Mostly Hunt (0) and Fire (4)
            var inputs = new float[8][];
            var targets = new float[8][];
            for (int s = 0; s < 8; s++)
            {
                inputs[s] = new float[8];
                for (int k = 0; k < 8; k++) inputs[s][k] = (float)_rng.NextDouble();
                targets[s] = new float[5];
                targets[s][preferredStyle] = 0.95f;
            }
            bot.Brain.TrainStep(inputs, targets, 0.012f, 0.002f);
        }
    }

    public void Reset(int? seed = null)
    {
        if (seed.HasValue) _rng = new Random(seed.Value);
        ResetRound();
    }

    private void ResetRound()
    {
        StepCount = 0;
        IsEpisodeOver = false;
        ZoneRadius = 0.56f;
        AliveCount = BotCount;
        _projectiles.Clear();
        _loots.Clear();

        for (int i = 0; i < BotCount; i++)
        {
            var b = _bots[i];
            double ang = (2.0 * Math.PI * i / BotCount) + _rng.NextDouble() * 0.15;
            double r = 0.20 + _rng.NextDouble() * 0.24;
            b.X = 0.5f + (float)(Math.Cos(ang) * r);
            b.Y = 0.5f + (float)(Math.Sin(ang) * r);
            b.Angle = (float)(ang + Math.PI);
            b.Hp = 100f;
            b.Shield = 0f;
            b.Weapon = RoyaleWeapon.Blaster;
            b.WeaponTier = 1;
            b.Cooldown = 0;
            b.Kills = 0;
            b.EliminationRank = 1;
            b.SurvivedSteps = 0;
            b.Alive = true;
        }

        // Finite contested resources clustered closer to the center
        for (int i = 0; i < 14; i++)
            SpawnLoot((RoyaleLootKind)(i % 3), maxRadius: 0.34f);
    }

    private void SpawnLoot(RoyaleLootKind kind, float maxRadius = 0.34f)
    {
        double ang = _rng.NextDouble() * Math.PI * 2;
        double r = _rng.NextDouble() * Math.Max(0.10f, maxRadius);
        _loots.Add(new RoyaleLoot
        {
            X = Math.Clamp(0.5f + (float)(Math.Cos(ang) * r), 0.05f, 0.95f),
            Y = Math.Clamp(0.5f + (float)(Math.Sin(ang) * r), 0.05f, 0.95f),
            Kind = kind
        });
    }

    private static float Distance(float x1, float y1, float x2, float y2)
    {
        float dx = x2 - x1;
        float dy = y2 - y1;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private static float NormalizeAngle(float a)
    {
        while (a > MathF.PI) a -= 2f * MathF.PI;
        while (a < -MathF.PI) a += 2f * MathF.PI;
        return a;
    }

    public float[] GetState()
    {
        // Representative state of top alive bot for the global visualizer
        var rep = _bots[0];
        foreach (var b in _bots)
            if (b.Alive) { rep = b; break; }
        return BuildBotState(rep, out _, out _);
    }

    public float[]? GetOracleTarget() => null; // Multi-agent self-learning

    private float[] BuildBotState(RoyaleBot bot, out RoyaleBot? nearestEnemy, out RoyaleLoot? nearestLoot)
    {
        nearestEnemy = null;
        float eDist = 1.4f;
        foreach (var other in _bots)
        {
            if (!other.Alive || other.Id == bot.Id) continue;
            float d = Distance(bot.X, bot.Y, other.X, other.Y);
            if (d < eDist) { eDist = d; nearestEnemy = other; }
        }

        nearestLoot = null;
        float lDist = 1.4f;
        foreach (var l in _loots)
        {
            float d = Distance(bot.X, bot.Y, l.X, l.Y);
            if (d < lDist) { lDist = d; nearestLoot = l; }
        }

        float eAng = nearestEnemy != null
            ? NormalizeAngle(MathF.Atan2(nearestEnemy.Y - bot.Y, nearestEnemy.X - bot.X) - bot.Angle) / MathF.PI * 0.5f + 0.5f
            : 0.5f;
        float lAng = nearestLoot != null
            ? NormalizeAngle(MathF.Atan2(nearestLoot.Y - bot.Y, nearestLoot.X - bot.X) - bot.Angle) / MathF.PI * 0.5f + 0.5f
            : 0.5f;

        float zoneDist = Distance(bot.X, bot.Y, 0.5f, 0.5f);

        return new[]
        {
            Math.Clamp(bot.Hp / bot.MaxHp, 0f, 1f),
            Math.Clamp(bot.Shield / 60f, 0f, 1f),
            Math.Clamp(eDist / 1.4f, 0f, 1f),
            Math.Clamp(eAng, 0f, 1f),
            Math.Clamp(lDist / 1.4f, 0f, 1f),
            Math.Clamp(lAng, 0f, 1f),
            Math.Clamp(zoneDist / Math.Max(0.1f, ZoneRadius), 0f, 1.5f) / 1.5f,
            Math.Clamp(bot.WeaponTier / 4f, 0f, 1f)
        };
    }

    public StepOutcome Step(int _unusedAction)
    {
        StepCount++;

        // Shrink safe zone faster to force decisive showdowns
        if (ZoneRadius > 0.06f)
            ZoneRadius = Math.Max(0.06f, ZoneRadius - 0.0012f);

        // Each alive robot runs its own 103KNN brain!
        foreach (var bot in _bots)
        {
            if (!bot.Alive) continue;
            if (bot.Cooldown > 0) bot.Cooldown--;

            var state = BuildBotState(bot, out var enemy, out var loot);
            float[] outputs = bot.Brain.Predict(state, out var metrics);
            bot.LastSpikes = metrics.LifFiredCount;

            int action = 0;
            float best = outputs[0];
            for (int i = 1; i < outputs.Length; i++)
            {
                if (outputs[i] > best) { best = outputs[i]; action = i; }
            }
            if (_rng.NextDouble() < 0.06) action = _rng.Next(5);
            bot.LastAction = action;

            ExecuteBotAction(bot, action, enemy, loot, state, outputs);
        }

        // Update projectiles
        for (int i = _projectiles.Count - 1; i >= 0; i--)
        {
            var p = _projectiles[i];
            p.X += p.Vx;
            p.Y += p.Vy;

            if (p.X < 0.01f || p.X > 0.99f || p.Y < 0.01f || p.Y > 0.99f)
            {
                _projectiles.RemoveAt(i);
                continue;
            }

            bool hit = false;
            foreach (var b in _bots)
            {
                if (!b.Alive || b.Id == p.OwnerId) continue;
                if (Distance(p.X, p.Y, b.X, b.Y) < 0.022f)
                {
                    float dmg = p.Damage;
                    if (b.Shield > 0)
                    {
                        float absorbed = Math.Min(b.Shield, dmg * 0.7f);
                        b.Shield -= absorbed;
                        dmg -= absorbed;
                    }
                    b.Hp -= dmg;
                    if (b.Hp <= 0f)
                    {
                        b.Hp = 0f;
                        b.Alive = false;
                        b.EliminationRank = AliveCount;
                        b.SurvivedSteps = StepCount;
                        AliveCount--;
                        if (p.OwnerId >= 0 && p.OwnerId < _bots.Count)
                        {
                            _bots[p.OwnerId].Kills++;
                            _bots[p.OwnerId].TotalKills++;
                        }

                        // Drop scarce salvage from defeated bot (finite economy)
                        if (b.WeaponTier >= 2)
                            _loots.Add(new RoyaleLoot { X = b.X, Y = b.Y, Kind = RoyaleLootKind.Weapon });
                    }
                    hit = true;
                    break;
                }
            }
            if (hit) _projectiles.RemoveAt(i);
        }

        // Collect loot & apply storm damage
        foreach (var b in _bots)
        {
            if (!b.Alive) continue;

            for (int l = _loots.Count - 1; l >= 0; l--)
            {
                if (Distance(b.X, b.Y, _loots[l].X, _loots[l].Y) < 0.026f)
                {
                    switch (_loots[l].Kind)
                    {
                        case RoyaleLootKind.Weapon:
                            b.WeaponTier = Math.Min(4, b.WeaponTier + 1);
                            b.Weapon = (RoyaleWeapon)(b.WeaponTier - 1);
                            break;
                        case RoyaleLootKind.Shield:
                            b.Shield = Math.Min(60f, b.Shield + 35f);
                            break;
                        case RoyaleLootKind.Medkit:
                            b.Hp = Math.Min(b.MaxHp, b.Hp + 35f);
                            break;
                    }
                    // Finite resources: removed permanently when picked up (no infinite respawn)
                    _loots.RemoveAt(l);
                }
            }

            if (Distance(b.X, b.Y, 0.5f, 0.5f) > ZoneRadius)
            {
                b.Hp -= 1.25f;
                if (b.Hp <= 0f)
                {
                    b.Hp = 0f;
                    b.Alive = false;
                    b.EliminationRank = AliveCount;
                    b.SurvivedSteps = StepCount;
                    AliveCount--;
                }
            }
        }

        // Match ends when 1 survivor (or 0) remains -> train all 30 brains!
        if (AliveCount <= 1)
        {
            RoyaleBot? winner = null;
            foreach (var b in _bots)
                if (b.Alive) { winner = b; break; }

            if (winner != null)
            {
                winner.TotalWins++;
                winner.EliminationRank = 1;
                winner.SurvivedSteps = StepCount;
                LastWinner = $"{winner.Tag} (Kills: {winner.Kills})";
                _survivorLog.Insert(0, $"Match #{MatchNumber}: {winner.Tag} won ({winner.Kills} kills, {winner.Weapon})");
                if (_survivorLog.Count > 12) _survivorLog.RemoveAt(_survivorLog.Count - 1);
            }
            else
            {
                LastWinner = "Draw";
            }

            BuildRoundRanking();
            TrainAllBotsFromMatch();
            MatchNumber++;
            IsEpisodeOver = true;
            return new StepOutcome(winner != null ? 10f : 0f, true, true, CurrentScore);
        }

        return new StepOutcome(0.05f, false, true, CurrentScore);
    }

    private void BuildRoundRanking()
    {
        LastRankedMatch = MatchNumber;

        // Accumulate cumulative score across all rounds played
        foreach (var bot in _bots)
        {
            int placementPts = Math.Max(1, BotCount + 1 - bot.EliminationRank);
            int winBonus = bot.EliminationRank == 1 ? 20 : 0;
            bot.TotalScore += placementPts + bot.Kills * 5 + winBonus;
            bot.TotalRankSum += bot.EliminationRank;
        }

        _lastRoundRanking.Clear();
        var sorted = new List<RoyaleBot>(_bots);
        sorted.Sort((a, b) =>
        {
            int cmp = b.TotalScore.CompareTo(a.TotalScore);
            if (cmp != 0) return cmp;
            cmp = b.TotalWins.CompareTo(a.TotalWins);
            return cmp != 0 ? cmp : b.TotalKills.CompareTo(a.TotalKills);
        });

        for (int i = 0; i < sorted.Count; i++)
        {
            var bot = sorted[i];
            double avgRank = (double)bot.TotalRankSum / Math.Max(1, LastRankedMatch);
            _lastRoundRanking.Add(new RoyaleRankEntry(
                i + 1,
                bot.Tag,
                bot.TotalScore,
                bot.TotalWins,
                bot.TotalKills,
                avgRank));
        }
    }

    private void ExecuteBotAction(RoyaleBot bot, int action, RoyaleBot? enemy, RoyaleLoot? loot, float[] state, float[] outputs)
    {
        float speed = 0.0115f;
        float reward = 0.05f;

        if (Distance(bot.X, bot.Y, 0.5f, 0.5f) > ZoneRadius * 0.90f)
        {
            float[] zoneTarget = { 0f, 0f, 1f, 0f, 0f };
            bot.Buffer.Add(state, action, 0.5f, zoneTarget, 1.5f);
        }
        else if (enemy != null && Distance(bot.X, bot.Y, enemy.X, enemy.Y) < 0.36f)
        {
            float[] fireTarget = { 0f, 0f, 0f, 0f, 1f };
            bot.Buffer.Add(state, action, 0.8f, fireTarget, 1.6f);
        }
        else
        {
            var tgt = RewardSystem.BuildTargetVector(5, outputs, action, reward);
            bot.Buffer.Add(state, action, reward, tgt, 1.0f);
        }

        // Aggressive firing when hunting (0) or firing (4) within range
        if ((action == 4 || action == 0) && enemy != null && bot.Cooldown == 0 && Distance(bot.X, bot.Y, enemy.X, enemy.Y) <= 0.38f)
        {
            bot.Angle = MathF.Atan2(enemy.Y - bot.Y, enemy.X - bot.X);
            float dmg = 16f + bot.WeaponTier * 7f;
            bot.Cooldown = bot.Weapon == RoyaleWeapon.Railgun ? 11 : 6;
            _projectiles.Add(new RoyaleProjectile
            {
                OwnerId = bot.Id,
                X = bot.X + MathF.Cos(bot.Angle) * 0.02f,
                Y = bot.Y + MathF.Sin(bot.Angle) * 0.02f,
                Vx = MathF.Cos(bot.Angle) * 0.028f,
                Vy = MathF.Sin(bot.Angle) * 0.028f,
                Damage = dmg,
                Weapon = bot.Weapon
            });
            if (action == 4) return;
        }

        switch (action)
        {
            case 0 when enemy != null:
                bot.Angle = MathF.Atan2(enemy.Y - bot.Y, enemy.X - bot.X);
                break;
            case 1 when loot != null:
                bot.Angle = MathF.Atan2(loot.Y - bot.Y, loot.X - bot.X);
                break;
            case 2:
                bot.Angle = MathF.Atan2(0.5f - bot.Y, 0.5f - bot.X);
                break;
            case 3 when enemy != null:
                bot.Angle = MathF.Atan2(enemy.Y - bot.Y, enemy.X - bot.X) + MathF.PI * 0.5f;
                break;
            case 4 when enemy != null:
                bot.Angle = MathF.Atan2(enemy.Y - bot.Y, enemy.X - bot.X);
                break;
        }

        bot.X = Math.Clamp(bot.X + MathF.Cos(bot.Angle) * speed, 0.03f, 0.97f);
        bot.Y = Math.Clamp(bot.Y + MathF.Sin(bot.Angle) * speed, 0.03f, 0.97f);
    }

    private void TrainAllBotsFromMatch()
    {
        foreach (var b in _bots)
        {
            b.Generation++;
            if (b.Buffer.Count >= 8)
            {
                var (inputs, targets) = b.Buffer.SampleBatch(16, _rng);
                b.LastLoss = b.Brain.TrainStep(inputs, targets, 0.008f, 0.002f);
            }
        }
    }

    public void Dispose()
    {
        foreach (var b in _bots) b.Dispose();
    }
}
