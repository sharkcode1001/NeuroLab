using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

public enum CreatureElement
{
    Aqua,
    Pyro,
    Volt,
    Terra
}

public sealed class BattleCreature
{
    public string Name { get; set; } = "";
    public CreatureElement Element { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Angle { get; set; }
    public int Level { get; set; } = 1;
    public int EvolutionStage { get; set; } = 1;
    public int Xp { get; set; }
    public float Hp { get; set; }
    public float MaxHp { get; set; }
    public float Energy { get; set; }
    public float MaxEnergy { get; set; } = 100f;
    public float Attack { get; set; }
    public float Defense { get; set; }
    public int ShieldTimer { get; set; }
    public int SpecialCooldown { get; set; }
    public int[] SkillLevels { get; } = { 1, 1, 1, 1 };
}

public sealed class ArenaProjectile
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float Damage { get; set; }
    public bool FromPlayer { get; set; }
    public bool IsSpecial { get; set; }
    public CreatureElement Element { get; set; }
}

public sealed class ArenaEffect
{
    public float X { get; set; }
    public float Y { get; set; }
    public string Text { get; set; } = "";
    public bool IsHeal { get; set; }
    public bool IsNova { get; set; }
    public int Ttl { get; set; }
}

/// <summary>
/// NeuroArena: Real-time 2D Champion Colosseum where the 103KNN agent moves, dodges,
/// fires skill-shots, levels up, upgrades abilities, and competes in automatic tournaments.
/// </summary>
public sealed class ArenaEnvironment : IGameEnvironment
{
    public string Id => "arena";
    public string DisplayName => "NeuroArena";
    public string Description => "Coliseo 2D en tiempo real: movimiento, habilidades mejorables y torneos.";
    public int InputDim => 8;
    public int OutputDim => 6;
    public string[] InputLabels => new[]
    {
        "My HP", "My Energy", "Enemy HP", "Enemy Dist",
        "Enemy Angle", "Hazard Dist", "Level", "Special Ready"
    };
    public string[] ActionLabels => new[] { "Acercar", "Esquivar", "Disparo", "Nova", "Escudo", "Curar" };

    public BattleCreature PlayerCreature { get; private set; } = new();
    public BattleCreature EnemyCreature { get; private set; } = new();
    public List<ArenaProjectile> Projectiles { get; } = new();
    public List<ArenaEffect> Effects { get; } = new();

    public int TournamentNumber { get; private set; } = 1;
    public int MatchRound { get; private set; } = 1;
    public int TournamentsWon { get; private set; }
    public int BattlesWon { get; private set; }
    public string LastTurnSummary { get; private set; } = "Coliseo listo";

    public double CurrentScore => BattlesWon * 100 + PlayerCreature.Level * 40;
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    private int _enemyAttackCd;
    private int _strafeDir = 1;
    private Random _rng = new(103);

    public ArenaEnvironment()
    {
        Reset();
    }

    public void Reset(int? seed = null)
    {
        _rng = seed.HasValue ? new Random(seed.Value) : new Random(Environment.TickCount);
        Projectiles.Clear();
        Effects.Clear();
        TournamentNumber = 1;
        MatchRound = 1;
        StepCount = 0;
        IsEpisodeOver = false;

        var elem = (CreatureElement)_rng.Next(4);
        PlayerCreature = CreateCreature(elem, level: 1, isPlayer: true);
        PlayerCreature.X = 0.28f;
        PlayerCreature.Y = 0.52f;
        SpawnTournamentOpponent();
    }

    private BattleCreature CreateCreature(CreatureElement elem, int level, bool isPlayer)
    {
        string prefix = elem switch
        {
            CreatureElement.Aqua => isPlayer ? "Aquafin" : "Tidefang",
            CreatureElement.Pyro => isPlayer ? "Pyrodrake" : "Ignisaur",
            CreatureElement.Volt => isPlayer ? "Voltclaw" : "Sparkwyrm",
            _ => isPlayer ? "Terradon" : "Craghorn"
        };

        float baseHp = 100f + level * 25f;
        return new BattleCreature
        {
            Name = prefix,
            Element = elem,
            Level = level,
            EvolutionStage = level >= 5 ? 3 : (level >= 3 ? 2 : 1),
            MaxHp = baseHp,
            Hp = baseHp,
            Energy = 70f,
            MaxEnergy = 100f,
            Attack = 14f + level * 4f,
            Defense = 3f + level * 1.5f
        };
    }

