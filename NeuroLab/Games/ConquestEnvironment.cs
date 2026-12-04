using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

public enum HexTerrain
{
    Water,
    Sand,
    Grass,
    Mountain
}

public enum FactionOwner
{
    Neutral,
    Blue,
    Red
}

public enum HexBuilding
{
    None,
    Capital,
    Mine,
    Fortress
}

public sealed class HexTile
{
    public int Col { get; init; }
    public int Row { get; init; }
    public HexTerrain Terrain { get; set; }
    public FactionOwner Owner { get; set; } = FactionOwner.Neutral;
    public HexBuilding Building { get; set; } = HexBuilding.None;
    public int Defense { get; set; } = 1;
}

/// <summary>
/// NeuroConquest: Two factions (Blue 103KNN vs Red Rival) compete for territory on a hexagonal board.
/// Evaluates expansion, resource management, fortification, and multi-agent strategy.
/// </summary>
public sealed class ConquestEnvironment : IGameEnvironment
{
    public string Id => "conquest";
    public string DisplayName => "NeuroConquest";
    public string Description => "Dos facciones compiten por territorios en un tablero hexagonal.";
    public int InputDim => 8;
    public int OutputDim => 4;
    public string[] InputLabels => new[]
    {
        "Blue %", "Red %", "Gold", "Income",
        "Neut Adj", "Enemy Adj", "Weak Enemy", "Frontier Def"
    };
    public string[] ActionLabels => new[] { "Expandir", "Atacar", "Mina", "Fortificar" };

    public int Cols { get; } = 11;
    public int Rows { get; } = 9;
    public HexTile[,] Grid { get; private set; } = new HexTile[11, 9];

    public int BlueGold { get; private set; }
    public int RedGold { get; private set; }
    public int BlueIncome { get; private set; }
    public int RedIncome { get; private set; }
    public int BlueTiles { get; private set; }
    public int RedTiles { get; private set; }
    public int ClaimableTiles { get; private set; }
    public int BlueWins { get; private set; }

    public double CurrentScore => ClaimableTiles > 0 ? (double)BlueTiles / ClaimableTiles * 100.0 : 0.0;
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    private Random _rng = new(103);

    public ConquestEnvironment()
    {
        Reset();
    }

    public void Reset(int? seed = null)
    {
        _rng = seed.HasValue ? new Random(seed.Value) : new Random(Environment.TickCount);
        Grid = new HexTile[Cols, Rows];
        ClaimableTiles = 0;

        for (int c = 0; c < Cols; c++)
        {
            for (int r = 0; r < Rows; r++)
            {
                double roll = _rng.NextDouble();
                var terrain = roll switch
                {
                    < 0.14 => HexTerrain.Water,
                    < 0.42 => HexTerrain.Sand,
                    < 0.80 => HexTerrain.Grass,
                    _ => HexTerrain.Mountain
                };
                Grid[c, r] = new HexTile
                {
                    Col = c,
                    Row = r,
                    Terrain = terrain,
                    Defense = terrain == HexTerrain.Mountain ? 2 : 1
                };
            }
        }

        // Guarantee starting capitals on opposite sides
        SetupCapital(1, Rows - 2, FactionOwner.Blue);
        SetupCapital(Cols - 2, 1, FactionOwner.Red);

        for (int c = 0; c < Cols; c++)
            for (int r = 0; r < Rows; r++)
                if (Grid[c, r].Terrain != HexTerrain.Water)
                    ClaimableTiles++;

        BlueGold = 45;
        RedGold = 45;
        StepCount = 0;
        IsEpisodeOver = false;
        RecalculateStats();
    }

    private void SetupCapital(int c, int r, FactionOwner owner)
    {
        var cap = Grid[c, r];
        cap.Terrain = HexTerrain.Grass;
        cap.Owner = owner;
        cap.Building = HexBuilding.Capital;
        cap.Defense = 4;

        foreach (var n in GetNeighbors(c, r))
        {
            if (n.Terrain == HexTerrain.Water) n.Terrain = HexTerrain.Sand;
            n.Owner = owner;
            n.Defense = 2;
        }
    }

