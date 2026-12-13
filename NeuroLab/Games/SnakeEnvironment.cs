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
    public string Description => "Egocentric cyber-snake: sense obstacles and relative food direction to forage without colliding.";
    public NeuromorphicPackageKind PackageKind => NeuromorphicPackageKind.Tasks;
    public int InputDim => 6;
    public int OutputDim => 3;
    public string[] InputLabels => new[] { "Front Danger", "Left Danger", "Right Danger", "Food Ahead", "Food Side", "Open Front" };
    public string[] ActionLabels => new[] { "Straight", "Left", "Right" };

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

    private int RaySteps(int dir)
    {
        int x = _body[0].X;
        int y = _body[0].Y;
        int dist = 0;
        while (true)
        {
            x += Dx[dir];
            y += Dy[dir];
            if (x < 0 || x >= GridWidth || y < 0 || y >= GridHeight || IsOnBody(new GridPoint(x, y), ignoreTail: true))
                break;
            dist++;
        }
        return dist;
    }

    private float RayDistance(int dir)
        => Math.Clamp((RaySteps(dir) + 1f) / GridWidth, 0f, 1f);

    public float[] GetState()
    {
        if (_body.Count == 0) Reset();
        var head = _body[0];
        int leftDir = (Direction + 3) % 4;
        int rightDir = (Direction + 1) % 4;

        int fSteps = RaySteps(Direction);
        int lSteps = RaySteps(leftDir);
        int rSteps = RaySteps(rightDir);

        // Inverse-distance danger signals: 1.0 when obstacle is immediately adjacent, ~0 when far
        float frontDanger = 1f / (fSteps + 1f);
        float leftDanger = 1f / (lSteps + 1f);
        float rightDanger = 1f / (rSteps + 1f);

        // Egocentric food projection onto snake's forward & right axes
        int dfx = Food.X - head.X;
        int dfy = Food.Y - head.Y;
        int fwdDot = dfx * Dx[Direction] + dfy * Dy[Direction];
        int rightDot = dfx * Dx[rightDir] + dfy * Dy[rightDir];

        float foodAhead = Math.Clamp(0.5f + (float)fwdDot / (GridWidth * 1.2f), 0f, 1f);
        float foodSide = Math.Clamp(0.5f + (float)rightDot / (GridWidth * 1.2f), 0f, 1f);
        float openFront = Math.Clamp((float)fSteps / GridWidth, 0f, 1f);

        return new[]
        {
            frontDanger,
            leftDanger,
            rightDanger,
            foodAhead,
            foodSide,
            openFront
        };
    }

    private int CountReachableCells(GridPoint start)
    {
        var visited = new bool[GridWidth, GridHeight];
        var queue = new Queue<GridPoint>(64);
        visited[start.X, start.Y] = true;
        queue.Enqueue(start);
        int count = 0;

        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            count++;
            for (int d = 0; d < 4; d++)
            {
                int nx = cur.X + Dx[d];
                int ny = cur.Y + Dy[d];
                if (nx < 0 || nx >= GridWidth || ny < 0 || ny >= GridHeight) continue;
                if (visited[nx, ny]) continue;
                if (IsOnBody(new GridPoint(nx, ny), ignoreTail: true)) continue;
                visited[nx, ny] = true;
                queue.Enqueue(new GridPoint(nx, ny));
            }
        }
        return count;
    }

    public float[]? GetOracleTarget()
    {
        if (_body.Count == 0) Reset();
        var head = _body[0];
        int[] candidateDirs = { Direction, (Direction + 3) % 4, (Direction + 1) % 4 };
        int bestAction = 0;
        double bestScore = double.NegativeInfinity;

        for (int a = 0; a < 3; a++)
        {
            int d = candidateDirs[a];
            var next = new GridPoint(head.X + Dx[d], head.Y + Dy[d]);
            if (IsCollision(next)) continue;

            int reachable = CountReachableCells(next);
            int manhattan = Math.Abs(next.X - Food.X) + Math.Abs(next.Y - Food.Y);
            // Strongly avoid dead-end pockets smaller than snake body, then minimize distance to food
            double pocketPenalty = reachable < _body.Count + 4 ? -100.0 + reachable : 0.0;
            double score = pocketPenalty - manhattan + RayDistance(d) * 1.5;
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
        if (_body.Count == 0) Reset();
        if (IsEpisodeOver)
            return new StepOutcome(0f, true, FoodEaten >= 3, CurrentScore);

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
            return new StepOutcome(-12f, true, FoodEaten >= 3, CurrentScore);
        }

        _body.Insert(0, next);
        float reward = -0.02f;

        if (next == Food)
        {
            FoodEaten++;
            if (FoodEaten > HighScore) HighScore = FoodEaten;
            _stepsSinceFood = 0;
            reward += 15f;
            SpawnFood();
        }
        else
        {
            _body.RemoveAt(_body.Count - 1);
            int newDist = Math.Abs(next.X - Food.X) + Math.Abs(next.Y - Food.Y);
            reward += newDist < prevDist ? 0.25f : -0.25f;
        }

        if (_stepsSinceFood >= GridWidth * GridHeight)
        {
            IsEpisodeOver = true;
            return new StepOutcome(-6f, true, FoodEaten >= 3, CurrentScore);
        }

        return new StepOutcome(reward, false, FoodEaten >= 3, CurrentScore);
    }
}
