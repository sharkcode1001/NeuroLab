using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

public enum TowerKind
{
    None,
    Arcane,
    Cannon,
    Frost,
    Tesla,
    Sniper
}

public enum TowerEnemyKind
{
    Swarm,
    Golem,
    Boss
}

public sealed class TowerSlot
{
    public int Id { get; init; }
    public float X { get; init; }
    public float Y { get; init; }
    public TowerKind Kind { get; set; } = TowerKind.None;
    public int Level { get; set; } = 0;
    public int Cooldown { get; set; } = 0;
    public float AimAngle { get; set; } = 0f;
}

public sealed class TowerEnemy
{
    public float X { get; set; }
    public float Y { get; set; }
    public int LaneIndex { get; init; }
    public int WaypointIndex { get; set; }
    public float Hp { get; set; }
    public float MaxHp { get; set; }
    public float BaseSpeed { get; set; }
    public int SlowTimer { get; set; }
    public int Bounty { get; set; }
    public int LifeCost { get; set; } = 1;
    public float Progress { get; set; }
    public TowerEnemyKind Kind { get; set; }
}

public sealed class TowerProjectile
{
    public float X1 { get; set; }
    public float Y1 { get; set; }
    public float X2 { get; set; }
    public float Y2 { get; set; }
    public TowerKind Kind { get; set; }
    public int Ttl { get; set; }
}

public sealed class TowerPopup
{
    public float X { get; set; }
    public float Y { get; set; }
    public string Text { get; set; } = "";
    public bool IsGold { get; set; }
    public int Ttl { get; set; }
}

/// <summary>
/// NeuroTower: Multi-lane Tower Defense with 5 tower types (Arcane, Cannon, Frost, Tesla, Sniper)
/// and L1-L5 upgrades against Swarm, Golem, and Boss waves.
/// </summary>
public sealed class TowerEnvironment : IGameEnvironment
{
    public string Id => "tower";
    public string DisplayName => "NeuroTower";
    public string Description => "Múltiples entradas, 5 tipos de torres y mejoras hasta nivel 5.";
    public int InputDim => 8;
    public int OutputDim => 7;
    public string[] InputLabels => new[]
    {
        "Gold", "Lives", "Wave", "Enemies",
        "Empty Slots", "Towers", "Max Threat", "Avg Level"
    };
    public string[] ActionLabels => new[] { "Arcane", "Cannon", "Frost", "Tesla", "Sniper", "Upgrade", "Ahorrar" };

    // 3 distinct enemy entry lanes converging onto the central choke & Citadel
    private readonly List<List<(float X, float Y)>> _lanes = new()
    {
        new() { (0.04f, 0.16f), (0.26f, 0.16f), (0.42f, 0.36f), (0.62f, 0.48f), (0.88f, 0.50f) },
        new() { (0.04f, 0.50f), (0.28f, 0.48f), (0.48f, 0.50f), (0.62f, 0.48f), (0.88f, 0.50f) },
        new() { (0.04f, 0.84f), (0.28f, 0.82f), (0.46f, 0.64f), (0.62f, 0.48f), (0.88f, 0.50f) }
    };

    private readonly List<TowerSlot> _slots = new();
    private readonly List<TowerEnemy> _enemies = new();
    private readonly List<TowerProjectile> _projectiles = new();
    private readonly List<TowerPopup> _popups = new();

    public IReadOnlyList<List<(float X, float Y)>> Lanes => _lanes;
    public IReadOnlyList<TowerSlot> Slots => _slots;
    public IReadOnlyList<TowerEnemy> Enemies => _enemies;
    public IReadOnlyList<TowerProjectile> Projectiles => _projectiles;
    public IReadOnlyList<TowerPopup> Popups => _popups;

    public int Gold { get; private set; }
    public int Lives { get; private set; }
    public int Wave { get; private set; }
    public int Kills { get; private set; }
    public int BestWave { get; private set; }

    private int _waveRemaining;
    private int _spawnTimer;
    private int _spawnedInWave;
    private Random _rng = new(103);

    public double CurrentScore => Wave * 100 + Kills * 10;
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    public TowerEnvironment()
    {
        Reset();
    }

