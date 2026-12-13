using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

public sealed record ObstacleRect(float X, float Y, float W, float H);

public sealed class SecurityCamera
{
    public float X { get; init; }
    public float Y { get; init; }
    public float BaseAngle { get; init; }
    public float SweepRange { get; init; } = 0.85f;
    public float CurrentAngle { get; set; }
    public float Phase { get; set; }
    public float Range { get; init; } = 0.25f;
}

public sealed class PatrolGuard
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Angle { get; set; }
    public float TargetX { get; set; }
    public float TargetY { get; set; }
    public int WaitTicks { get; set; }
    public float Speed { get; init; } = 0.0052f;
    public float Range { get; init; } = 0.20f;
}

/// <summary>
/// NeuroInfiltrator: Stealth infiltration in a guarded base with sweeping cameras,
/// patrolling guard bots, cover pillars, and an extraction objective.
/// </summary>
public sealed class InfiltratorEnvironment : IGameEnvironment
{
    public string Id => "infiltrator";
    public string DisplayName => "NeuroInfiltrator";
    public string Description => "Stealth infiltration: avoid cameras, evade guards, and reach the target.";
    public int InputDim => 9;
    public int OutputDim => 5;
    public string[] InputLabels => new[]
    {
        "Threat N", "Threat S", "Threat W", "Threat E",
        "Path N", "Path S", "Path W", "Path E",
        "Guard Mem"
    };
    public string[] ActionLabels => new[] { "North", "South", "West", "East", "Wait" };

    public float PlayerX { get; private set; }
    public float PlayerY { get; private set; }
    public float PlayerAngle { get; private set; }
    public bool IsCrouching { get; private set; }
    public bool IsDetected { get; private set; }
    public float AlertLevel => IsDetected ? 100f : 0f;

    public float GoalX { get; private set; } = 0.88f;
    public float GoalY { get; private set; } = 0.14f;

    public int MissionsAttempted { get; private set; }
    public int MissionsCleared { get; private set; }
    public int MissionsFailed { get; private set; }
    public int TotalCompletedMissions => MissionsCleared + MissionsFailed;
    public int MissionNumber => Math.Max(1, MissionsAttempted);

    private readonly List<ObstacleRect> _pillars = new();
    private readonly List<SecurityCamera> _cameras = new();
    private readonly List<PatrolGuard> _guards = new();

    public IReadOnlyList<ObstacleRect> Pillars => _pillars;
    public IReadOnlyList<SecurityCamera> Cameras => _cameras;
    public IReadOnlyList<PatrolGuard> Guards => _guards;

