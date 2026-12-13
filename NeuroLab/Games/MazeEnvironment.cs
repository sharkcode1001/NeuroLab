using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

public enum MazeSplit
{
    Training,
    Validation,
    Unseen
}

/// <summary>
/// NeuroMaze: Procedural cyber-labyrinth navigation with braided loops, collectible data gems,
/// breadcrumb trail, and Training/Validation/Unseen generalization splits.
/// </summary>
public sealed class MazeEnvironment : IGameEnvironment
{
    public string Id => "maze";
    public string DisplayName => "NeuroMaze";
    public string Description => "Procedural cyber-labyrinth to measure real-world generalization.";
    public int InputDim => 6;
    public int OutputDim => 3;
    public string[] InputLabels => new[] { "Wall Front", "Wall Left", "Wall Right", "Exit Ahead", "Exit Side", "Front Visited" };
    public string[] ActionLabels => new[] { "Forward", "Turn Left", "Turn Right" };

    public int Width { get; } = 15;
    public int Height { get; } = 15;
    public const int MaxSteps = 220;

    public bool[,] Walls { get; private set; } = new bool[15, 15];
    public int[,] VisitCounts { get; private set; } = new int[15, 15];
    public List<(int X, int Y)> Gems { get; } = new();
    public List<(int X, int Y)> Trail { get; } = new();

    public int AgentX { get; private set; }
    public int AgentY { get; private set; }
    public int AgentDir { get; private set; } // 0=Up, 1=Right, 2=Down, 3=Left
    public int ExitX { get; private set; }
    public int ExitY { get; private set; }

    public int GemsCollected { get; private set; }
    public int TotalGems { get; private set; }

    public MazeSplit CurrentSplit { get; set; } = MazeSplit.Training;
    public int CurrentMazeSeed { get; private set; }
    public double CurrentScore { get; private set; }
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    private static readonly int[] Dx = { 0, 1, 0, -1 };
    private static readonly int[] Dy = { -1, 0, 1, 0 };
    private int _mazeCounter;
    private int[,] _distToExit = new int[15, 15];

    private int _consecutiveTurns;

    public void Reset(int? seed = null)
    {
        _mazeCounter++;
        CurrentMazeSeed = seed ?? CurrentSplit switch
        {
            MazeSplit.Training => 1000 + (_mazeCounter % 12),
            MazeSplit.Validation => 2000 + (_mazeCounter % 6),
            _ => Environment.TickCount ^ (_mazeCounter * 7919)
        };

        GenerateMaze(CurrentMazeSeed);
        AgentX = 1;
        AgentY = 1;
        AgentDir = 1; // Right
        ExitX = Width - 2;
        ExitY = Height - 2;

        StepCount = 0;
        GemsCollected = 0;
        CurrentScore = 0;
        _consecutiveTurns = 0;
        IsEpisodeOver = false;

        VisitCounts = new int[Width, Height];
        VisitCounts[AgentX, AgentY] = 1;
        Trail.Clear();
        Trail.Add((AgentX, AgentY));

        PopulateGems(CurrentMazeSeed);
        ComputeShortestPaths();
    }

    private void GenerateMaze(int seed)
    {
        var rng = new Random(seed);
        Walls = new bool[Width, Height];
        for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
                Walls[x, y] = true;

        var stack = new Stack<(int X, int Y)>();
        Walls[1, 1] = false;
        stack.Push((1, 1));

        while (stack.Count > 0)
        {
            var (cx, cy) = stack.Peek();
            var neighbors = new List<(int Nx, int Ny, int Wx, int Wy)>();

            for (int d = 0; d < 4; d++)
            {
                int nx = cx + Dx[d] * 2;
                int ny = cy + Dy[d] * 2;
                if (nx > 0 && nx < Width - 1 && ny > 0 && ny < Height - 1 && Walls[nx, ny])
                {
                    neighbors.Add((nx, ny, cx + Dx[d], cy + Dy[d]));
                }
            }

            if (neighbors.Count > 0)
            {
                var chosen = neighbors[rng.Next(neighbors.Count)];
                Walls[chosen.Wx, chosen.Wy] = false;
                Walls[chosen.Nx, chosen.Ny] = false;
                stack.Push((chosen.Nx, chosen.Ny));
            }
            else
            {
                stack.Pop();
            }
        }

        // Braid ~12% of internal walls to create alternate routes
        for (int x = 2; x < Width - 2; x++)
        {
            for (int y = 2; y < Height - 2; y++)
            {
                if (!Walls[x, y]) continue;
                bool horizCorridor = !Walls[x - 1, y] && !Walls[x + 1, y] && Walls[x, y - 1] && Walls[x, y + 1];
                bool vertCorridor = Walls[x - 1, y] && Walls[x + 1, y] && !Walls[x, y - 1] && !Walls[x, y + 1];
                if ((horizCorridor || vertCorridor) && rng.NextDouble() < 0.12)
                {
                    Walls[x, y] = false;
                }
            }
        }

        Walls[Width - 2, Height - 2] = false;
    }

    private void PopulateGems(int seed)
    {
        var rng = new Random(seed ^ 0x5A17);
        Gems.Clear();

        var openCells = new List<(int X, int Y)>();
        for (int x = 1; x < Width - 1; x++)
        {
            for (int y = 1; y < Height - 1; y++)
            {
                if (Walls[x, y]) continue;
                if ((x <= 2 && y <= 2) || (x >= Width - 3 && y >= Height - 3)) continue;
                openCells.Add((x, y));
            }
        }

        for (int i = openCells.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (openCells[i], openCells[j]) = (openCells[j], openCells[i]);
        }

        int gemTarget = Math.Min(3, openCells.Count);
        for (int i = 0; i < gemTarget; i++)
        {
            Gems.Add(openCells[i]);
        }
        TotalGems = Gems.Count;
    }