    private void SpawnTournamentOpponent()
    {
        var elem = (CreatureElement)_rng.Next(4);
        int oppLevel = Math.Max(1, PlayerCreature.Level - 1 + MatchRound);
        EnemyCreature = CreateCreature(elem, oppLevel, isPlayer: false);
        EnemyCreature.X = 0.72f;
        EnemyCreature.Y = 0.52f;
        EnemyCreature.Angle = MathF.PI;
        _enemyAttackCd = 15;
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
        float dist = Distance(PlayerCreature.X, PlayerCreature.Y, EnemyCreature.X, EnemyCreature.Y);
        float angToEnemy = MathF.Atan2(EnemyCreature.Y - PlayerCreature.Y, EnemyCreature.X - PlayerCreature.X);
        float relAng = NormalizeAngle(angToEnemy - PlayerCreature.Angle) / MathF.PI * 0.5f + 0.5f;

        float minProj = 1.0f;
        foreach (var p in Projectiles)
        {
            if (p.FromPlayer) continue;
            float d = Distance(PlayerCreature.X, PlayerCreature.Y, p.X, p.Y);
            if (d < minProj) minProj = d;
        }

        return new[]
        {
            Math.Clamp(PlayerCreature.Hp / PlayerCreature.MaxHp, 0f, 1f),
            Math.Clamp(PlayerCreature.Energy / PlayerCreature.MaxEnergy, 0f, 1f),
            Math.Clamp(EnemyCreature.Hp / EnemyCreature.MaxHp, 0f, 1f),
            Math.Clamp(dist / 0.9f, 0f, 1f),
            Math.Clamp(relAng, 0f, 1f),
            Math.Clamp(minProj / 0.5f, 0f, 1f),
            Math.Clamp(PlayerCreature.Level / 10f, 0f, 1f),
            PlayerCreature.SpecialCooldown == 0 && PlayerCreature.Energy >= 35f ? 1f : 0f
        };
    }

    public float[]? GetOracleTarget()
    {
        float dist = Distance(PlayerCreature.X, PlayerCreature.Y, EnemyCreature.X, EnemyCreature.Y);

        foreach (var p in Projectiles)
        {
            if (!p.FromPlayer && Distance(PlayerCreature.X, PlayerCreature.Y, p.X, p.Y) < 0.14f)
                return OneHot(1); // Dodge incoming projectile
        }

        if (PlayerCreature.Hp / PlayerCreature.MaxHp < 0.35f && PlayerCreature.Energy >= 30f)
            return OneHot(5); // Heal

        if (dist < 0.24f && PlayerCreature.Energy >= 35f && PlayerCreature.SpecialCooldown == 0)
            return OneHot(3); // Nova AoE

        if (dist > 0.38f)
            return OneHot(0); // Move closer

        if (_rng.NextDouble() < 0.35)
            return OneHot(1); // Strafe/Dodge

        return OneHot(2); // Fire Projectile
    }

    private static float[] OneHot(int i)
    {
        var arr = new float[6];
        arr[i] = 1f;
        return arr;
    }