    public void Reset(int? seed = null)
    {
        _rng = seed.HasValue ? new Random(seed.Value) : new Random(Environment.TickCount);

        _slots.Clear();
        (float X, float Y)[] coords =
        {
            (0.18f, 0.27f),
            (0.18f, 0.65f),
            (0.34f, 0.25f),
            (0.36f, 0.57f),
            (0.36f, 0.78f),
            (0.52f, 0.36f),
            (0.54f, 0.62f),
            (0.68f, 0.37f),
            (0.70f, 0.60f),
            (0.79f, 0.39f)
        };
        for (int i = 0; i < coords.Length; i++)
            _slots.Add(new TowerSlot { Id = i, X = coords[i].X, Y = coords[i].Y });

        _enemies.Clear();
        _projectiles.Clear();
        _popups.Clear();
        Gold = 110;
        Lives = 10;
        Wave = 1;
        Kills = 0;
        StepCount = 0;
        IsEpisodeOver = false;
        StartWave(1);
    }

    private void StartWave(int wave)
    {
        Wave = wave;
        if (Wave > BestWave) BestWave = Wave;
        _waveRemaining = 7 + wave * 3;
        _spawnedInWave = 0;
        _spawnTimer = 6;
    }

    private static float Distance(float x1, float y1, float x2, float y2)
    {
        float dx = x2 - x1;
        float dy = y2 - y1;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    public float[] GetState()
    {
        int empty = 0, built = 0, totalLvl = 0;
        foreach (var s in _slots)
        {
            if (s.Kind == TowerKind.None) empty++;
            else { built++; totalLvl += s.Level; }
        }

        float maxThreat = 0f;
        foreach (var e in _enemies)
            if (e.Progress > maxThreat) maxThreat = e.Progress;

        return new[]
        {
            Math.Clamp(Gold / 300f, 0f, 1f),
            Math.Clamp(Lives / 10f, 0f, 1f),
            Math.Clamp(Wave / 15f, 0f, 1f),
            Math.Clamp(_enemies.Count / 22f, 0f, 1f),
            empty / (float)_slots.Count,
            built / (float)_slots.Count,
            Math.Clamp(maxThreat, 0f, 1f),
            built > 0 ? Math.Clamp((float)totalLvl / (built * 5f), 0f, 1f) : 0f
        };
    }

    public float[]? GetOracleTarget()
    {
        int empty = 0, frost = 0, cannon = 0, tesla = 0, sniper = 0, built = 0;
        foreach (var s in _slots)
        {
            if (s.Kind == TowerKind.None) empty++;
            else
            {
                built++;
                if (s.Kind == TowerKind.Frost) frost++;
                else if (s.Kind == TowerKind.Cannon) cannon++;
                else if (s.Kind == TowerKind.Tesla) tesla++;
                else if (s.Kind == TowerKind.Sniper) sniper++;
            }
        }

        if (empty > 0)
        {
            if (frost == 0 && built >= 1 && Gold >= 60) return OneHot(2);
            if (cannon < 2 && built >= 1 && Gold >= 75) return OneHot(1);
            if (tesla < 2 && built >= 2 && Gold >= 85) return OneHot(3);
            if (sniper < 2 && built >= 3 && Gold >= 90) return OneHot(4);
            if (Gold >= 50) return OneHot(0);
        }
        else if (built > 0 && Gold >= 70)
        {
            return OneHot(5); // Upgrade
        }

        return OneHot(6); // Save Gold
    }

    private static float[] OneHot(int idx)
    {
        var arr = new float[7];
        arr[idx] = 1f;
        return arr;
    }

    public StepOutcome Step(int action)
    {
        StepCount++;
        float reward = 0.02f;

        reward += ExecuteBuildAction(action);

        for (int i = _projectiles.Count - 1; i >= 0; i--)
        {
            _projectiles[i].Ttl--;
            if (_projectiles[i].Ttl <= 0) _projectiles.RemoveAt(i);
        }
        for (int i = _popups.Count - 1; i >= 0; i--)
        {
            _popups[i].Ttl--;
            _popups[i].Y -= 0.003f;
            if (_popups[i].Ttl <= 0) _popups.RemoveAt(i);
        }

        // Spawn multi-lane escalating waves
        if (_waveRemaining > 0)
        {
            _spawnTimer--;
            if (_spawnTimer <= 0)
            {
                _waveRemaining--;
                _spawnedInWave++;
                _spawnTimer = Math.Max(4, 15 - Wave);

                int laneIdx = _spawnedInWave % _lanes.Count;
                var lane = _lanes[laneIdx];

                float waveScale = MathF.Pow(1.22f, Wave - 1);
                bool isBoss = (Wave % 3 == 0) && (_waveRemaining == 0);
                bool isGolem = !isBoss && (_spawnedInWave % 4 == 0);

                var kind = isBoss ? TowerEnemyKind.Boss : (isGolem ? TowerEnemyKind.Golem : TowerEnemyKind.Swarm);
                float hp = kind switch
                {
                    TowerEnemyKind.Boss => 240f * waveScale,
                    TowerEnemyKind.Golem => 82f * waveScale,
                    _ => 30f * waveScale
                };
                float spd = kind switch
                {
                    TowerEnemyKind.Boss => 0.0038f,
                    TowerEnemyKind.Golem => 0.0046f,
                    _ => 0.0080f + Math.Min(0.003f, Wave * 0.00022f)
                };

                _enemies.Add(new TowerEnemy
                {
                    X = lane[0].X,
                    Y = lane[0].Y,
                    LaneIndex = laneIdx,
                    WaypointIndex = 1,
                    Hp = hp,
                    MaxHp = hp,
                    BaseSpeed = spd,
                    Bounty = kind == TowerEnemyKind.Boss ? 45 : (kind == TowerEnemyKind.Golem ? 12 : 7),
                    LifeCost = kind == TowerEnemyKind.Boss ? 3 : 1,
                    Kind = kind
                });
            }
        }
        else if (_enemies.Count == 0)
        {
            Gold += 25 + Wave * 4;
            reward += 4.0f;
            StartWave(Wave + 1);
        }

        // Towers fire
        foreach (var t in _slots)
        {
            if (t.Kind == TowerKind.None) continue;
            if (t.Cooldown > 0) { t.Cooldown--; continue; }

            float range = t.Kind switch
            {
                TowerKind.Sniper => 0.36f + t.Level * 0.03f,
                TowerKind.Tesla => 0.20f + t.Level * 0.02f,
                TowerKind.Arcane => 0.21f + t.Level * 0.02f,
                TowerKind.Cannon => 0.19f + t.Level * 0.015f,
                _ => 0.18f + t.Level * 0.02f
            };

            TowerEnemy? target = null;
            float bestProgress = -1f;
            foreach (var e in _enemies)
            {
                if (Distance(t.X, t.Y, e.X, e.Y) <= range && e.Progress > bestProgress)
                {
                    bestProgress = e.Progress;
                    target = e;
                }
            }

            if (target != null)
            {
                t.AimAngle = MathF.Atan2(target.Y - t.Y, target.X - t.X);
                _projectiles.Add(new TowerProjectile { X1 = t.X, Y1 = t.Y, X2 = target.X, Y2 = target.Y, Kind = t.Kind, Ttl = 5 });

                if (t.Kind == TowerKind.Arcane)
                {
                    float dmg = (12f + t.Level * 7f) * (target.Kind == TowerEnemyKind.Golem ? 0.65f : 1.0f);
                    target.Hp -= dmg;
                    _popups.Add(new TowerPopup { X = target.X, Y = target.Y - 0.02f, Text = $"{dmg:F0}", IsGold = false, Ttl = 10 });
                    t.Cooldown = Math.Max(4, 11 - t.Level);
                }
                else if (t.Kind == TowerKind.Cannon)
                {
                    float dmg = 20f + t.Level * 10f;
                    foreach (var e in _enemies)
                    {
                        if (Distance(target.X, target.Y, e.X, e.Y) <= 0.095f)
                            e.Hp -= dmg;
                    }
                    _popups.Add(new TowerPopup { X = target.X, Y = target.Y - 0.02f, Text = $"{dmg:F0}!", IsGold = false, Ttl = 12 });
                    t.Cooldown = Math.Max(9, 18 - t.Level);
                }
                else if (t.Kind == TowerKind.Tesla)
                {
                    // Chain lightning across up to 3 nearby enemies
                    float dmg = 14f + t.Level * 6f;
                    int chained = 0;
                    var prev = target;
                    target.Hp -= dmg;
                    foreach (var e in _enemies)
                    {
                        if (e == target) continue;
                        if (chained < 2 && Distance(prev.X, prev.Y, e.X, e.Y) <= 0.14f)
                        {
                            e.Hp -= dmg * 0.75f;
                            _projectiles.Add(new TowerProjectile { X1 = prev.X, Y1 = prev.Y, X2 = e.X, Y2 = e.Y, Kind = TowerKind.Tesla, Ttl = 5 });
                            prev = e;
                            chained++;
                        }
                    }
                    t.Cooldown = Math.Max(7, 14 - t.Level);
                }
                else if (t.Kind == TowerKind.Sniper)
                {
                    float dmg = 42f + t.Level * 22f;
                    target.Hp -= dmg;
                    _popups.Add(new TowerPopup { X = target.X, Y = target.Y - 0.02f, Text = $"CRIT {dmg:F0}", IsGold = false, Ttl = 12 });
                    t.Cooldown = Math.Max(14, 26 - t.Level * 2);
                }
                else // Frost
                {
                    float dmg = 5f + t.Level * 3f;
                    target.Hp -= dmg;
                    target.SlowTimer = 36 + t.Level * 5;
                    t.Cooldown = 10;
                }
            }
        }

        // Move enemies along their assigned lane
        for (int i = _enemies.Count - 1; i >= 0; i--)
        {
            var e = _enemies[i];
            if (e.Hp <= 0f)
            {
                Gold += e.Bounty;
                Kills++;
                reward += 1.2f;
                _popups.Add(new TowerPopup { X = e.X, Y = e.Y - 0.02f, Text = $"+{e.Bounty}g", IsGold = true, Ttl = 14 });
                _enemies.RemoveAt(i);
                continue;
            }

            if (e.SlowTimer > 0) e.SlowTimer--;
            float spd = e.SlowTimer > 0 ? e.BaseSpeed * 0.45f : e.BaseSpeed;

            var lane = _lanes[e.LaneIndex];
            var wp = lane[e.WaypointIndex];
            float dx = wp.X - e.X;
            float dy = wp.Y - e.Y;
            float dist = MathF.Sqrt(dx * dx + dy * dy);
            if (dist <= spd)
            {
                e.X = wp.X;
                e.Y = wp.Y;
                e.WaypointIndex++;
                if (e.WaypointIndex >= lane.Count)
                {
                    Lives -= e.LifeCost;
                    reward -= 5.0f * e.LifeCost;
                    _enemies.RemoveAt(i);
                    continue;
                }
            }
            else
            {
                e.X += (dx / dist) * spd;
                e.Y += (dy / dist) * spd;
            }

            e.Progress = (float)e.WaypointIndex / lane.Count;
        }

        if (Lives <= 0)
        {
            Lives = 0;
            IsEpisodeOver = true;
            return new StepOutcome(-10f, true, Wave >= 4, CurrentScore);
        }

        return new StepOutcome(reward, false, Wave >= 4, CurrentScore);
    }

    private float ExecuteBuildAction(int action)
    {
        if (action == 6) return 0f; // Save

        if (action == 5) // Upgrade up to L5
        {
            TowerSlot? best = null;
            foreach (var s in _slots)
            {
                if (s.Kind != TowerKind.None && s.Level < 5)
                {
                    if (best == null || s.Level < best.Level) best = s;
                }
            }
            if (best == null) return -0.05f;
            int upgCost = 45 + best.Level * 25;
            if (Gold < upgCost) return -0.05f;

            Gold -= upgCost;
            best.Level++;
            _popups.Add(new TowerPopup { X = best.X, Y = best.Y - 0.03f, Text = $"LVL {best.Level}!", IsGold = true, Ttl = 14 });
            return 1.3f;
        }

        var kind = action switch
        {
            0 => TowerKind.Arcane,
            1 => TowerKind.Cannon,
            2 => TowerKind.Frost,
            3 => TowerKind.Tesla,
            _ => TowerKind.Sniper
        };
        int cost = kind switch
        {
            TowerKind.Arcane => 50,
            TowerKind.Cannon => 75,
            TowerKind.Frost => 60,
            TowerKind.Tesla => 85,
            _ => 90
        };

        if (Gold < cost) return -0.05f;

        TowerSlot? chosen = null;
        TowerEnemy? frontEnemy = null;
        float bestProg = -1f;
        foreach (var e in _enemies)
        {
            if (e.Progress > bestProg) { bestProg = e.Progress; frontEnemy = e; }
        }

        float bestDist = float.MaxValue;
        foreach (var s in _slots)
        {
            if (s.Kind != TowerKind.None) continue;
            float d = frontEnemy != null ? Distance(s.X, s.Y, frontEnemy.X, frontEnemy.Y) : s.Id;
            if (d < bestDist) { bestDist = d; chosen = s; }
        }

        if (chosen != null)
        {
            Gold -= cost;
            chosen.Kind = kind;
            chosen.Level = 1;
            return 1.5f;
        }

        return -0.05f;
    }
}