    private void ComputeShortestPaths()
    {
        _distToExit = new int[Width, Height];
        for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
                _distToExit[x, y] = int.MaxValue;

        var q = new Queue<(int X, int Y)>();
        _distToExit[ExitX, ExitY] = 0;
        q.Enqueue((ExitX, ExitY));

        while (q.Count > 0)
        {
            var (x, y) = q.Dequeue();
            int nextDist = _distToExit[x, y] + 1;
            for (int d = 0; d < 4; d++)
            {
                int nx = x + Dx[d];
                int ny = y + Dy[d];
                if (nx >= 0 && nx < Width && ny >= 0 && ny < Height && !Walls[nx, ny] && _distToExit[nx, ny] > nextDist)
                {
                    _distToExit[nx, ny] = nextDist;
                    q.Enqueue((nx, ny));
                }
            }
        }
    }

    private bool IsWallInDir(int dir)
    {
        int nx = AgentX + Dx[dir];
        int ny = AgentY + Dy[dir];
        if (nx < 0 || nx >= Width || ny < 0 || ny >= Height) return true;
        return Walls[nx, ny];
    }

    public float[] GetState()
    {
        int leftDir = (AgentDir + 3) % 4;
        int rightDir = (AgentDir + 1) % 4;

        int dex = ExitX - AgentX;
        int dey = ExitY - AgentY;
        int fwdDot = dex * Dx[AgentDir] + dey * Dy[AgentDir];
        int rightDot = dex * Dx[rightDir] + dey * Dy[rightDir];

        float exitAhead = Math.Clamp(0.5f + (float)fwdDot / (Width * 1.1f), 0f, 1f);
        float exitSide = Math.Clamp(0.5f + (float)rightDot / (Width * 1.1f), 0f, 1f);

        float frontVisited = 1f;
        if (!IsWallInDir(AgentDir))
        {
            int fx = AgentX + Dx[AgentDir];
            int fy = AgentY + Dy[AgentDir];
            frontVisited = Math.Clamp(VisitCounts[fx, fy] / 3.0f, 0f, 1f);
        }

        return new[]
        {
            IsWallInDir(AgentDir) ? 1f : 0f,
            IsWallInDir(leftDir) ? 1f : 0f,
            IsWallInDir(rightDir) ? 1f : 0f,
            exitAhead,
            exitSide,
            frontVisited
        };
    }

    public float[]? GetOracleTarget()
    {
        int bestDir = AgentDir;
        int bestDist = int.MaxValue;

        for (int d = 0; d < 4; d++)
        {
            int nx = AgentX + Dx[d];
            int ny = AgentY + Dy[d];
            if (nx >= 0 && nx < Width && ny >= 0 && ny < Height && !Walls[nx, ny])
            {
                if (_distToExit[nx, ny] < bestDist)
                {
                    bestDist = _distToExit[nx, ny];
                    bestDir = d;
                }
            }
        }

        if (bestDir == AgentDir) return new[] { 1f, 0f, 0f };             // Forward
        if (bestDir == (AgentDir + 3) % 4) return new[] { 0f, 1f, 0f };  // Turn Left
        return new[] { 0f, 0f, 1f };                                      // Turn Right
    }

    public StepOutcome Step(int action)
    {
        StepCount++;
        int prevDist = _distToExit[AgentX, AgentY];
        float reward = -0.02f;

        if (action == 0) // Forward
        {
            _consecutiveTurns = 0;
            if (!IsWallInDir(AgentDir))
            {
                AgentX += Dx[AgentDir];
                AgentY += Dy[AgentDir];
                VisitCounts[AgentX, AgentY]++;
                if (Trail.Count > 120) Trail.RemoveAt(0);
                Trail.Add((AgentX, AgentY));

                int newDist = _distToExit[AgentX, AgentY];
                reward += newDist < prevDist ? 0.40f : -0.15f;
                if (VisitCounts[AgentX, AgentY] == 1)
                    reward += 0.25f; // Encourage exploring new corridors
                else
                    reward -= Math.Min(0.24f, (VisitCounts[AgentX, AgentY] - 1) * 0.08f);

                for (int i = Gems.Count - 1; i >= 0; i--)
                {
                    if (Gems[i].X == AgentX && Gems[i].Y == AgentY)
                    {
                        Gems.RemoveAt(i);
                        GemsCollected++;
                        reward += 2.5f;
                        break;
                    }
                }
            }
            else
            {
                reward -= 2.5f;
            }
        }
        else if (action == 1) // Turn Left
        {
            _consecutiveTurns++;
            AgentDir = (AgentDir + 3) % 4;
            if (_consecutiveTurns >= 3) reward -= 0.15f;
        }
        else // Turn Right
        {
            _consecutiveTurns++;
            AgentDir = (AgentDir + 1) % 4;
            if (_consecutiveTurns >= 3) reward -= 0.15f;
        }

        if (AgentX == ExitX && AgentY == ExitY)
        {
            IsEpisodeOver = true;
            CurrentScore = Math.Max(10.0, 100.0 - StepCount * 0.4 + GemsCollected * 10.0);
            return new StepOutcome(25f + GemsCollected * 2f, true, true, CurrentScore);
        }

        if (StepCount >= MaxSteps)
        {
            IsEpisodeOver = true;
            CurrentScore = GemsCollected * 10.0;
            return new StepOutcome(-10.0f, true, false, CurrentScore);
        }

        return new StepOutcome(reward, false, false, CurrentScore);
    }
}