    public double CurrentScore => MissionsCleared * 100 + Math.Max(0, 100 - AlertLevel);
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }
    public int? MaxSteps { get; set; } = null;

    public float GuardProximityRadius { get; } = 0.055f;

    private int _guardCount = 4;
    public int GuardCount
    {
        get => _guardCount;
        set
        {
            int clamped = Math.Clamp(value, 0, 12);
            if (_guardCount != clamped)
            {
                _guardCount = clamped;
                Reset();
            }
        }
    }

    private int _cameraCount = 3;
    public int CameraCount
    {
        get => _cameraCount;
        set
        {
            int clamped = Math.Clamp(value, 0, 10);
            if (_cameraCount != clamped)
            {
                _cameraCount = clamped;
                Reset();
            }
        }
    }

    // Temporal Working Memory (Cognitive Traces)
    private readonly float[] _memThreat = new float[4];
    private float _memGuardTrace;
    private float _prevMaxThreat;
    private float _prevMinGuardDist = 1.0f;
    private int _stealthWaitSteps;

    public float MemoryGuardTrace => _memGuardTrace;
    public float MemoryThreatFlux { get; private set; } = 0.5f;
    public float MemoryGuardDelta { get; private set; } = 0.5f;
    public float MemoryWaitRatio { get; private set; } = 0f;

    public string LastDefeatReason { get; private set; } = "Infiltration in progress";
    public bool LastMissionWasSuccess { get; private set; }
    public int DefeatBannerCountdown { get; set; }

    private int[,] _bfsDist = new int[25, 25];
    private readonly int[,] _visitCounts = new int[25, 25];
    private float _prevX, _prevY;
    private int _stuckCounter;
    private Random _rng = new(103);

    public InfiltratorEnvironment()
    {
        Reset();
    }

    public void ResetStats()
    {
        MissionsAttempted = 0;
        MissionsCleared = 0;
        MissionsFailed = 0;
    }

    public void Reset(int? seed = null)
    {
        MissionsAttempted++;
        _rng = seed.HasValue ? new Random(seed.Value) : new Random(Environment.TickCount ^ (MissionNumber * 4999));

        // Procedural cover pillars: distributed across a 3x3 sector grid for uniform facility cover
        // with randomized extraction Goal and Player spawn anywhere in the facility
        bool validLayout = false;
        for (int layoutAttempt = 0; layoutAttempt < 25 && !validLayout; layoutAttempt++)
        {
            _pillars.Clear();

            float[] colCenters = { 0.25f, 0.50f, 0.75f };
            float[] rowCenters = { 0.25f, 0.50f, 0.75f };

            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    float cx = colCenters[c] + ((float)_rng.NextDouble() - 0.5f) * 0.08f;
                    float cy = rowCenters[r] + ((float)_rng.NextDouble() - 0.5f) * 0.08f;

                    float pw = 0.065f + (float)_rng.NextDouble() * 0.035f;
                    float ph = 0.065f + (float)_rng.NextDouble() * 0.035f;
                    float px = cx - pw * 0.5f;
                    float py = cy - ph * 0.5f;

                    _pillars.Add(new ObstacleRect(px, py, pw, ph));
                }
            }

            // Additional tactical cover blocks in intermediate corridors (total ~8-11 pillars)
            int extraBlocks = 1 + _rng.Next(3);
            for (int e = 0; e < extraBlocks; e++)
            {
                for (int a = 0; a < 25; a++)
                {
                    float ex = 0.18f + (float)_rng.NextDouble() * 0.64f;
                    float ey = 0.18f + (float)_rng.NextDouble() * 0.64f;

                    bool overlaps = false;
                    foreach (var p in _pillars)
                    {
                        if (Distance(ex, ey, p.X + p.W * 0.5f, p.Y + p.H * 0.5f) < 0.13f)
                        {
                            overlaps = true;
                            break;
                        }
                    }
                    if (!overlaps)
                    {
                        float ew = 0.055f + (float)_rng.NextDouble() * 0.025f;
                        float eh = 0.055f + (float)_rng.NextDouble() * 0.025f;
                        _pillars.Add(new ObstacleRect(ex - ew * 0.5f, ey - eh * 0.5f, ew, eh));
                        break;
                    }
                }
            }

            // Pick a completely random extraction Goal anywhere across the facility
            bool foundGoal = false;
            for (int a = 0; a < 35 && !foundGoal; a++)
            {
                float gx = 0.08f + (float)_rng.NextDouble() * 0.84f;
                float gy = 0.08f + (float)_rng.NextDouble() * 0.84f;
                if (!IsBlocked(gx, gy))
                {
                    GoalX = gx;
                    GoalY = gy;
                    foundGoal = true;
                }
            }
            if (!foundGoal) continue;

            // Compute topological shortest paths to this Goal
            ComputeBfsGrid();

            // Pick a completely random Player start position across the facility with good travel distance (>= 0.42f)
            bool foundPlayer = false;
            for (int a = 0; a < 50 && !foundPlayer; a++)
            {
                float px = 0.08f + (float)_rng.NextDouble() * 0.84f;
                float py = 0.08f + (float)_rng.NextDouble() * 0.84f;
                if (!IsBlocked(px, py) && Distance(px, py, GoalX, GoalY) >= 0.42f)
                {
                    int pGridX = Math.Clamp((int)(px * 25), 0, 24);
                    int pGridY = Math.Clamp((int)(py * 25), 0, 24);
                    if (_bfsDist[pGridX, pGridY] < int.MaxValue)
                    {
                        PlayerX = px;
                        PlayerY = py;
                        foundPlayer = true;
                    }
                }
            }

            if (foundPlayer)
            {
                validLayout = true;
            }
        }

        PlayerAngle = MathF.Atan2(GoalY - PlayerY, GoalX - PlayerX);
        IsCrouching = false;
        IsDetected = false;
        StepCount = 0;
        _stuckCounter = 0;
        _prevX = PlayerX;
        _prevY = PlayerY;
        Array.Clear(_visitCounts);
        IsEpisodeOver = false;

        Array.Clear(_memThreat);
        _memGuardTrace = 0f;
        _prevMaxThreat = 0f;
        _prevMinGuardDist = 1.0f;
        _stealthWaitSteps = 0;
        MemoryThreatFlux = 0.5f;
        MemoryGuardDelta = 0.5f;
        MemoryWaitRatio = 0f;

        // Configurable sweeping security cameras distributed across distinct facility sectors
        _cameras.Clear();
        float[][] camZones = new[]
        {
            new[] { 0.18f, 0.45f, 0.18f, 0.48f }, // Upper corridor zone
            new[] { 0.45f, 0.82f, 0.45f, 0.82f }, // Lower corridor zone
            new[] { 0.35f, 0.65f, 0.35f, 0.65f }, // Central hub zone
            new[] { 0.15f, 0.85f, 0.15f, 0.85f }  // Full map fallback
        };

        for (int i = 0; i < _cameraCount; i++)
        {
            var zone = camZones[i % camZones.Length];
            for (int attempt = 0; attempt < 40; attempt++)
            {
                var z = attempt < 25 ? zone : camZones[3];
                float cx = z[0] + (float)_rng.NextDouble() * (z[1] - z[0]);
                float cy = z[2] + (float)_rng.NextDouble() * (z[3] - z[2]);
                if (IsBlocked(cx, cy) || Distance(cx, cy, PlayerX, PlayerY) < 0.22f) continue;

                _cameras.Add(new SecurityCamera
                {
                    X = cx,
                    Y = cy,
                    BaseAngle = (float)(_rng.NextDouble() * Math.PI * 2),
                    SweepRange = 0.60f + (float)_rng.NextDouble() * 0.30f,
                    Phase = (float)(_rng.NextDouble() * Math.PI * 2),
                    Range = 0.20f + (float)_rng.NextDouble() * 0.03f
                });
                break;
            }
        }

        // Configurable patrolling guard bots with randomized patrol paths
        _guards.Clear();
        float[][] guardSpawnZones = new[]
        {
            new[] { 0.15f, 0.50f, 0.15f, 0.50f }, // NW Quadrant
            new[] { 0.50f, 0.85f, 0.15f, 0.50f }, // NE Quadrant
            new[] { 0.15f, 0.50f, 0.50f, 0.85f }, // SW Quadrant
            new[] { 0.50f, 0.85f, 0.50f, 0.85f }  // SE Quadrant
        };

        for (int i = 0; i < _guardCount; i++)
        {
            var zone = guardSpawnZones[i % guardSpawnZones.Length];
            for (int attempt = 0; attempt < 45; attempt++)
            {
                float gx = attempt < 30
                    ? zone[0] + (float)_rng.NextDouble() * (zone[1] - zone[0])
                    : 0.12f + (float)_rng.NextDouble() * 0.76f;
                float gy = attempt < 30
                    ? zone[2] + (float)_rng.NextDouble() * (zone[3] - zone[2])
                    : 0.12f + (float)_rng.NextDouble() * 0.76f;
                if (IsBlocked(gx, gy) || Distance(gx, gy, PlayerX, PlayerY) < 0.24f) continue;

                var (tx, ty) = PickRandomGuardWaypoint(gx, gy);
                float ang = MathF.Atan2(ty - gy, tx - gx);

                _guards.Add(new PatrolGuard
                {
                    X = gx,
                    Y = gy,
                    Angle = ang,
                    TargetX = tx,
                    TargetY = ty,
                    WaitTicks = _rng.Next(0, 15),
                    Speed = 0.0048f + (float)_rng.NextDouble() * 0.0010f,
                    Range = 0.20f
                });
                break;
            }
        }

        ComputeBfsGrid();
    }

    private void ComputeBfsGrid()
    {
        const int N = 25;
        _bfsDist = new int[N, N];
        for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++)
                _bfsDist[x, y] = int.MaxValue;

        int gx = Math.Clamp((int)(GoalX * N), 0, N - 1);
        int gy = Math.Clamp((int)(GoalY * N), 0, N - 1);
        var pq = new PriorityQueue<(int X, int Y), int>();
        _bfsDist[gx, gy] = 0;
        pq.Enqueue((gx, gy), 0);

        int[] dx = { 0, 0, -1, 1 };
        int[] dy = { -1, 1, 0, 0 };

        while (pq.Count > 0)
        {
            var (cx, cy) = pq.Dequeue();
            int curCost = _bfsDist[cx, cy];
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + dx[d], ny = cy + dy[d];
                if (nx < 0 || nx >= N || ny < 0 || ny >= N) continue;
                float wx = (nx + 0.5f) / N, wy = (ny + 0.5f) / N;
                if (IsBlocked(wx, wy)) continue;

                int nd = curCost + 1;
                if (nd < _bfsDist[nx, ny])
                {
                    _bfsDist[nx, ny] = nd;
                    pq.Enqueue((nx, ny), nd);
                }
            }
        }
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

    private bool IsBlocked(float x, float y)
    {
        if (x < 0.04f || x > 0.96f || y < 0.04f || y > 0.96f) return true;
        foreach (var p in _pillars)
        {
            if (x >= p.X - 0.018f && x <= p.X + p.W + 0.018f &&
                y >= p.Y - 0.018f && y <= p.Y + p.H + 0.018f)
                return true;
        }
        return false;
    }

    private bool HasLineOfSight(float x1, float y1, float x2, float y2)
    {
        const int steps = 14;
        for (int i = 1; i < steps; i++)
        {
            float t = (float)i / steps;
            float px = x1 + (x2 - x1) * t;
            float py = y1 + (y2 - y1) * t;
            foreach (var p in _pillars)
            {
                if (px >= p.X && px <= p.X + p.W && py >= p.Y && py <= p.Y + p.H)
                    return false;
            }
        }
        return true;
    }

    private (float X, float Y) PickRandomGuardWaypoint(float curX, float curY)
    {
        for (int attempt = 0; attempt < 25; attempt++)
        {
            float ang = (float)(_rng.NextDouble() * Math.PI * 2);
            float dist = 0.12f + (float)_rng.NextDouble() * 0.22f;
            float tx = Math.Clamp(curX + MathF.Cos(ang) * dist, 0.08f, 0.92f);
            float ty = Math.Clamp(curY + MathF.Sin(ang) * dist, 0.08f, 0.92f);
            if (!IsBlocked(tx, ty) && HasLineOfSight(curX, curY, tx, ty))
                return (tx, ty);
        }

        for (int attempt = 0; attempt < 25; attempt++)
        {
            float tx = 0.10f + (float)_rng.NextDouble() * 0.80f;
            float ty = 0.10f + (float)_rng.NextDouble() * 0.80f;
            if (!IsBlocked(tx, ty))
                return (tx, ty);
        }

        return (curX, curY);
    }

    private bool IsPointInVisionCone(float px, float py, float angleMargin = 0f, float distMargin = 0f)
    {
        foreach (var c in _cameras)
        {
            float d = Distance(c.X, c.Y, px, py);
            if (d <= (c.Range + distMargin) && HasLineOfSight(c.X, c.Y, px, py))
            {
                float ang = MathF.Atan2(py - c.Y, px - c.X);
                if (Math.Abs(NormalizeAngle(ang - c.CurrentAngle)) <= (0.46f + angleMargin))
                    return true;
            }
        }
        foreach (var g in _guards)
        {
            float d = Distance(g.X, g.Y, px, py);
            if (d <= (g.Range + distMargin) && HasLineOfSight(g.X, g.Y, px, py))
            {
                float ang = MathF.Atan2(py - g.Y, px - g.X);
                if (Math.Abs(NormalizeAngle(ang - g.Angle)) <= (0.46f + angleMargin))
                    return true;
            }
        }
        return false;
    }

    private float RaycastWallDistance(float dx, float dy, float maxDist = 0.22f)
    {
        const int steps = 8;
        for (int i = 1; i <= steps; i++)
        {
            float d = (maxDist * i) / steps;
            float px = PlayerX + dx * d;
            float py = PlayerY + dy * d;
            if (IsBlocked(px, py))
                return (float)(i - 1) / steps; // 0 = touching wall, 1 = open path
        }
        return 1.0f;
    }

    private float ConeProximityInDir(float dx, float dy)
    {
        // 1. Enemy physical proximity repulsion: alert when stepping towards a guard (keep safe distance!)
        foreach (var g in _guards)
        {
            float targetX1 = PlayerX + dx * 0.025f;
            float targetY1 = PlayerY + dy * 0.025f;
            if (HasLineOfSight(g.X, g.Y, targetX1, targetY1))
            {
                float d1 = Distance(targetX1, targetY1, g.X, g.Y);
                if (d1 < GuardProximityRadius + 0.020f) return 1.0f;
            }

            float targetX2 = PlayerX + dx * 0.055f;
            float targetY2 = PlayerY + dy * 0.055f;
            if (HasLineOfSight(g.X, g.Y, targetX2, targetY2))
            {
                float d2 = Distance(targetX2, targetY2, g.X, g.Y);
                if (d2 < GuardProximityRadius + 0.050f) return 0.70f;
            }
        }

        // 2. Immediate danger (stepping directly into active vision cone)
        if (IsPointInVisionCone(PlayerX + dx * 0.025f, PlayerY + dy * 0.025f)) return 1.0f;
        // 3. High warning: near edge with a prudent safety margin
        if (IsPointInVisionCone(PlayerX + dx * 0.055f, PlayerY + dy * 0.055f, 0.08f, 0.025f)) return 0.70f;
        // 4. Early cautious detection: lookahead cushion so the agent prepares to wait behind cover
        if (IsPointInVisionCone(PlayerX + dx * 0.090f, PlayerY + dy * 0.090f, 0.12f, 0.040f)) return 0.35f;
        return 0.0f;
    }

    private float GetNearestGuardLos()
    {
        float minD = 2.0f;
        PatrolGuard? nearest = null;
        foreach (var g in _guards)
        {
            float d = Distance(PlayerX, PlayerY, g.X, g.Y);
            if (d < minD) { minD = d; nearest = g; }
        }
        if (nearest == null) return 0f;
        // Critical proximity danger: if any guard is within 0.10f, signal 1.0 immediately!
        if (minD <= 0.10f) return 1.0f;
        if (minD <= 0.35f && HasLineOfSight(nearest.X, nearest.Y, PlayerX, PlayerY))
            return Math.Clamp(1.0f - (minD / 0.35f) * 0.6f, 0.4f, 1.0f);
        return 0f;
    }

    private (float N, float S, float W, float E) GetPathGradient()
    {
        const int N = 25;
        int cx = Math.Clamp((int)(PlayerX * N), 0, N - 1);
        int cy = Math.Clamp((int)(PlayerY * N), 0, N - 1);

        int bestDir = -1;
        int bestDist = _bfsDist[cx, cy];

        int[] dx = { 0, 0, -1, 1 };
        int[] dy = { -1, 1, 0, 0 };

        for (int d = 0; d < 4; d++)
        {
            int nx = cx + dx[d], ny = cy + dy[d];
            if (nx < 0 || nx >= N || ny < 0 || ny >= N) continue;
            if (_bfsDist[nx, ny] < bestDist)
            {
                bestDist = _bfsDist[nx, ny];
                bestDir = d;
            }
        }

        if (bestDir == -1)
        {
            int minNeighbor = int.MaxValue;
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + dx[d], ny = cy + dy[d];
                if (nx < 0 || nx >= N || ny < 0 || ny >= N) continue;
                if (_bfsDist[nx, ny] < minNeighbor)
                {
                    minNeighbor = _bfsDist[nx, ny];
                    bestDir = d;
                }
            }
        }

        return bestDir switch
        {
            0 => (1f, 0f, 0f, 0f),
            1 => (0f, 1f, 0f, 0f),
            2 => (0f, 0f, 1f, 0f),
            3 => (0f, 0f, 0f, 1f),
            _ => (0f, 0f, 0f, 0f)
        };
    }

    public float[] GetState()
    {
        var (pn, ps, pw, pe) = GetPathGradient();

        return new[]
        {
            // Directional threat with temporal working memory (boosted when approaching, leaky decay when receding)
            _memThreat[0],
            _memThreat[1],
            _memThreat[2],
            _memThreat[3],
            // Topological BFS shortest-path gradient (sparse 1-hot, already routes around pillars/walls)
            pn, ps, pw, pe,
            // Single fused guard working-memory trace (0.0 at rest)
            _memGuardTrace
        };
    }

    public float[]? GetOracleTarget()
    {
        var (pn, ps, pw, pe) = GetPathGradient();
        int pathDir = pn > 0.5f ? 0 : (ps > 0.5f ? 1 : (pw > 0.5f ? 2 : (pe > 0.5f ? 3 : -1)));

        if (pathDir >= 0)
        {
            int[] dx = { 0, 0, -1, 1 };
            int[] dy = { -1, 1, 0, 0 };

            // Temporal Reasoning:
            // 1. If vision threat flux indicates cone is sweeping TOWARDS us, wait!
            if (MemoryThreatFlux > 0.60f && (ConeProximityInDir(dx[pathDir], dy[pathDir]) > 0.15f))
                return OneHot(4);

            // 2. If working memory retains a fresh guard trace behind the wall and guard is approaching, wait!
            if (_memGuardTrace > 0.35f && MemoryGuardDelta > 0.52f)
                return OneHot(4);

            // Multi-step lookahead with prudent safety buffer:
            // Checks immediate step and upcoming corridor trajectory
            float nx1 = PlayerX + dx[pathDir] * 0.026f;
            float ny1 = PlayerY + dy[pathDir] * 0.026f;
            float nx2 = PlayerX + dx[pathDir] * 0.054f;
            float ny2 = PlayerY + dy[pathDir] * 0.054f;
            float nx3 = PlayerX + dx[pathDir] * 0.082f;
            float ny3 = PlayerY + dy[pathDir] * 0.082f;

            // Enemy physical proximity repulsion: NEVER enter guard proximity zone!
            foreach (var g in _guards)
            {
                if (HasLineOfSight(g.X, g.Y, nx1, ny1) && Distance(nx1, ny1, g.X, g.Y) < GuardProximityRadius + 0.025f)
                    return OneHot(4);

                if (HasLineOfSight(g.X, g.Y, nx2, ny2) && Distance(nx2, ny2, g.X, g.Y) < GuardProximityRadius + 0.050f)
                    return OneHot(4);
            }

            // If advancing touches an active vision cone or encroaches on the safety cushion:
            // WAIT / CROUCH behind cover until the cone sweeps away or the guard turns!
            if (IsPointInVisionCone(nx1, ny1) ||
                IsPointInVisionCone(nx2, ny2, 0.08f, 0.020f) ||
                IsPointInVisionCone(nx3, ny3, 0.12f, 0.035f))
            {
                return OneHot(4); // Wait in safe shadow
            }

            // Path has a clear safety buffer! Advance!
            return OneHot(pathDir);
        }

        return OneHot(4);
    }

    private static float[] OneHot(int idx)
    {
        var arr = new float[5];
        arr[idx] = 1f;
        return arr;
    }

    public StepOutcome Step(int action)
    {
        StepCount++;
        IsCrouching = action == 4;

        // 1. Update Temporal Working Memory (Cognitive Traces)
        if (action == 4)
            _stealthWaitSteps++;
        else
            _stealthWaitSteps = Math.Max(0, _stealthWaitSteps - 1);
        MemoryWaitRatio = Math.Min(1.0f, _stealthWaitSteps / 18.0f);

        float curLos = GetNearestGuardLos();
        _memGuardTrace = MathF.Max(curLos, _memGuardTrace * 0.88f);
        if (_memGuardTrace < 0.05f) _memGuardTrace = 0f;

        float[] rawThreats =
        {
            ConeProximityInDir(0f, -1f),
            ConeProximityInDir(0f, 1f),
            ConeProximityInDir(-1f, 0f),
            ConeProximityInDir(1f, 0f)
        };
        float curThreat = 0f;
        for (int i = 0; i < 4; i++)
        {
            float raw = rawThreats[i];
            if (raw > curThreat) curThreat = raw;
            if (raw > _memThreat[i] + 0.01f)
                _memThreat[i] = Math.Min(1.0f, raw + 0.12f); // Approaching threat boost
            else
                _memThreat[i] = MathF.Max(raw, _memThreat[i] * 0.78f); // Leaky working memory
            if (_memThreat[i] < 0.05f) _memThreat[i] = 0f;
        }
        MemoryThreatFlux = Math.Clamp(0.5f + (curThreat - _prevMaxThreat) * 3.5f, 0f, 1f);
        _prevMaxThreat = curThreat;

        float curMinGuardDist = 2.0f;
        foreach (var g in _guards)
        {
            float d = Distance(PlayerX, PlayerY, g.X, g.Y);
            if (d < curMinGuardDist) curMinGuardDist = d;
        }
        MemoryGuardDelta = Math.Clamp(0.5f + (_prevMinGuardDist - curMinGuardDist) * 12.0f, 0f, 1f);
        _prevMinGuardDist = curMinGuardDist;

        float prevGoalDist = Distance(PlayerX, PlayerY, GoalX, GoalY);
        float speed = 0.014f;
        float nx = PlayerX, ny = PlayerY;

        switch (action)
        {
            case 0: ny -= speed; break;
            case 1: ny += speed; break;
            case 2: nx -= speed; break;
            case 3: nx += speed; break;
        }

        float reward = -0.02f;
        if (action != 4)
        {
            if (!IsBlocked(nx, ny))
            {
                PlayerAngle = MathF.Atan2(ny - PlayerY, nx - PlayerX);
                PlayerX = nx;
                PlayerY = ny;
                float newGoalDist = Distance(PlayerX, PlayerY, GoalX, GoalY);
                reward += newGoalDist < prevGoalDist ? 0.18f : -0.10f;
            }
            else
            {
                reward -= 1.2f;
            }
        }
        else
        {
            bool coneNear = ConeProximityInDir(0f, -1f) > 0 || ConeProximityInDir(0f, 1f) > 0 ||
                           ConeProximityInDir(-1f, 0f) > 0 || ConeProximityInDir(1f, 0f) > 0;
            reward += coneNear ? 0.16f : 0.02f;
        }

        // Penalize getting stuck or oscillating in the same cell
        int vx = Math.Clamp((int)(PlayerX * 25), 0, 24);
        int vy = Math.Clamp((int)(PlayerY * 25), 0, 24);
        _visitCounts[vx, vy]++;
        if (_visitCounts[vx, vy] > 6)
            reward -= 0.35f;

        if (action != 4 && Distance(PlayerX, PlayerY, _prevX, _prevY) < 0.004f)
        {
            _stuckCounter++;
            if (_stuckCounter >= 3) reward -= 0.35f;
        }
        else
        {
            _stuckCounter = 0;
        }
        _prevX = PlayerX;
        _prevY = PlayerY;

        // Update cameras & guards
        bool spotted = false;
        string defeatReason = "";
        int camIndex = 0;
        foreach (var c in _cameras)
        {
            camIndex++;
            c.Phase += 0.038f;
            c.CurrentAngle = c.BaseAngle + MathF.Sin(c.Phase) * c.SweepRange;

            float d = Distance(c.X, c.Y, PlayerX, PlayerY);
            if (d <= c.Range && HasLineOfSight(c.X, c.Y, PlayerX, PlayerY))
            {
                float ang = MathF.Atan2(PlayerY - c.Y, PlayerX - c.X);
                if (Math.Abs(NormalizeAngle(ang - c.CurrentAngle)) <= 0.46f)
                {
                    spotted = true;
                    defeatReason = $"DETECTED: Camera #{camIndex} intercepted the agent";
                    break;
                }
            }
        }

        if (!spotted)
        {
            int guardIndex = 0;
            foreach (var g in _guards)
            {
                guardIndex++;
                if (g.WaitTicks > 0)
                {
                    g.WaitTicks--;
                }
                else
                {
                    float dx = g.TargetX - g.X;
                    float dy = g.TargetY - g.Y;
                    float d = MathF.Sqrt(dx * dx + dy * dy);

                    if (d <= g.Speed * 1.5f)
                    {
                        g.X = g.TargetX;
                        g.Y = g.TargetY;
                        g.WaitTicks = _rng.Next(8, 22);
                        var (nextTx, nextTy) = PickRandomGuardWaypoint(g.X, g.Y);
                        g.TargetX = nextTx;
                        g.TargetY = nextTy;
                        g.Angle = MathF.Atan2(g.TargetY - g.Y, g.TargetX - g.X);
                    }
                    else
                    {
                        g.Angle = MathF.Atan2(dy, dx);
                        float ngx = g.X + (dx / d) * g.Speed;
                        float ngy = g.Y + (dy / d) * g.Speed;

                        if (!IsBlocked(ngx, ngy))
                        {
                            g.X = ngx;
                            g.Y = ngy;
                        }
                        else
                        {
                            // Blocked by obstacle or wall: pause and redirect
                            g.WaitTicks = _rng.Next(6, 16);
                            var (nextTx, nextTy) = PickRandomGuardWaypoint(g.X, g.Y);
                            g.TargetX = nextTx;
                            g.TargetY = nextTy;
                            g.Angle = MathF.Atan2(g.TargetY - g.Y, g.TargetX - g.X);
                        }
                    }
                }

                float pDist = Distance(g.X, g.Y, PlayerX, PlayerY);
                if (pDist < GuardProximityRadius && HasLineOfSight(g.X, g.Y, PlayerX, PlayerY))
                {
                    spotted = true;
                    defeatReason = $"DETECTED: Guard #{guardIndex} proximity ring ({pDist:F3} < {GuardProximityRadius:F3})";
                    break;
                }
                else if (pDist <= g.Range && HasLineOfSight(g.X, g.Y, PlayerX, PlayerY))
                {
                    float ang = MathF.Atan2(PlayerY - g.Y, PlayerX - g.X);
                    if (Math.Abs(NormalizeAngle(ang - g.Angle)) <= 0.46f)
                    {
                        spotted = true;
                        defeatReason = $"DETECTED: Guard #{guardIndex} vision cone";
                        break;
                    }
                }
            }
        }

        // INSTANT DEFEAT: As soon as player enters the vision cone of camera or guard, lose immediately!
        if (spotted)
        {
            IsDetected = true;
            MissionsFailed++;
            IsEpisodeOver = true;
            LastDefeatReason = defeatReason;
            LastMissionWasSuccess = false;
            DefeatBannerCountdown = 30;
            return new StepOutcome(-12f, true, false, CurrentScore);
        }

        // Objective Reached!
        if (Distance(PlayerX, PlayerY, GoalX, GoalY) <= 0.045f)
        {
            MissionsCleared++;
            IsEpisodeOver = true;
            LastDefeatReason = "SUCCESS! Extraction Terminal Reached";
            LastMissionWasSuccess = true;
            DefeatBannerCountdown = 30;
            return new StepOutcome(15f, true, true, CurrentScore);
        }

        // Mission Timeout (configurable; null = unlimited)
        if (MaxSteps.HasValue && StepCount >= MaxSteps.Value)
        {
            MissionsFailed++;
            IsEpisodeOver = true;
            LastDefeatReason = $"TIMEOUT: {MaxSteps.Value} steps exhausted (Target not reached)";
            LastMissionWasSuccess = false;
            DefeatBannerCountdown = 30;
            return new StepOutcome(-5f, true, false, CurrentScore);
        }

        return new StepOutcome(reward, false, false, CurrentScore);
    }
}