    public IEnumerable<HexTile> GetNeighbors(int c, int r)
    {
        // Odd-q vertical hex layout
        int[][] dirs = (c % 2 == 0)
            ? new[] { new[] { 0, -1 }, new[] { 1, -1 }, new[] { 1, 0 }, new[] { 0, 1 }, new[] { -1, 0 }, new[] { -1, -1 } }
            : new[] { new[] { 0, -1 }, new[] { 1, 0 }, new[] { 1, 1 }, new[] { 0, 1 }, new[] { -1, 1 }, new[] { -1, 0 } };

        foreach (var d in dirs)
        {
            int nc = c + d[0];
            int nr = r + d[1];
            if (nc >= 0 && nc < Cols && nr >= 0 && nr < Rows)
                yield return Grid[nc, nr];
        }
    }

    private void RecalculateStats()
    {
        BlueTiles = 0;
        RedTiles = 0;
        BlueIncome = 0;
        RedIncome = 0;

        for (int c = 0; c < Cols; c++)
        {
            for (int r = 0; r < Rows; r++)
            {
                var t = Grid[c, r];
                int yield = t.Terrain switch
                {
                    HexTerrain.Grass => 2,
                    HexTerrain.Mountain => 3,
                    HexTerrain.Sand => 1,
                    _ => 0
                };
                if (t.Building == HexBuilding.Mine) yield += 4;
                else if (t.Building == HexBuilding.Capital) yield += 4;

                if (t.Owner == FactionOwner.Blue) { BlueTiles++; BlueIncome += yield; }
                else if (t.Owner == FactionOwner.Red) { RedTiles++; RedIncome += yield; }
            }
        }
    }

    private (List<HexTile> NeutralAdj, List<HexTile> EnemyAdj, List<HexTile> OwnedFrontier) GetFrontier(FactionOwner faction)
    {
        var neutralSet = new HashSet<HexTile>();
        var enemySet = new HashSet<HexTile>();
        var frontierSet = new HashSet<HexTile>();
        var other = faction == FactionOwner.Blue ? FactionOwner.Red : FactionOwner.Blue;

        for (int c = 0; c < Cols; c++)
        {
            for (int r = 0; r < Rows; r++)
            {
                var t = Grid[c, r];
                if (t.Owner != faction) continue;

                foreach (var n in GetNeighbors(c, r))
                {
                    if (n.Terrain == HexTerrain.Water) continue;
                    if (n.Owner == FactionOwner.Neutral) { neutralSet.Add(n); frontierSet.Add(t); }
                    else if (n.Owner == other) { enemySet.Add(n); frontierSet.Add(t); }
                }
            }
        }

        return (new List<HexTile>(neutralSet), new List<HexTile>(enemySet), new List<HexTile>(frontierSet));
    }

    public float[] GetState()
    {
        var (neut, enemy, frontier) = GetFrontier(FactionOwner.Blue);
        int weakEnemy = 5;
        foreach (var e in enemy)
            if (e.Defense < weakEnemy) weakEnemy = e.Defense;

        float avgDef = 0f;
        if (frontier.Count > 0)
        {
            foreach (var f in frontier) avgDef += f.Defense;
            avgDef /= frontier.Count;
        }

        float denom = Math.Max(1f, ClaimableTiles);
        return new[]
        {
            Math.Clamp(BlueTiles / denom, 0f, 1f),
            Math.Clamp(RedTiles / denom, 0f, 1f),
            Math.Clamp(BlueGold / 120f, 0f, 1f),
            Math.Clamp(BlueIncome / 40f, 0f, 1f),
            Math.Clamp(neut.Count / 12f, 0f, 1f),
            Math.Clamp(enemy.Count / 10f, 0f, 1f),
            Math.Clamp(weakEnemy / 5f, 0f, 1f),
            Math.Clamp(avgDef / 5f, 0f, 1f)
        };
    }

    public float[]? GetOracleTarget()
    {
        var (neut, enemy, frontier) = GetFrontier(FactionOwner.Blue);

        if (BlueIncome < 14 && BlueGold >= 20)
            return new[] { 0f, 0f, 1f, 0f }; // Build Mine early

        if (neut.Count > 0 && BlueGold >= 12)
            return new[] { 1f, 0f, 0f, 0f }; // Expand to neutral

        if (enemy.Count > 0 && BlueGold >= 18)
            return new[] { 0f, 1f, 0f, 0f }; // Attack enemy

        if (frontier.Count > 0 && BlueGold >= 15)
            return new[] { 0f, 0f, 0f, 1f }; // Fortify

        return new[] { 1f, 0f, 0f, 0f };
    }

