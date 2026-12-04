using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

public enum ResourceKind
{
    Food,
    Energy,
    Ammo
}

public enum EnemyBehavior
{
    Patrol,
    Aggressive,
    Fleeing
}

public sealed class SurvivalResource
{
    public float X { get; set; }
    public float Y { get; set; }
    public ResourceKind Kind { get; set; }
}

public sealed class SurvivalEnemy
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Vx { get; set; }
    public float Vy { get; set; }
    public float Hp { get; set; } = 30f;
    public EnemyBehavior Behavior { get; set; } = EnemyBehavior.Patrol;
}

public sealed class CombatEffect
{
    public float X { get; set; }
    public float Y { get; set; }
    public string? Text { get; set; }
    public int Ttl { get; set; }
    public bool IsExplosion { get; set; }
}

public readonly record struct ObstacleRect(float X, float Y, float W, float H);

/// <summary>
/// NeuroSurvival: Procedural survival arena where the 103KNN agent must gather food, energy,
/// and ammo, use shelter, and decide when to attack or flee. Never resets on time while alive.
/// </summary>
public sealed class SurvivalEnvironment : IGameEnvironment
{
    public string Id => "survival";
    public string DisplayName => "NeuroSurvival";
    public string Description => "Supervivencia autónoma: recursos, refugio, enemigos adaptativos y combate.";
    public int InputDim => 10;
    public int OutputDim => 6;
    public string[] InputLabels => new[]
    {
        "Health", "Energy", "Ammo",
        "Enemy Dist", "Enemy ΔX", "Enemy ΔY",
        "Res Dist", "Res ΔX", "Res ΔY",
        "Shelter Dist"
    };
    public string[] ActionLabels => new[] { "Norte", "Sur", "Oeste", "Este", "Atacar", "Refugio" };

    public float PlayerX { get; private set; } = 0.5f;
    public float PlayerY { get; private set; } = 0.5f;
    public float PlayerAngle { get; private set; } = 0f;
    public float Health { get; private set; } = 100f;
    public float Energy { get; private set; } = 100f;
    public int Ammo { get; private set; } = 6;
    public const int MaxAmmo = 12;

    public float ShelterX { get; private set; } = 0.2f;
    public float ShelterY { get; private set; } = 0.2f;
    public float ShelterRadius { get; } = 0.10f;
    public bool IsInShelter => Distance(PlayerX, PlayerY, ShelterX, ShelterY) <= ShelterRadius;

    public int EnemiesEliminated { get; private set; }
    public int ResourcesCollected { get; private set; }
    public int BestSurvivalSteps { get; private set; }

    // Visual feedback for last attack shot
    public (float X1, float Y1, float X2, float Y2)? LastShotLine { get; private set; }

    private readonly List<ObstacleRect> _obstacles = new();
    private readonly List<SurvivalResource> _resources = new();
    private readonly List<SurvivalEnemy> _enemies = new();
    private readonly List<CombatEffect> _effects = new();

    public IReadOnlyList<ObstacleRect> Obstacles => _obstacles;
    public IReadOnlyList<SurvivalResource> Resources => _resources;
    public IReadOnlyList<SurvivalEnemy> Enemies => _enemies;
    public IReadOnlyList<CombatEffect> Effects => _effects;

    public double CurrentScore => StepCount + EnemiesEliminated * 25 + ResourcesCollected * 10;
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    private Random _rng = new(103);

    public SurvivalEnvironment()
    {
        Reset();
    }

    public void Reset(int? seed = null)
    {
        _rng = seed.HasValue ? new Random(seed.Value) : new Random(Environment.TickCount);

        PlayerX = 0.5f;
        PlayerY = 0.5f;
        Health = 100f;
        Energy = 100f;
        Ammo = 6;
        StepCount = 0;
        EnemiesEliminated = 0;
        ResourcesCollected = 0;
        IsEpisodeOver = false;
        LastShotLine = null;

        // Procedural shelter position
        ShelterX = 0.16f + (float)_rng.NextDouble() * 0.68f;
        ShelterY = 0.16f + (float)_rng.NextDouble() * 0.68f;

        // Procedural obstacles
        _obstacles.Clear();
        for (int i = 0; i < 5; i++)
        {
            float w = 0.06f + (float)_rng.NextDouble() * 0.05f;
            float h = 0.06f + (float)_rng.NextDouble() * 0.05f;
            float x = 0.10f + (float)_rng.NextDouble() * 0.75f;
            float y = 0.10f + (float)_rng.NextDouble() * 0.75f;
            if (Distance(x + w / 2, y + h / 2, PlayerX, PlayerY) < 0.14f) continue;
            if (Distance(x + w / 2, y + h / 2, ShelterX, ShelterY) < 0.16f) continue;
            _obstacles.Add(new ObstacleRect(x, y, w, h));
        }

        // Initial resources
        _resources.Clear();
        for (int i = 0; i < 6; i++)
            SpawnResource((ResourceKind)(i % 3));

        // Initial enemies
        _enemies.Clear();
        _effects.Clear();
        for (int i = 0; i < 4; i++)
            SpawnEnemy();
    }

