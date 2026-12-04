using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

public readonly record struct GridPoint(int X, int Y);

/// <summary>
/// NeuroSnake: Grid-based snake controlled by 103KNN with obstacle rays and food relative coordinates.
/// Evaluates reward-driven decision making and generalization across random food placements.
/// </summary>
public sealed class SnakeEnvironment : IGameEnvironment
{
    public string Id => "snake";
    public string DisplayName => "NeuroSnake";
    public string Description => "La serpiente que aprende a buscar comida y evitar colisiones.";
    public int InputDim => 6;
    public int OutputDim => 3;
    public string[] InputLabels => new[] { "Front Dist", "Left Dist", "Right Dist", "Food Rel X", "Food Rel Y", "Direction" };
    public string[] ActionLabels => new[] { "Recto", "Izquierda", "Derecha" };

    public int GridWidth { get; } = 18;
    public int GridHeight { get; } = 18;

    private readonly List<GridPoint> _body = new();
    public IReadOnlyList<GridPoint> Body => _body;
    public GridPoint Food { get; private set; }
    public int Direction { get; private set; } // 0=Up, 1=Right, 2=Down, 3=Left
    public int FoodEaten { get; private set; }
    public int HighScore { get; private set; }

    public double CurrentScore => FoodEaten;
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    private int _stepsSinceFood;
    private Random _rng = new(103);

    private static readonly int[] Dx = { 0, 1, 0, -1 };
    private static readonly int[] Dy = { -1, 0, 1, 0 };

    public void Reset(int? seed = null)
    {
        if (seed.HasValue) _rng = new Random(seed.Value);
        _body.Clear();
        int cx = GridWidth / 2;
        int cy = GridHeight / 2;
        _body.Add(new GridPoint(cx, cy));
        _body.Add(new GridPoint(cx, cy + 1));
        _body.Add(new GridPoint(cx, cy + 2));

        Direction = 0; // Up
        FoodEaten = 0;
        StepCount = 0;
        _stepsSinceFood = 0;
        IsEpisodeOver = false;
        SpawnFood();
    }

    private void SpawnFood()
    {
        for (int attempt = 0; attempt < 200; attempt++)
        {
            int x = _rng.Next(GridWidth);
            int y = _rng.Next(GridHeight);
            var candidate = new GridPoint(x, y);
            if (!IsOnBody(candidate, ignoreTail: false))
            {
                Food = candidate;
                return;
            }
        }
        Food = new GridPoint(0, 0);
    }

    private bool IsOnBody(GridPoint p, bool ignoreTail)
    {
        int limit = ignoreTail ? _body.Count - 1 : _body.Count;
        for (int i = 0; i < limit; i++)
        {
            if (_body[i] == p) return true;
        }
        return false;
    }

    private bool IsCollision(GridPoint p)
    {
        if (p.X < 0 || p.X >= GridWidth || p.Y < 0 || p.Y >= GridHeight) return true;
        return IsOnBody(p, ignoreTail: true);
    }

    private float RayDistance(int dir)
    {
        int x = _body[0].X;
        int y = _body[0].Y;
        int dist = 0;
        while (true)
        {
            x += Dx[dir];
            y += Dy[dir];
            dist++;
            if (x < 0 || x >= GridWidth || y < 0 || y >= GridHeight || IsOnBody(new GridPoint(x, y), ignoreTail: false))
                break;
        }
        return Math.Clamp((float)dist / GridWidth, 0f, 1f);
    }

    public float[] GetState()
    {
        var head = _body[0];
        int leftDir = (Direction + 3) % 4;
        int rightDir = (Direction + 1) % 4;

        float frontDist = RayDistance(Direction);
        float leftDist = RayDistance(leftDir);
        float rightDist = RayDistance(rightDir);

        float relX = (float)(Food.X - head.X) / GridWidth;
        float relY = (float)(Food.Y - head.Y) / GridHeight;

        return new[]
        {
            frontDist,
            leftDist,
            rightDist,
            Math.Clamp(relX * 0.5f + 0.5f, 0f, 1f),
            Math.Clamp(relY * 0.5f + 0.5f, 0f, 1f),
            Direction / 3.0f
        };
    }

    public float[]? GetOracleTarget()
    {
        var head = _body[0];
        int[] candidateDirs = { Direction, (Direction + 3) % 4, (Direction + 1) % 4 };
        int bestAction = 0;
        double bestScore = double.NegativeInfinity;

        for (int a = 0; a < 3; a++)
        {
            int d = candidateDirs[a];
            var next = new GridPoint(head.X + Dx[d], head.Y + Dy[d]);
            if (IsCollision(next)) continue;

            int manhattan = Math.Abs(next.X - Food.X) + Math.Abs(next.Y - Food.Y);
            // Prefer safe moves that get closer to food and have open space
            double score = -manhattan + RayDistance(d) * 2.0;
            if (score > bestScore)
            {
                bestScore = score;
                bestAction = a;
            }
        }

        var target = new float[3];
        target[bestAction] = 1.0f;
        return target;
    }

    public StepOutcome Step(int action)
    {
        StepCount++;
        _stepsSinceFood++;

        // 0 = Straight, 1 = Turn Left, 2 = Turn Right
        if (action == 1) Direction = (Direction + 3) % 4;
        else if (action == 2) Direction = (Direction + 1) % 4;

        var head = _body[0];
        int prevDist = Math.Abs(head.X - Food.X) + Math.Abs(head.Y - Food.Y);
        var next = new GridPoint(head.X + Dx[Direction], head.Y + Dy[Direction]);

        if (IsCollision(next))
        {
            IsEpisodeOver = true;
            return new StepOutcome(-10f, true, FoodEaten > 0, CurrentScore);
        }

        _body.Insert(0, next);
        float reward = -0.01f;

        if (next == Food)
        {
            FoodEaten++;
            if (FoodEaten > HighScore) HighScore = FoodEaten;
            _stepsSinceFood = 0;
            reward += 10f;
            SpawnFood();
        }
        else
        {
            _body.RemoveAt(_body.Count - 1);
            int newDist = Math.Abs(next.X - Food.X) + Math.Abs(next.Y - Food.Y);
            reward += newDist < prevDist ? 0.1f : -0.1f;
        }

        return new StepOutcome(reward, false, FoodEaten > 0, CurrentScore);
    }
}