    public StepOutcome Step(int action)
    {
        StepCount++;
        if (PlayerCreature.ShieldTimer > 0) PlayerCreature.ShieldTimer--;
        if (EnemyCreature.ShieldTimer > 0) EnemyCreature.ShieldTimer--;
        if (PlayerCreature.SpecialCooldown > 0) PlayerCreature.SpecialCooldown--;
        if (EnemyCreature.SpecialCooldown > 0) EnemyCreature.SpecialCooldown--;

        PlayerCreature.Energy = Math.Min(PlayerCreature.MaxEnergy, PlayerCreature.Energy + 0.8f);
        EnemyCreature.Energy = Math.Min(EnemyCreature.MaxEnergy, EnemyCreature.Energy + 0.7f);

        for (int i = Effects.Count - 1; i >= 0; i--)
        {
            Effects[i].Ttl--;
            if (Effects[i].Ttl <= 0) Effects.RemoveAt(i);
        }

        float reward = 0.02f;
        float angToEnemy = MathF.Atan2(EnemyCreature.Y - PlayerCreature.Y, EnemyCreature.X - PlayerCreature.X);
        PlayerCreature.Angle = angToEnemy;
        float dist = Distance(PlayerCreature.X, PlayerCreature.Y, EnemyCreature.X, EnemyCreature.Y);
        float moveSpeed = 0.014f;

        switch (action)
        {
            case 0: // Move toward rival
                MoveInColosseum(PlayerCreature, MathF.Cos(angToEnemy) * moveSpeed, MathF.Sin(angToEnemy) * moveSpeed);
                reward += dist > 0.25f ? 0.08f : -0.02f;
                break;

            case 1: // Strafe / Dodge perpendicular
                if (StepCount % 25 == 0) _strafeDir = -_strafeDir;
                float strafeAng = angToEnemy + _strafeDir * MathF.PI * 0.5f;
                MoveInColosseum(PlayerCreature, MathF.Cos(strafeAng) * moveSpeed * 1.15f, MathF.Sin(strafeAng) * moveSpeed * 1.15f);
                break;

            case 2: // Fire skill-shot projectile (uses SkillLevels[0])
                if (StepCount % 3 == 0 || true)
                {
                    float dmg = PlayerCreature.Attack + PlayerCreature.SkillLevels[0] * 4f;
                    Projectiles.Add(new ArenaProjectile
                    {
                        X = PlayerCreature.X + MathF.Cos(angToEnemy) * 0.03f,
                        Y = PlayerCreature.Y + MathF.Sin(angToEnemy) * 0.03f,
                        Vx = MathF.Cos(angToEnemy) * 0.026f,
                        Vy = MathF.Sin(angToEnemy) * 0.026f,
                        Damage = dmg,
                        FromPlayer = true,
                        Element = PlayerCreature.Element
                    });
                    LastTurnSummary = $"{PlayerCreature.Name}: Disparo (Nv.{PlayerCreature.SkillLevels[0]})";
                }
                break;

            case 3: // Elemental Nova AoE (uses SkillLevels[1])
                if (PlayerCreature.Energy >= 35f && PlayerCreature.SpecialCooldown == 0)
                {
                    PlayerCreature.Energy -= 35f;
                    PlayerCreature.SpecialCooldown = 14;
                    Effects.Add(new ArenaEffect { X = PlayerCreature.X, Y = PlayerCreature.Y, IsNova = true, Text = "NOVA!", Ttl = 10 });
                    if (dist <= 0.28f)
                    {
                        float dmg = PlayerCreature.Attack * 2.1f + PlayerCreature.SkillLevels[1] * 8f;
                        EnemyCreature.Hp -= dmg;
                        Effects.Add(new ArenaEffect { X = EnemyCreature.X, Y = EnemyCreature.Y - 0.04f, Text = $"-{dmg:F0}!", Ttl = 12 });
                        reward += 2.2f;
                    }
                    LastTurnSummary = $"{PlayerCreature.Name}: ¡NOVA Elemental (Nv.{PlayerCreature.SkillLevels[1]})!";
                }
                else reward -= 0.1f;
                break;

            case 4: // Shield Dash (uses SkillLevels[2])
                PlayerCreature.ShieldTimer = 14 + PlayerCreature.SkillLevels[2] * 2;
                MoveInColosseum(PlayerCreature, MathF.Cos(angToEnemy) * moveSpeed * 1.5f, MathF.Sin(angToEnemy) * moveSpeed * 1.5f);
                LastTurnSummary = $"{PlayerCreature.Name}: Escudo + Dash (Nv.{PlayerCreature.SkillLevels[2]})";
                break;

            case 5: // Heal / Overdrive (uses SkillLevels[3])
                if (PlayerCreature.Energy >= 30f && PlayerCreature.Hp < PlayerCreature.MaxHp)
                {
                    PlayerCreature.Energy -= 30f;
                    float heal = PlayerCreature.MaxHp * (0.22f + PlayerCreature.SkillLevels[3] * 0.04f);
                    PlayerCreature.Hp = Math.Min(PlayerCreature.MaxHp, PlayerCreature.Hp + heal);
                    Effects.Add(new ArenaEffect { X = PlayerCreature.X, Y = PlayerCreature.Y - 0.04f, Text = $"+{heal:F0} HP", IsHeal = true, Ttl = 12 });
                    reward += 1.0f;
                    LastTurnSummary = $"{PlayerCreature.Name}: Curación (Nv.{PlayerCreature.SkillLevels[3]})";
                }
                else reward -= 0.1f;
                break;
        }

        // Update Rival AI movement & attacks
        UpdateEnemyAi();

        // Update flying projectiles
        for (int i = Projectiles.Count - 1; i >= 0; i--)
        {
            var p = Projectiles[i];
            p.X += p.Vx;
            p.Y += p.Vy;

            if (Distance(p.X, p.Y, 0.5f, 0.5f) > 0.45f)
            {
                Projectiles.RemoveAt(i);
                continue;
            }

            if (p.FromPlayer && Distance(p.X, p.Y, EnemyCreature.X, EnemyCreature.Y) < 0.042f)
            {
                float dmg = p.Damage * (EnemyCreature.ShieldTimer > 0 ? 0.45f : 1.0f);
                EnemyCreature.Hp -= dmg;
                Effects.Add(new ArenaEffect { X = EnemyCreature.X, Y = EnemyCreature.Y - 0.04f, Text = $"-{dmg:F0}", Ttl = 10 });
                reward += 1.1f;
                Projectiles.RemoveAt(i);
            }
            else if (!p.FromPlayer && Distance(p.X, p.Y, PlayerCreature.X, PlayerCreature.Y) < 0.042f)
            {
                float dmg = p.Damage * (PlayerCreature.ShieldTimer > 0 ? 0.45f : 1.0f);
                PlayerCreature.Hp -= dmg;
                Effects.Add(new ArenaEffect { X = PlayerCreature.X, Y = PlayerCreature.Y - 0.04f, Text = $"-{dmg:F0}", Ttl = 10 });
                reward -= 0.9f;
                Projectiles.RemoveAt(i);
            }
        }

        // Check Rival defeat -> XP, Level Up, Skill Upgrade, Next Tournament Match!
        if (EnemyCreature.Hp <= 0f)
        {
            BattlesWon++;
            reward += 10.0f;
            AdvanceTournament();
            return new StepOutcome(reward, false, true, CurrentScore);
        }

        if (PlayerCreature.Hp <= 0f)
        {
            PlayerCreature.Hp = 0f;
            IsEpisodeOver = true;
            return new StepOutcome(-10f, true, BattlesWon >= 2, CurrentScore);
        }

        return new StepOutcome(reward, false, BattlesWon >= 2, CurrentScore);
    }