    private void SpawnResource(ResourceKind kind)
    {
        for (int attempt = 0; attempt < 25; attempt++)
        {
            float x = 0.06f + (float)_rng.NextDouble() * 0.88f;
            float y = 0.06f + (float)_rng.NextDouble() * 0.88f;
            if (!IsBlocked(x, y))
            {
                _resources.Add(new SurvivalResource { X = x, Y = y, Kind = kind });
                return;
            }
        }
    }

    private void SpawnEnemy()
    {
        for (int attempt = 0; attempt < 30; attempt++)
        {
            float x = 0.06f + (float)_rng.NextDouble() * 0.88f;
            float y = 0.06f + (float)_rng.NextDouble() * 0.88f;
            if (!IsBlocked(x, y) &&
                Distance(x, y, PlayerX, PlayerY) > 0.25f &&
                Distance(x, y, ShelterX, ShelterY) > ShelterRadius + 0.05f)
            {
                _enemies.Add(new SurvivalEnemy
                {
                    X = x,
                    Y = y,
                    Vx = ((float)_rng.NextDouble() - 0.5f) * 0.01f,
                    Vy = ((float)_rng.NextDouble() - 0.5f) * 0.01f,
                    Hp = 30f,
                    Behavior = EnemyBehavior.Patrol
                });
                return;
            }
        }
    }

    private bool IsBlocked(float x, float y)
    {
        if (x < 0.03f || x > 0.97f || y < 0.03f || y > 0.97f) return true;
        foreach (var o in _obstacles)
        {
            if (x >= o.X - 0.015f && x <= o.X + o.W + 0.015f &&
                y >= o.Y - 0.015f && y <= o.Y + o.H + 0.015f)
                return true;
        }
        return false;
    }

    private static float Distance(float x1, float y1, float x2, float y2)
    {
        float dx = x2 - x1;
        float dy = y2 - y1;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private SurvivalEnemy? FindNearestEnemy(out float dist)
    {
        SurvivalEnemy? best = null;
        dist = 1.5f;
        foreach (var e in _enemies)
        {
            float d = Distance(PlayerX, PlayerY, e.X, e.Y);
            if (d < dist)
            {
                dist = d;
                best = e;
            }
        }
        return best;
    }

    private SurvivalResource? FindPriorityResource(out float dist)
    {
        ResourceKind? preferred = null;
        if (Health < 55f) preferred = ResourceKind.Food;
        else if (Energy < 55f) preferred = ResourceKind.Energy;
        else if (Ammo <= 2) preferred = ResourceKind.Ammo;

        SurvivalResource? best = null;
        dist = 1.5f;

        foreach (var r in _resources)
        {
            float d = Distance(PlayerX, PlayerY, r.X, r.Y);
            float effective = (preferred.HasValue && r.Kind == preferred.Value) ? d * 0.55f : d;
            if (best == null || effective < dist)
            {
                dist = effective;
                best = r;
            }
        }

        if (best != null) dist = Distance(PlayerX, PlayerY, best.X, best.Y);
        return best;
    }

    public float[] GetState()
    {
        var enemy = FindNearestEnemy(out float eDist);
        var res = FindPriorityResource(out float rDist);
        float shelterDist = Distance(PlayerX, PlayerY, ShelterX, ShelterY);

        float eDx = enemy != null ? (enemy.X - PlayerX) * 0.5f + 0.5f : 0.5f;
        float eDy = enemy != null ? (enemy.Y - PlayerY) * 0.5f + 0.5f : 0.5f;
        float rDx = res != null ? (res.X - PlayerX) * 0.5f + 0.5f : 0.5f;
        float rDy = res != null ? (res.Y - PlayerY) * 0.5f + 0.5f : 0.5f;

        return new[]
        {
            Math.Clamp(Health / 100f, 0f, 1f),
            Math.Clamp(Energy / 100f, 0f, 1f),
            Math.Clamp((float)Ammo / MaxAmmo, 0f, 1f),
            Math.Clamp(eDist / 1.4f, 0f, 1f),
            Math.Clamp(eDx, 0f, 1f),
            Math.Clamp(eDy, 0f, 1f),
            Math.Clamp(rDist / 1.4f, 0f, 1f),
            Math.Clamp(rDx, 0f, 1f),
            Math.Clamp(rDy, 0f, 1f),
            Math.Clamp(shelterDist / 1.4f, 0f, 1f)
        };
    }

    public float[]? GetOracleTarget()
    {
        var enemy = FindNearestEnemy(out float eDist);
        var res = FindPriorityResource(out _);

        // Attack if enemy is close and we have ammo
        if (enemy != null && eDist < 0.18f && Ammo > 0)
            return OneHot(4);

        // Retreat to shelter if low HP or unarmed with close enemy
        if ((Health < 35f || (enemy != null && eDist < 0.16f && Ammo == 0)) && !IsInShelter)
            return OneHot(5);

        // Otherwise move toward priority resource, avoiding blocked directions
        if (res != null)
        {
            int bestAct = 5;
            float bestDist = float.MaxValue;
            float step = 0.016f;
            (int act, float dx, float dy)[] dirs =
            {
                (0, 0f, -step),
                (1, 0f, step),
                (2, -step, 0f),
                (3, step, 0f)
            };

            foreach (var (act, dx, dy) in dirs)
            {
                float cx = PlayerX + dx;
                float cy = PlayerY + dy;
                if (IsBlocked(cx, cy)) continue;
                float d = Distance(cx, cy, res.X, res.Y);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestAct = act;
                }
            }
            return OneHot(bestAct);
        }

        return OneHot(5);
    }

