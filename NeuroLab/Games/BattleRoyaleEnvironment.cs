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
    public float[]? FiredState { get; init; }
    public float[]? FiredOutputs { get; init; }
}

public sealed class RoyaleBot : IDisposable
{
    public int Id { get; init; }
    public string Tag => $"R{Id + 1:D2}";
    public NeuromorphicFeedforwardNetwork Brain { get; }
    public ExperienceBuffer Buffer { get; } = new(256);

    public float X { get; set; }
    public float Y { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float Angle { get; set; }
    public float Hp { get; set; } = 100f;
    public float MaxHp { get; set; } = 100f;
    public float Shield { get; set; }
    public RoyaleWeapon Weapon { get; set; } = RoyaleWeapon.Blaster;
    public int WeaponTier { get; set; } = 1;
    public int Cooldown { get; set; }
    public int Kills { get; set; }
    public int TotalKills { get; set; }
    public int Hits { get; set; }
    public int TotalHits { get; set; }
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
    public float[] StateBuffer { get; } = new float[9];
    public float[] FallbackOutputs { get; } = new float[5];
    public float[] PendingState { get; } = new float[9];
    public float[] PendingOutputs { get; } = new float[5];
    public int PendingAction { get; set; }
    public int PendingOracleAction { get; set; }
    public bool HasPendingTransition { get; set; }
    public float StepReward { get; set; }
    public List<(float[] State, int Action, float[] Outputs)> RecentEpisodeSteps { get; } = new(8);

    public RoyaleBot(int id, Random rng)
    {
        Id = id;
        var maps = new List<NeuromorphicLayerMap>
        {
            new(9, 16),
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
        Brain = new NeuromorphicFeedforwardNetwork(maps, cfg, seed: 1000 + id * 37);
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
    public string Description => "30 robots with independent 103KNN brains, shrinking zone, and evolution.";
    public int InputDim => 9;
    public int OutputDim => 5;
    public string[] InputLabels => new[]
    {
        "HP", "Shield", "Enemy Dist", "Enemy Ang",
        "Loot Dist", "Loot Ang", "Zone Ratio", "Weapon", "Threat"
    };
    public string[] ActionLabels => new[] { "Hunt", "Loot", "Zone", "Dodge", "Shoot" };

    public const int BotCount = 30;
    private int _activeBotCount = BotCount;
    public int ActiveBotCount => _activeBotCount;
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
    public bool AllBotsUseNeuralNet { get; set; } = true;
    public bool IsHeroAlive => _bots.Count > 0 && _bots[0].Alive;

    public float ZoneRadius { get; private set; } = 0.56f;
    public int AliveCount { get; private set; } = BotCount;
    public int MatchNumber { get; private set; } = 1;
    public string LastWinner { get; private set; } = "—";

    public double CurrentScore => MatchNumber * 100 + (_activeBotCount - AliveCount);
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
        // Give each brain a structured tactical prior over meaningful game states (instead of random noise)
        for (int i = 0; i < _bots.Count; i++)
        {
            var bot = _bots[i];
            var inputs = new float[20][];
            var targets = new float[20][];

            for (int s = 0; s < 20; s++)
            {
                float hp = 0.35f + (float)_rng.NextDouble() * 0.65f;
                float shield = (float)_rng.NextDouble() * 0.8f;
                float eDist = (float)_rng.NextDouble();
                float eAng = (float)_rng.NextDouble();
                float lDist = (float)_rng.NextDouble();
                float lAng = (float)_rng.NextDouble();
                float zoneRatio = (float)_rng.NextDouble() * 1.3f;
                float weapon = 0.25f * (1 + _rng.Next(4));
                float threat = (float)_rng.NextDouble();

                int bestAct;
                if (zoneRatio > 0.98f)
                    bestAct = 2; // Zone
                else if (threat > 0.50f && hp < 0.65f)
                    bestAct = 3; // Dodge
                else if (eDist < 0.48f && MathF.Abs(eAng - 0.5f) < 0.22f)
                    bestAct = 4; // Shoot
                else if (lDist < 0.45f && (hp < 0.65f || weapon < 0.5f || lDist < eDist * 0.75f))
                    bestAct = 1; // Loot
                else
                    bestAct = 0; // Hunt

                inputs[s] = new[] { hp, shield, eDist, eAng, lDist, lAng, Math.Clamp(zoneRatio, 0f, 1f), weapon, threat };
                targets[s] = new float[5];
                for (int a = 0; a < 5; a++)
                    targets[s][a] = a == bestAct ? 0.90f : 0.08f;
            }

            for (int ep = 0; ep < 6; ep++)
                bot.Brain.TrainStep(inputs, targets, 0.015f, 0f);
        }
    }

    public void SetActiveBotCount(int count)
    {
        int clamped = Math.Clamp(count, 2, BotCount);
        if (_activeBotCount == clamped) return;
        _activeBotCount = clamped;
        _lastRoundRanking.Clear();
        LastRankedMatch = 0;
        ResetRound();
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
        AliveCount = _activeBotCount;
        _projectiles.Clear();
        _loots.Clear();

        for (int i = 0; i < BotCount; i++)
        {
            var b = _bots[i];
            if (i >= _activeBotCount)
            {
                b.Alive = false;
                b.Hp = 0f;
                b.EliminationRank = _activeBotCount;
                b.RecentEpisodeSteps.Clear();
                continue;
            }

            double ang = (2.0 * Math.PI * i / _activeBotCount) + _rng.NextDouble() * 0.15;
            double r = 0.20 + _rng.NextDouble() * 0.24;
            b.X = 0.5f + (float)(Math.Cos(ang) * r);
            b.Y = 0.5f + (float)(Math.Sin(ang) * r);
            b.Angle = (float)(_rng.NextDouble() * Math.PI * 2.0);
            b.Hp = 100f;
            b.Shield = 0f;
            b.Weapon = RoyaleWeapon.Blaster;
            b.WeaponTier = 1;
            b.Cooldown = 0;
            b.Kills = 0;
            b.Hits = 0;
            b.EliminationRank = 1;
            b.SurvivedSteps = 0;
            b.Alive = true;
            b.RecentEpisodeSteps.Clear();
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

    private static float RotateToward(float current, float target, float maxTurn)
    {
        float diff = NormalizeAngle(target - current);
        if (MathF.Abs(diff) <= maxTurn) return NormalizeAngle(target);
        return NormalizeAngle(current + MathF.Sign(diff) * maxTurn);
    }

    public float[] GetState()
    {
        if (_bots.Count > 0 && _bots[0].Alive)
            return BuildBotState(_bots[0], out _, out _);
        return new float[InputDim];
    }

    public float[]? GetOracleTarget()
    {
        if (_bots.Count == 0 || !_bots[0].Alive)
            return null;

        var hero = _bots[0];
        BuildBotState(hero, out var enemy, out var loot);
        int action = SelectCompetitiveRivalAction(hero, enemy, loot);
        var target = new float[OutputDim];
        target[Math.Clamp(action, 0, OutputDim - 1)] = 1.0f;
        return target;
    }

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
        float threat = ComputeIncomingThreat(bot);

        var buf = bot.StateBuffer;
        buf[0] = Math.Clamp(bot.Hp / bot.MaxHp, 0f, 1f);
        buf[1] = Math.Clamp(bot.Shield / 60f, 0f, 1f);
        buf[2] = Math.Clamp(eDist / 1.4f, 0f, 1f);
        buf[3] = Math.Clamp(eAng, 0f, 1f);
        buf[4] = Math.Clamp(lDist / 1.4f, 0f, 1f);
        buf[5] = Math.Clamp(lAng, 0f, 1f);
        buf[6] = Math.Clamp(zoneDist / Math.Max(0.1f, ZoneRadius), 0f, 1.5f) / 1.5f;
        buf[7] = Math.Clamp(bot.WeaponTier / 4f, 0f, 1f);
        buf[8] = threat;
        return buf;
    }

    private float ComputeIncomingThreat(RoyaleBot bot)
    {
        float maxThreat = 0f;

        // 1. Incoming enemy projectiles heading toward this bot
        foreach (var p in _projectiles)
        {
            if (p.OwnerId == bot.Id) continue;
            float dx = bot.X - p.X;
            float dy = bot.Y - p.Y;
            float distSq = dx * dx + dy * dy;
            if (distSq > 0.28f * 0.28f || distSq < 1e-6f) continue;

            float dist = MathF.Sqrt(distSq);
            float pSpeed = MathF.Sqrt(p.Vx * p.Vx + p.Vy * p.Vy);
            if (pSpeed < 1e-6f) continue;

            float align = (dx * p.Vx + dy * p.Vy) / (dist * pSpeed);
            if (align > 0.72f)
            {
                float t = Math.Clamp((1f - dist / 0.28f) * align, 0f, 1f);
                if (t > maxThreat) maxThreat = t;
            }
        }

        // 2. Nearby/mid-range enemies actively aiming at this bot
        foreach (var other in _bots)
        {
            if (!other.Alive || other.Id == bot.Id) continue;
            float dx = bot.X - other.X;
            float dy = bot.Y - other.Y;
            float distSq = dx * dx + dy * dy;
            if (distSq > 0.65f * 0.65f || distSq < 1e-6f) continue;

            float dist = MathF.Sqrt(distSq);
            float aimAlign = (dx * MathF.Cos(other.Angle) + dy * MathF.Sin(other.Angle)) / dist;
            if (aimAlign > 0.92f)
            {
                float t = Math.Clamp((1f - dist / 0.65f) * 0.70f, 0f, 1f);
                if (t > maxThreat) maxThreat = t;
            }
        }

        return maxThreat;
    }

    public StepOutcome Step(int action)
    {
        StepCount++;

        // Shrink safe zone smoothly so skirmishes and positioning are easy to follow
        if (ZoneRadius > 0.06f)
            ZoneRadius = Math.Max(0.06f, ZoneRadius - 0.00065f);

        // Hero (Id == 0) executes the external action; rivals use their 103KNN brains or heuristics
        foreach (var bot in _bots)
        {
            if (!bot.Alive) continue;
            if (bot.Cooldown > 0) bot.Cooldown--;
            bot.StepReward = 0f;
            bot.HasPendingTransition = false;
            float prevX = bot.X;
            float prevY = bot.Y;

            var state = BuildBotState(bot, out var enemy, out var loot);
            int botAction;
            float[] outputs;

            if (bot.Id == 0)
            {
                botAction = Math.Clamp(action, 0, OutputDim - 1);
                bot.LastSpikes = 0;
            }
            else if (AllBotsUseNeuralNet)
            {
                outputs = bot.Brain.Predict(state, out var metrics);
                bot.LastSpikes = metrics.LifFiredCount;

                botAction = 0;
                float best = outputs[0];
                for (int i = 1; i < outputs.Length; i++)
                {
                    if (outputs[i] > best) { best = outputs[i]; botAction = i; }
                }
                double eps = Math.Max(0.02, 0.14 - bot.Generation * 0.015);
                if (_rng.NextDouble() < eps) botAction = _rng.Next(5);

                Array.Copy(state, bot.PendingState, 9);
                Array.Copy(outputs, bot.PendingOutputs, 5);
                bot.PendingAction = botAction;
                bot.PendingOracleAction = SelectCompetitiveRivalAction(bot, enemy, loot);
                bot.HasPendingTransition = true;
            }
            else
            {
                botAction = SelectCompetitiveRivalAction(bot, enemy, loot, allowMistakes: true);
                bot.LastSpikes = 0;
                outputs = bot.FallbackOutputs;
            }

            bot.LastAction = botAction;
            ExecuteBotAction(bot, botAction, enemy, loot);
            bot.Vx = bot.X - prevX;
            bot.Vy = bot.Y - prevY;
        }

        ResolveBotCollisions();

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
                if (Distance(p.X, p.Y, b.X, b.Y) < 0.026f)
                {
                    float dmg = p.Damage;
                    if (b.Shield > 0)
                    {
                        float absorbed = Math.Min(b.Shield, dmg * 0.7f);
                        b.Shield -= absorbed;
                        dmg -= absorbed;
                    }
                    b.Hp -= dmg;
                    b.StepReward -= 1.5f;
                    if (p.OwnerId >= 0 && p.OwnerId < _bots.Count)
                    {
                        var shooter = _bots[p.OwnerId];
                        shooter.Hits++;
                        shooter.TotalHits++;
                        shooter.StepReward += 3.5f;
                        if (p.FiredState != null && p.FiredOutputs != null)
                        {
                            float[] hitTarget = RewardSystem.BuildTargetVector(5, p.FiredOutputs, 4, 3.5f);
                            shooter.Buffer.Add(p.FiredState, 4, 3.5f, hitTarget, 5.0f);
                        }
                    }

                    if (b.Hp <= 0f)
                    {
                        b.Hp = 0f;
                        b.Alive = false;
                        b.EliminationRank = AliveCount;
                        b.SurvivedSteps = StepCount;
                        b.StepReward -= 4.0f;
                        CommitBotExperience(b);
                        AliveCount--;
                        if (p.OwnerId >= 0 && p.OwnerId < _bots.Count)
                        {
                            var shooter = _bots[p.OwnerId];
                            shooter.Kills++;
                            shooter.TotalKills++;
                            shooter.StepReward += 10.0f;
                            if (p.FiredState != null && p.FiredOutputs != null)
                            {
                                float[] killTarget = RewardSystem.BuildTargetVector(5, p.FiredOutputs, 4, 10.0f);
                                shooter.Buffer.Add(p.FiredState, 4, 10.0f, killTarget, 8.0f);
                            }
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
                    b.StepReward += 0.55f;
                    // Finite resources: removed permanently when picked up (no infinite respawn)
                    _loots.RemoveAt(l);
                }
            }

            if (Distance(b.X, b.Y, 0.5f, 0.5f) > ZoneRadius)
            {
                b.Hp -= 0.85f;
                b.StepReward -= 0.8f;
                if (b.Hp <= 0f)
                {
                    b.Hp = 0f;
                    b.Alive = false;
                    b.EliminationRank = AliveCount;
                    b.SurvivedSteps = StepCount;
                    b.StepReward -= 3.5f;
                    CommitBotExperience(b);
                    AliveCount--;
                }
            }
        }

        // Commit real outcome-shaped experiences for all active neural bots
        foreach (var b in _bots)
        {
            if (b.Alive && b.HasPendingTransition)
                CommitBotExperience(b);
        }

        // Periodic online mini-batch training so bots visibly adapt during matches
        if (StepCount % 16 == 0)
        {
            foreach (var b in _bots)
            {
                if (!b.Alive || (!AllBotsUseNeuralNet && b.Id != 0)) continue;
                if (b.Buffer.Count >= 16)
                {
                    var (inputs, targets) = b.Buffer.SampleBatch(16, _rng);
                    b.LastLoss = b.Brain.TrainStep(inputs, targets, 0.008f, 0f);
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
            bool matchSuccess = _bots[0].Alive || _bots[0].EliminationRank <= 3;
            float endReward = _bots[0].Alive ? 10f : (_bots[0].EliminationRank <= 3 ? 3f : -2f);
            return new StepOutcome(endReward, true, matchSuccess, CurrentScore);
        }

        float stepOutReward = _bots[0].Alive ? _bots[0].StepReward : -0.1f;
        return new StepOutcome(stepOutReward, false, true, CurrentScore);
    }

    private void BuildRoundRanking()
    {
        LastRankedMatch = MatchNumber;

        // Accumulate cumulative score across all rounds played (heavy kill + podium bonuses)
        for (int i = 0; i < _activeBotCount; i++)
        {
            var bot = _bots[i];
            int placementPts = Math.Max(1, _activeBotCount + 1 - bot.EliminationRank);
            int podiumBonus = bot.EliminationRank switch
            {
                1 => 60,
                2 => 35,
                3 => 20,
                <= 5 => 10,
                _ => 0
            };
            bot.TotalScore += placementPts + podiumBonus + bot.Kills * 25 + bot.Hits * 4;
            bot.TotalRankSum += bot.EliminationRank;
        }

        _lastRoundRanking.Clear();
        var sorted = new List<RoyaleBot>(_activeBotCount);
        for (int i = 0; i < _activeBotCount; i++) sorted.Add(_bots[i]);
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

    private void ExecuteBotAction(RoyaleBot bot, int action, RoyaleBot? enemy, RoyaleLoot? loot)
    {
        bool isHeuristicRival = !AllBotsUseNeuralNet && bot.Id != 0;
        const float speed = 0.0058f;
        float maxTurn = isHeuristicRival ? 0.09f : 0.14f; // Heuristic rivals turn slower and miss more often

        float distCenter = Distance(bot.X, bot.Y, 0.5f, 0.5f);
        float enemyDist = enemy != null ? Distance(bot.X, bot.Y, enemy.X, enemy.Y) : 2f;

        if (distCenter > ZoneRadius)
            bot.StepReward += (action == 2) ? 0.30f : -0.45f;
        else if (bot.StateBuffer[8] > 0.45f && action == 3)
            bot.StepReward += 0.30f; // Reward dodging when actively aimed at / shot at
        else if (action == 1)
            bot.StepReward += (loot != null && (bot.Hp < 75f || bot.WeaponTier < 3 || Distance(bot.X, bot.Y, loot.X, loot.Y) < enemyDist * 0.75f)) ? 0.14f : -0.20f;
        else if (action == 4)
        {
            if (enemy != null && bot.Cooldown == 0 && enemyDist <= 0.75f)
                bot.StepReward += 0.20f;
            else
                bot.StepReward -= 0.15f; // Discourage firing on cooldown or at empty air
        }
        else if (action == 0 && enemy != null && enemyDist <= 0.85f)
            bot.StepReward += 0.12f; // Closing distance / tracking enemy
        else if (action != 4 && action != 0 && enemy != null && bot.Cooldown == 0 && enemyDist <= 0.55f)
            bot.StepReward -= 0.14f; // Discourage ignoring an enemy ready to be engaged
        else
            bot.StepReward -= 0.02f; // Slight idle penalty so wandering isn't reinforced as much as combat

        // Rotate smoothly toward target and fire from short/mid/long range once barrel is aligned
        if ((action == 4 || action == 0) && enemy != null && Distance(bot.X, bot.Y, enemy.X, enemy.Y) <= 0.75f)
        {
            const float projSpeed = 0.0072f;
            float distToEnemy = Distance(bot.X, bot.Y, enemy.X, enemy.Y);
            float leadSteps = Math.Min(28f, distToEnemy / projSpeed);
            float leadFactor = isHeuristicRival ? 0.0f : 0.55f;
            float aimX = Math.Clamp(enemy.X + enemy.Vx * leadSteps * leadFactor, 0.03f, 0.97f);
            float aimY = Math.Clamp(enemy.Y + enemy.Vy * leadSteps * leadFactor, 0.03f, 0.97f);
            float desiredAim = MathF.Atan2(aimY - bot.Y, aimX - bot.X);

            bot.Angle = RotateToward(bot.Angle, desiredAim, maxTurn);

            if (bot.Cooldown == 0 && MathF.Abs(NormalizeAngle(desiredAim - bot.Angle)) <= 0.35f)
            {
                bot.StepReward += 0.45f;
                float dmg = 16f + bot.WeaponTier * 7f;
                bot.Cooldown = (bot.Weapon == RoyaleWeapon.Railgun ? 20 : 12) + (isHeuristicRival ? 6 : 0);
                bool trackShot = AllBotsUseNeuralNet || bot.Id == 0;
                float shotAngle = isHeuristicRival
                    ? bot.Angle + (float)((_rng.NextDouble() * 2.0 - 1.0) * 0.42)
                    : bot.Angle;
                _projectiles.Add(new RoyaleProjectile
                {
                    OwnerId = bot.Id,
                    X = bot.X + MathF.Cos(shotAngle) * 0.02f,
                    Y = bot.Y + MathF.Sin(shotAngle) * 0.02f,
                    Vx = MathF.Cos(shotAngle) * projSpeed,
                    Vy = MathF.Sin(shotAngle) * projSpeed,
                    Damage = dmg,
                    Weapon = bot.Weapon,
                    FiredState = trackShot ? (float[])bot.StateBuffer.Clone() : null,
                    FiredOutputs = trackShot ? (float[])bot.PendingOutputs.Clone() : null
                });
                if (action == 4) return;
            }
        }

        switch (action)
        {
            case 0 when enemy != null:
                bot.Angle = RotateToward(bot.Angle, MathF.Atan2(enemy.Y - bot.Y, enemy.X - bot.X), maxTurn);
                break;
            case 1 when loot != null:
                bot.Angle = RotateToward(bot.Angle, MathF.Atan2(loot.Y - bot.Y, loot.X - bot.X), maxTurn);
                break;
            case 2:
                bot.Angle = RotateToward(bot.Angle, MathF.Atan2(0.5f - bot.Y, 0.5f - bot.X), maxTurn);
                break;
            case 3 when enemy != null:
                bot.Angle = RotateToward(bot.Angle, MathF.Atan2(enemy.Y - bot.Y, enemy.X - bot.X) + MathF.PI * 0.5f, maxTurn);
                break;
            case 4 when enemy != null:
                bot.Angle = RotateToward(bot.Angle, MathF.Atan2(enemy.Y - bot.Y, enemy.X - bot.X), maxTurn);
                break;
        }

        bot.X = Math.Clamp(bot.X + MathF.Cos(bot.Angle) * speed, 0.03f, 0.97f);
        bot.Y = Math.Clamp(bot.Y + MathF.Sin(bot.Angle) * speed, 0.03f, 0.97f);
    }

    private void ResolveBotCollisions()
    {
        const float minDist = 0.026f;
        const float minDistSq = minDist * minDist;

        for (int i = 0; i < _bots.Count; i++)
        {
            var a = _bots[i];
            if (!a.Alive) continue;

            for (int j = i + 1; j < _bots.Count; j++)
            {
                var b = _bots[j];
                if (!b.Alive) continue;

                float dx = b.X - a.X;
                float dy = b.Y - a.Y;
                float distSq = dx * dx + dy * dy;
                if (distSq >= minDistSq) continue;

                float nx, ny, dist;
                if (distSq < 1e-8f)
                {
                    float ang = (a.Id + b.Id) * 0.7f;
                    nx = MathF.Cos(ang);
                    ny = MathF.Sin(ang);
                    dist = 0f;
                }
                else
                {
                    dist = MathF.Sqrt(distSq);
                    nx = dx / dist;
                    ny = dy / dist;
                }

                float push = (minDist - dist) * 0.5f;
                a.X = Math.Clamp(a.X - nx * push, 0.03f, 0.97f);
                a.Y = Math.Clamp(a.Y - ny * push, 0.03f, 0.97f);
                b.X = Math.Clamp(b.X + nx * push, 0.03f, 0.97f);
                b.Y = Math.Clamp(b.Y + ny * push, 0.03f, 0.97f);
            }
        }
    }

    private int SelectCompetitiveRivalAction(RoyaleBot bot, RoyaleBot? enemy, RoyaleLoot? loot, bool allowMistakes = false)
    {
        if (allowMistakes && _rng.NextDouble() < 0.32)
            return _rng.Next(OutputDim);

        // 1. Retreat inward when touching or outside the storm boundary (slower reaction when allowMistakes)
        float zoneTrigger = allowMistakes ? ZoneRadius * 1.12f : ZoneRadius * 0.97f;
        if (Distance(bot.X, bot.Y, 0.5f, 0.5f) > zoneTrigger)
            return 2; // Zone

        // 2. Fire when an enemy is within engagement range and off cooldown
        float shootRange = allowMistakes ? 0.42f : 0.68f;
        if (enemy != null && bot.Cooldown == 0 && Distance(bot.X, bot.Y, enemy.X, enemy.Y) <= shootRange)
            return 4; // Shoot

        // 3. Pick up nearby loot if low on HP/shield/weapon or loot is closer than enemy
        float eDist = enemy != null ? Distance(bot.X, bot.Y, enemy.X, enemy.Y) : 2f;
        float lDist = loot != null ? Distance(bot.X, bot.Y, loot.X, loot.Y) : 2f;
        if (loot != null && (bot.Hp < 65f || bot.WeaponTier < 2 || lDist < eDist * 0.75f))
            return 1; // Loot

        // 4. Brief dodge only when very close and wounded; otherwise push in for decisive duels
        if (!allowMistakes && enemy != null && eDist < 0.16f && bot.Cooldown > 4 && bot.Hp < 45f)
            return 3; // Dodge

        // 5. Hunt nearest enemy
        return enemy != null ? 0 : 2;
    }

    private void CommitBotExperience(RoyaleBot b)
    {
        if (!b.HasPendingTransition) return;

        float[] target;
        if (b.StepReward < -0.5f)
        {
            // Taking damage / dying in a firefight shouldn't train the bot to stop shooting and spam Loot.
            // Instead, reinforce Dodge if under incoming Threat, or Zone if outside the safe circle.
            target = new float[5];
            for (int i = 0; i < 5; i++)
                target[i] = Math.Clamp(b.PendingOutputs[i], 0.05f, 0.90f);

            if (Distance(b.X, b.Y, 0.5f, 0.5f) > ZoneRadius)
            {
                target[2] = 0.85f;
            }
            else if (b.StateBuffer[8] > 0.35f)
            {
                target[3] = Math.Max(target[3], 0.78f);
            }
            else if (b.PendingAction == 1 || b.PendingAction == 2)
            {
                target[b.PendingAction] = 0.0f;
            }
        }
        else
        {
            float[]? oracleVec = null;
            float oracleW = 0f;
            if (b.Generation <= 5 && b.TotalWins == 0 && b.PendingOracleAction >= 0 && b.PendingOracleAction < 5)
            {
                oracleVec = new float[5];
                oracleVec[b.PendingOracleAction] = 1.0f;
                oracleW = 0.45f * (1.0f - (b.Generation - 1) / 5.0f);
            }
            target = RewardSystem.BuildTargetVector(5, b.PendingOutputs, b.PendingAction, b.StepReward, oracleVec, oracleW);
        }

        float priority = 1.0f + Math.Min(6.0f, Math.Abs(b.StepReward) * 1.2f);
        b.Buffer.Add(b.PendingState, b.PendingAction, b.StepReward, target, priority);
        if (b.RecentEpisodeSteps.Count >= 6)
            b.RecentEpisodeSteps.RemoveAt(0);
        b.RecentEpisodeSteps.Add(((float[])b.PendingState.Clone(), b.PendingAction, (float[])b.PendingOutputs.Clone()));
        b.HasPendingTransition = false;
    }

    private void TrainAllBotsFromMatch()
    {
        RoyaleBot? winner = null;
        foreach (var b in _bots)
        {
            if (b.EliminationRank == 1 && b.Buffer.Count >= 16)
            {
                winner = b;
                break;
            }
        }

        for (int idx = 0; idx < _activeBotCount; idx++)
        {
            var b = _bots[idx];
            if (!AllBotsUseNeuralNet && b.Id != 0) continue;
            b.Generation++;

            // Placement-based reward shaping so bots learn that winning and Top-3 placement matter
            float placementReward = b.EliminationRank switch
            {
                1 => 8.0f,
                <= 3 => 4.5f,
                <= 10 => 0.8f,
                _ when b.EliminationRank > _activeBotCount / 2 => -1.2f,
                _ => 0f
            };
            if (placementReward != 0f && b.RecentEpisodeSteps.Count > 0)
            {
                float prio = 1.5f + Math.Abs(placementReward) * 0.6f;
                foreach (var (st, act, outs) in b.RecentEpisodeSteps)
                {
                    float[] tgt = RewardSystem.BuildTargetVector(5, outs, act, placementReward);
                    b.Buffer.Add(st, act, placementReward, tgt, prio);
                }
            }

            if (b.Buffer.Count >= 8)
            {
                for (int u = 0; u < 6; u++)
                {
                    var (inputs, targets) = b.Buffer.SampleBatch(24, _rng);
                    b.LastLoss = b.Brain.TrainStep(inputs, targets, 0.008f, 0f);
                }
            }

            // Evolutionary distillation: bottom-half bots learn from the match winner's replay buffer
            if (winner != null && b.Id != winner.Id && b.EliminationRank > _activeBotCount / 2)
            {
                for (int u = 0; u < 2; u++)
                {
                    var (winInputs, winTargets) = winner.Buffer.SampleBatch(24, _rng);
                    b.LastLoss = b.Brain.TrainStep(winInputs, winTargets, 0.006f, 0f);
                }
            }
        }
    }

    public void Dispose()
    {
        foreach (var b in _bots) b.Dispose();
    }
}