    private static void MoveInColosseum(BattleCreature c, float dx, float dy)
    {
        float nx = c.X + dx;
        float ny = c.Y + dy;
        float d = Distance(nx, ny, 0.5f, 0.5f);
        if (d <= 0.41f)
        {
            c.X = nx;
            c.Y = ny;
        }
    }

    private void UpdateEnemyAi()
    {
        float angToPlayer = MathF.Atan2(PlayerCreature.Y - EnemyCreature.Y, PlayerCreature.X - EnemyCreature.X);
        EnemyCreature.Angle = angToPlayer;
        float dist = Distance(EnemyCreature.X, EnemyCreature.Y, PlayerCreature.X, PlayerCreature.Y);

        // Orbit & approach player
        float moveAng = dist > 0.30f ? angToPlayer : angToPlayer + MathF.PI * 0.42f;
        MoveInColosseum(EnemyCreature, MathF.Cos(moveAng) * 0.0085f, MathF.Sin(moveAng) * 0.0085f);

        _enemyAttackCd--;
        if (_enemyAttackCd <= 0)
        {
            _enemyAttackCd = Math.Max(10, 20 - MatchRound * 2);
            Projectiles.Add(new ArenaProjectile
            {
                X = EnemyCreature.X + MathF.Cos(angToPlayer) * 0.03f,
                Y = EnemyCreature.Y + MathF.Sin(angToPlayer) * 0.03f,
                Vx = MathF.Cos(angToPlayer) * 0.020f,
                Vy = MathF.Sin(angToPlayer) * 0.020f,
                Damage = EnemyCreature.Attack * 0.9f,
                FromPlayer = false,
                Element = EnemyCreature.Element
            });
        }
    }

    private void AdvanceTournament()
    {
        PlayerCreature.Xp += 65;
        while (PlayerCreature.Xp >= 100)
        {
            PlayerCreature.Xp -= 100;
            PlayerCreature.Level++;
            PlayerCreature.MaxHp += 25f;
            PlayerCreature.Hp = Math.Min(PlayerCreature.MaxHp, PlayerCreature.Hp + 40f);
            PlayerCreature.Attack += 4f;

            // Upgrade one of the 4 skills automatically on level-up!
            int skillIdx = (PlayerCreature.Level - 2) % 4;
            if (skillIdx >= 0 && skillIdx < 4) PlayerCreature.SkillLevels[skillIdx]++;

            int newStage = PlayerCreature.Level >= 5 ? 3 : (PlayerCreature.Level >= 3 ? 2 : 1);
            if (newStage > PlayerCreature.EvolutionStage)
                PlayerCreature.EvolutionStage = newStage;

            Effects.Add(new ArenaEffect
            {
                X = PlayerCreature.X,
                Y = PlayerCreature.Y - 0.06f,
                Text = $"LEVEL UP! Lv.{PlayerCreature.Level}",
                IsHeal = true,
                Ttl = 18
            });
        }

        PlayerCreature.Hp = Math.Min(PlayerCreature.MaxHp, PlayerCreature.Hp + PlayerCreature.MaxHp * 0.35f);
        PlayerCreature.Energy = Math.Min(PlayerCreature.MaxEnergy, PlayerCreature.Energy + 40f);
        Projectiles.Clear();

        MatchRound++;
        if (MatchRound > 4)
        {
            TournamentsWon++;
            TournamentNumber++;
            MatchRound = 1;
        }
        SpawnTournamentOpponent();
    }
}