    private static float[] OneHot(int index)
    {
        var arr = new float[6];
        arr[index] = 1f;
        return arr;
    }

    public StepOutcome Step(int action)
    {
        StepCount++;
        if (StepCount > BestSurvivalSteps) BestSurvivalSteps = StepCount;
        LastShotLine = null;

        float speed = Energy > 15f ? 0.016f : 0.009f;
        float nx = PlayerX;
        float ny = PlayerY;

        switch (action)
        {
            case 0: ny -= speed; break; // North
            case 1: ny += speed; break; // South
            case 2: nx -= speed; break; // West
            case 3: nx += speed; break; // East
            case 5: // Move toward Shelter
                float sx = ShelterX - PlayerX;
                float sy = ShelterY - PlayerY;
                float sd = MathF.Sqrt(sx * sx + sy * sy);
                if (sd > 0.01f)
                {
                    nx += (sx / sd) * speed;
                    ny += (sy / sd) * speed;
                }
                break;
        }

        float reward = 0.04f; // Survival reward per step
        bool collidedWithWall = false;

        if (!IsBlocked(nx, ny))
        {
            float mdx = nx - PlayerX;
            float mdy = ny - PlayerY;
            if (MathF.Abs(mdx) > 1e-5f || MathF.Abs(mdy) > 1e-5f)
                PlayerAngle = MathF.Atan2(mdy, mdx);
            PlayerX = nx;
            PlayerY = ny;
        }
        else if (action is 0 or 1 or 2 or 3 or 5)
        {
            // Penalize wall/obstacle collisions even inside the safe zone
            collidedWithWall = true;
            Health -= 1.0f;
            reward -= 1.5f;
        }

        // Decay visual combat effects
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            _effects[i].Ttl--;
            if (_effects[i].Ttl <= 0) _effects.RemoveAt(i);
        }

        // Attack action
        if (action == 4)
        {
            if (Ammo > 0)
            {
                Ammo--;
                var target = FindNearestEnemy(out float eDist);
                if (target != null && eDist <= 0.24f)
                {
                    PlayerAngle = MathF.Atan2(target.Y - PlayerY, target.X - PlayerX);
                    LastShotLine = (PlayerX, PlayerY, target.X, target.Y);
                    target.Hp -= 20f;
                    _effects.Add(new CombatEffect { X = target.X, Y = target.Y, Text = "20", Ttl = 14, IsExplosion = false });
                    reward += 1.5f;
                    if (target.Hp <= 0f)
                    {
                        _effects.Add(new CombatEffect { X = target.X, Y = target.Y, Text = null, Ttl = 18, IsExplosion = true });
                        _enemies.Remove(target);
                        EnemiesEliminated++;
                        reward += 5.0f;
                    }
                }
                else
                {
                    reward -= 0.2f; // Wasted shot
                }
            }
            else
            {
                reward -= 0.2f;
            }
        }