    public StepOutcome Step(int action)
    {
        StepCount++;
        float reward = 0f;

        // Blue (103KNN) turn
        reward += ExecuteFactionAction(FactionOwner.Blue, action);

        // Red (Rival AI) turn
        int redAction = ChooseRedAction();
        ExecuteFactionAction(FactionOwner.Red, redAction);

        // Collect income
        RecalculateStats();
        BlueGold = Math.Min(300, BlueGold + Math.Max(2, BlueIncome / 2));
        RedGold = Math.Min(300, RedGold + Math.Max(2, RedIncome / 2));

        // Victory / Defeat check (no time/step limit!)
        if (RedTiles == 0 || BlueTiles >= ClaimableTiles * 0.72)
        {
            BlueWins++;
            IsEpisodeOver = true;
            return new StepOutcome(15f, true, true, CurrentScore);
        }

        if (BlueTiles == 0 || RedTiles >= ClaimableTiles * 0.78)
        {
            IsEpisodeOver = true;
            return new StepOutcome(-10f, true, false, CurrentScore);
        }

        return new StepOutcome(reward, false, BlueTiles > RedTiles, CurrentScore);
    }

    private float ExecuteFactionAction(FactionOwner faction, int action)
    {
        bool isBlue = faction == FactionOwner.Blue;
        int gold = isBlue ? BlueGold : RedGold;
        var (neut, enemy, frontier) = GetFrontier(faction);
        float reward = 0f;

        switch (action)
        {
            case 0: // Expand to highest-value adjacent neutral tile (cost 12)
                if (neut.Count > 0 && gold >= 12)
                {
                    HexTile best = neut[0];
                    foreach (var n in neut)
                        if (n.Terrain > best.Terrain) best = n;
                    best.Owner = faction;
                    best.Defense = best.Terrain == HexTerrain.Mountain ? 2 : 1;
                    gold -= 12;
                    reward = 1.2f;
                }
                else reward = -0.15f;
                break;

            case 1: // Attack weakest adjacent enemy tile (cost 18)
                if (enemy.Count > 0 && gold >= 18)
                {
                    HexTile target = enemy[0];
                    foreach (var e in enemy)
                        if (e.Defense < target.Defense) target = e;

                    int attackCost = 14 + target.Defense * 3;
                    if (gold >= attackCost)
                    {
                        gold -= attackCost;
                        target.Owner = faction;
                        target.Building = HexBuilding.None;
                        target.Defense = 1;
                        reward = 2.5f;
                    }
                    else
                    {
                        target.Defense = Math.Max(1, target.Defense - 1);
                        gold -= 10;
                        reward = 0.4f;
                    }
                }
                else reward = -0.15f;
                break;

            case 2: // Build Mine on owned tile without building (cost 20)
                if (gold >= 20)
                {
                    HexTile? candidate = null;
                    for (int c = 0; c < Cols && candidate == null; c++)
                        for (int r = 0; r < Rows && candidate == null; r++)
                            if (Grid[c, r].Owner == faction && Grid[c, r].Building == HexBuilding.None)
                                candidate = Grid[c, r];

                    if (candidate != null)
                    {
                        candidate.Building = HexBuilding.Mine;
                        gold -= 20;
                        reward = 1.5f;
                    }
                    else reward = -0.1f;
                }
                else reward = -0.1f;
                break;

            case 3: // Fortify frontier tile (cost 15)
                if (frontier.Count > 0 && gold >= 15)
                {
                    HexTile weakest = frontier[0];
                    foreach (var f in frontier)
                        if (f.Defense < weakest.Defense) weakest = f;
                    if (weakest.Defense < 5)
                    {
                        weakest.Defense += 2;
                        if (weakest.Building == HexBuilding.None) weakest.Building = HexBuilding.Fortress;
                        gold -= 15;
                        reward = 0.8f;
                    }
                    else reward = -0.1f;
                }
                else reward = -0.1f;
                break;
        }

        if (isBlue) BlueGold = gold;
        else RedGold = gold;

        return reward;
    }

    private int ChooseRedAction()
    {
        var (neut, enemy, frontier) = GetFrontier(FactionOwner.Red);
        if (RedIncome < 14 && RedGold >= 20 && _rng.NextDouble() < 0.6) return 2;
        if (neut.Count > 0 && RedGold >= 12) return 0;
        if (enemy.Count > 0 && RedGold >= 20) return 1;
        if (frontier.Count > 0 && RedGold >= 15) return 3;
        return 0;
    }
}