        // Shelter regeneration (no shelter bonus if colliding with a wall)
        if (IsInShelter)
        {
            Health = Math.Min(100f, Health + 0.25f);
            Energy = Math.Min(100f, Energy + 0.35f);
            if (!collidedWithWall && (Health < 60f || Energy < 60f)) reward += 0.10f;
        }
        else
        {
            Energy = Math.Max(0f, Energy - 0.09f);
        }

        if (Energy <= 0f)
            Health -= 0.35f;

        // Collect resources
        for (int i = _resources.Count - 1; i >= 0; i--)
        {
            var r = _resources[i];
            if (Distance(PlayerX, PlayerY, r.X, r.Y) < 0.035f)
            {
                switch (r.Kind)
                {
                    case ResourceKind.Food:
                        Health = Math.Min(100f, Health + 28f);
                        reward += 4.0f;
                        break;
                    case ResourceKind.Energy:
                        Energy = Math.Min(100f, Energy + 35f);
                        reward += 3.5f;
                        break;
                    case ResourceKind.Ammo:
                        Ammo = Math.Min(MaxAmmo, Ammo + 4);
                        reward += 2.5f;
                        break;
                }
                ResourcesCollected++;
                var kind = r.Kind;
                _resources.RemoveAt(i);
                SpawnResource(kind);
            }
        }

        // Update adaptive enemies
        UpdateEnemies(ref reward);

        // Gradually maintain enemy pressure as survival continues
        if (_enemies.Count < 4 + Math.Min(4, StepCount / 400) && _rng.NextDouble() < 0.03)
            SpawnEnemy();

        if (Health <= 0f)
        {
            Health = 0f;
            IsEpisodeOver = true;
            return new StepOutcome(-10f, true, StepCount >= 250, CurrentScore);
        }

        // Never reset on time while surviving!
        return new StepOutcome(reward, false, StepCount >= 250, CurrentScore);
    }

    private void UpdateEnemies(ref float reward)
    {
        bool playerInShelter = IsInShelter;

        foreach (var e in _enemies)
        {
            float d = Distance(e.X, e.Y, PlayerX, PlayerY);

            // Adaptive enemy behavior transitions (only flee when critically injured)
            if (e.Hp <= 10f)
                e.Behavior = EnemyBehavior.Fleeing;
            else if (d < 0.36f && !playerInShelter)
                e.Behavior = EnemyBehavior.Aggressive;
            else
                e.Behavior = EnemyBehavior.Patrol;

            float eSpeed = e.Behavior switch
            {
                EnemyBehavior.Aggressive => 0.0125f,
                EnemyBehavior.Fleeing => 0.0115f,
                _ => 0.0065f
            };

            float dx = PlayerX - e.X;
            float dy = PlayerY - e.Y;
            float len = MathF.Max(1e-4f, MathF.Sqrt(dx * dx + dy * dy));

            if (e.Behavior == EnemyBehavior.Aggressive)
            {
                e.Vx = (dx / len) * eSpeed;
                e.Vy = (dy / len) * eSpeed;
            }
            else if (e.Behavior == EnemyBehavior.Fleeing)
            {
                e.Vx = -(dx / len) * eSpeed;
                e.Vy = -(dy / len) * eSpeed;
            }
            else if (_rng.NextDouble() < 0.05)
            {
                e.Vx = ((float)_rng.NextDouble() - 0.5f) * 2f * eSpeed;
                e.Vy = ((float)_rng.NextDouble() - 0.5f) * 2f * eSpeed;
            }

            float enx = e.X + e.Vx;
            float eny = e.Y + e.Vy;

            // Enemies cannot enter the safe shelter dome
            float distToShelter = Distance(enx, eny, ShelterX, ShelterY);
            if (!IsBlocked(enx, eny) && distToShelter > ShelterRadius + 0.02f)
            {
                e.X = enx;
                e.Y = eny;
            }
            else if (Distance(e.X, e.Y, ShelterX, ShelterY) <= ShelterRadius + 0.02f)
            {
                // Push enemy radially out if it ever touches inside the safe zone
                float sx = e.X - ShelterX;
                float sy = e.Y - ShelterY;
                float sLen = MathF.Max(1e-4f, MathF.Sqrt(sx * sx + sy * sy));
                e.X = ShelterX + (sx / sLen) * (ShelterRadius + 0.025f);
                e.Y = ShelterY + (sy / sLen) * (ShelterRadius + 0.025f);
            }
            else
            {
                e.Vx = -e.Vx;
                e.Vy = -e.Vy;
            }

            // Enemy contact damage
            if (Distance(e.X, e.Y, PlayerX, PlayerY) < 0.032f && !playerInShelter)
            {
                Health -= 8f;
                reward -= 2.5f;
            }
        }
    }
}
