using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

public enum PelletKind
{
    Plant,
    Meat
}

public sealed class EcoPellet
{
    public float X { get; set; }
    public float Y { get; set; }
    public PelletKind Kind { get; set; }
}

public enum BibiteSpecies
{
    Herbivore,
    Predator,
    PlayerOffspring
}

public sealed class EcoBibite
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Angle { get; set; }
    public float Energy { get; set; } = 70f;
    public BibiteSpecies Species { get; set; }
}

/// <summary>
/// NeuroEcosystem: Evolutionary artificial life simulation inspired by The Bibites.
/// The 103KNN creature forages, avoids predators, manages energy, and reproduces.
/// </summary>
public sealed class EcosystemEnvironment : IGameEnvironment
{
    public string Id => "ecosystem";
    public string DisplayName => "NeuroEcosystem";
    public string Description => "Ecosistema evolutivo: forrajeo, depredadores, energía y reproducción.";
    public int InputDim => 8;
    public int OutputDim => 4;
    public string[] InputLabels => new[]
    {
        "Energy", "Health", "Food Dist", "Food Angle",
        "Pred Dist", "Pred Angle", "Bibite Dist", "Density"
    };
    public string[] ActionLabels => new[] { "Nadar", "Girar Izq", "Girar Der", "Impulso" };

    public float PlayerX { get; private set; } = 0.5f;
    public float PlayerY { get; private set; } = 0.5f;
    public float PlayerAngle { get; private set; }
    public float Energy { get; private set; } = 85f;
    public float Health { get; private set; } = 100f;
    public const float MaxEnergy = 150f;

    public int OffspringCount { get; private set; }
    public int Generation { get; private set; } = 1;
    public int FoodEaten { get; private set; }
    public int BestSurvivalSteps { get; private set; }

    private readonly List<EcoPellet> _pellets = new();
    private readonly List<EcoBibite> _bibites = new();

    public IReadOnlyList<EcoPellet> Pellets => _pellets;
    public IReadOnlyList<EcoBibite> Bibites => _bibites;

    public double CurrentScore => StepCount + OffspringCount * 100 + FoodEaten * 15;
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    private Random _rng = new(103);

    public EcosystemEnvironment()
    {
        Reset();
    }

    public void Reset(int? seed = null)
    {
        _rng = seed.HasValue ? new Random(seed.Value) : new Random(Environment.TickCount);

        PlayerX = 0.5f;
        PlayerY = 0.5f;
        PlayerAngle = (float)(_rng.NextDouble() * Math.PI * 2);
        Energy = 85f;
        Health = 100f;
        OffspringCount = 0;
        FoodEaten = 0;
        StepCount = 0;
        IsEpisodeOver = false;

        _pellets.Clear();
        for (int i = 0; i < 28; i++)
            SpawnPellet(PelletKind.Plant);

        _bibites.Clear();
        for (int i = 0; i < 8; i++)
            SpawnBibite(BibiteSpecies.Herbivore);
        for (int i = 0; i < 3; i++)
            SpawnBibite(BibiteSpecies.Predator);
    }

    private void SpawnPellet(PelletKind kind, float? x = null, float? y = null)
    {
        _pellets.Add(new EcoPellet
        {
            X = x ?? (0.05f + (float)_rng.NextDouble() * 0.90f),
            Y = y ?? (0.05f + (float)_rng.NextDouble() * 0.90f),
            Kind = kind
        });
    }

    private void SpawnBibite(BibiteSpecies species, float? x = null, float? y = null)
    {
        if (_bibites.Count >= 28) return;
        _bibites.Add(new EcoBibite
        {
            X = x ?? (0.08f + (float)_rng.NextDouble() * 0.84f),
            Y = y ?? (0.08f + (float)_rng.NextDouble() * 0.84f),
            Angle = (float)(_rng.NextDouble() * Math.PI * 2),
            Energy = species == BibiteSpecies.Predator ? 90f : 70f,
            Species = species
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

    private EcoPellet? FindNearestPellet(out float dist)
    {
        EcoPellet? best = null;
        dist = 1.5f;
        foreach (var p in _pellets)
        {
            float d = Distance(PlayerX, PlayerY, p.X, p.Y);
            if (d < dist)
            {
                dist = d;
                best = p;
            }
        }
        return best;
    }

    private EcoBibite? FindNearestBibite(BibiteSpecies? filter, out float dist)
    {
        EcoBibite? best = null;
        dist = 1.5f;
        foreach (var b in _bibites)
        {
            if (filter.HasValue && b.Species != filter.Value) continue;
            float d = Distance(PlayerX, PlayerY, b.X, b.Y);
            if (d < dist)
            {
                dist = d;
                best = b;
            }
        }
        return best;
    }

    public float[] GetState()
    {
        var food = FindNearestPellet(out float fDist);
        var pred = FindNearestBibite(BibiteSpecies.Predator, out float pDist);
        var other = FindNearestBibite(null, out float bDist);

        float fAngle = food != null
            ? NormalizeAngle(MathF.Atan2(food.Y - PlayerY, food.X - PlayerX) - PlayerAngle) / MathF.PI * 0.5f + 0.5f
            : 0.5f;
        float pAngle = pred != null
            ? NormalizeAngle(MathF.Atan2(pred.Y - PlayerY, pred.X - PlayerX) - PlayerAngle) / MathF.PI * 0.5f + 0.5f
            : 0.5f;

        int nearby = 0;
        foreach (var b in _bibites)
        {
            if (Distance(PlayerX, PlayerY, b.X, b.Y) < 0.25f) nearby++;
        }

        return new[]
        {
            Math.Clamp(Energy / MaxEnergy, 0f, 1f),
            Math.Clamp(Health / 100f, 0f, 1f),
            Math.Clamp(fDist / 1.4f, 0f, 1f),
            Math.Clamp(fAngle, 0f, 1f),
            Math.Clamp(pDist / 1.4f, 0f, 1f),
            Math.Clamp(pAngle, 0f, 1f),
            Math.Clamp(bDist / 1.4f, 0f, 1f),
            Math.Clamp(nearby / 8f, 0f, 1f)
        };
    }

    public float[]? GetOracleTarget()
    {
        var pred = FindNearestBibite(BibiteSpecies.Predator, out float pDist);
        if (pred != null && pDist < 0.16f)
        {
            // Evade predator
            float awayAngle = MathF.Atan2(PlayerY - pred.Y, PlayerX - pred.X);
            float diff = NormalizeAngle(awayAngle - PlayerAngle);
            if (diff < -0.20f) return new[] { 0f, 1f, 0f, 0f };
            if (diff > 0.20f) return new[] { 0f, 0f, 1f, 0f };
            return new[] { 0f, 0f, 0f, 1f }; // Sprint away
        }

        var food = FindNearestPellet(out _);
        if (food != null)
        {
            float targetAngle = MathF.Atan2(food.Y - PlayerY, food.X - PlayerX);
            float diff = NormalizeAngle(targetAngle - PlayerAngle);
            if (diff < -0.18f) return new[] { 0f, 1f, 0f, 0f };
            if (diff > 0.18f) return new[] { 0f, 0f, 1f, 0f };
            return new[] { 1f, 0f, 0f, 0f };
        }

        return new[] { 1f, 0f, 0f, 0f };
    }

    public StepOutcome Step(int action)
    {
        StepCount++;
        if (StepCount > BestSurvivalSteps) BestSurvivalSteps = StepCount;

        // 0 = Swim, 1 = Turn Left, 2 = Turn Right, 3 = Sprint
        float speed = 0.008f;
        float energyCost = 0.11f;

        switch (action)
        {
            case 1:
                PlayerAngle -= 0.14f;
                break;
            case 2:
                PlayerAngle += 0.14f;
                break;
            case 3:
                speed = 0.015f;
                energyCost = 0.24f;
                break;
        }

        PlayerX = Math.Clamp(PlayerX + MathF.Cos(PlayerAngle) * speed, 0.03f, 0.97f);
        PlayerY = Math.Clamp(PlayerY + MathF.Sin(PlayerAngle) * speed, 0.03f, 0.97f);
        if (PlayerX <= 0.031f || PlayerX >= 0.969f || PlayerY <= 0.031f || PlayerY >= 0.969f)
            PlayerAngle += MathF.PI * 0.5f;

        Energy = Math.Max(0f, Energy - energyCost);
        if (Energy <= 0f) Health -= 0.6f;

        float reward = 0.04f;

        // Eat pellets
        for (int i = _pellets.Count - 1; i >= 0; i--)
        {
            var p = _pellets[i];
            if (Distance(PlayerX, PlayerY, p.X, p.Y) < 0.028f)
            {
                Energy = Math.Min(MaxEnergy, Energy + (p.Kind == PelletKind.Meat ? 38f : 26f));
                Health = Math.Min(100f, Health + 8f);
                FoodEaten++;
                reward += 5.0f;
                _pellets.RemoveAt(i);
            }
        }

        // Reproduce when energy is abundant!
        if (Energy >= 132f)
        {
            Energy -= 52f;
            OffspringCount++;
            Generation++;
            reward += 12.0f;
            SpawnBibite(BibiteSpecies.PlayerOffspring, PlayerX, PlayerY);
        }

        // Grow new plants naturally
        if (_pellets.Count < 30 && _rng.NextDouble() < 0.25)
            SpawnPellet(PelletKind.Plant);

        // Update autonomous ecosystem bibites
        UpdateBibites(ref reward);

        if (Health <= 0f)
        {
            Health = 0f;
            IsEpisodeOver = true;
            return new StepOutcome(-10f, true, OffspringCount > 0 || StepCount >= 300, CurrentScore);
        }

        return new StepOutcome(reward, false, OffspringCount > 0 || StepCount >= 300, CurrentScore);
    }

    private void UpdateBibites(ref float playerReward)
    {
        for (int i = _bibites.Count - 1; i >= 0; i--)
        {
            var b = _bibites[i];
            b.Energy -= b.Species == BibiteSpecies.Predator ? 0.12f : 0.08f;

            if (b.Species == BibiteSpecies.Predator)
            {
                // Hunt nearest herbivore or player
                float targetX = PlayerX, targetY = PlayerY;
                float bestD = Distance(b.X, b.Y, PlayerX, PlayerY);
                EcoBibite? prey = null;

                foreach (var other in _bibites)
                {
                    if (other.Species == BibiteSpecies.Predator) continue;
                    float d = Distance(b.X, b.Y, other.X, other.Y);
                    if (d < bestD)
                    {
                        bestD = d;
                        prey = other;
                        targetX = other.X;
                        targetY = other.Y;
                    }
                }

                if (bestD < 0.35f)
                {
                    b.Angle = MathF.Atan2(targetY - b.Y, targetX - b.X);
                }
                else if (_rng.NextDouble() < 0.06)
                {
                    b.Angle += ((float)_rng.NextDouble() - 0.5f) * 0.8f;
                }

                float pSpeed = 0.0085f;
                b.X = Math.Clamp(b.X + MathF.Cos(b.Angle) * pSpeed, 0.03f, 0.97f);
                b.Y = Math.Clamp(b.Y + MathF.Sin(b.Angle) * pSpeed, 0.03f, 0.97f);

                // Bite player
                if (Distance(b.X, b.Y, PlayerX, PlayerY) < 0.028f)
                {
                    Health -= 9f;
                    b.Energy = Math.Min(MaxEnergy, b.Energy + 18f);
                    playerReward -= 3.0f;
                }
                else if (prey != null && Distance(b.X, b.Y, prey.X, prey.Y) < 0.025f)
                {
                    prey.Energy -= 45f;
                    b.Energy = Math.Min(MaxEnergy, b.Energy + 30f);
                }
            }
            else
            {
                // Herbivores & PlayerOffspring seek nearest plant
                EcoPellet? nearestPlant = null;
                float minPD = 0.35f;
                foreach (var p in _pellets)
                {
                    float d = Distance(b.X, b.Y, p.X, p.Y);
                    if (d < minPD) { minPD = d; nearestPlant = p; }
                }

                if (nearestPlant != null)
                    b.Angle = MathF.Atan2(nearestPlant.Y - b.Y, nearestPlant.X - b.X);
                else if (_rng.NextDouble() < 0.08)
                    b.Angle += ((float)_rng.NextDouble() - 0.5f) * 0.9f;

                float hSpeed = 0.007f;
                b.X = Math.Clamp(b.X + MathF.Cos(b.Angle) * hSpeed, 0.03f, 0.97f);
                b.Y = Math.Clamp(b.Y + MathF.Sin(b.Angle) * hSpeed, 0.03f, 0.97f);

                if (nearestPlant != null && Distance(b.X, b.Y, nearestPlant.X, nearestPlant.Y) < 0.024f)
                {
                    b.Energy += 25f;
                    _pellets.Remove(nearestPlant);
                }

                if (b.Energy >= 130f)
                {
                    b.Energy -= 55f;
                    SpawnBibite(b.Species, b.X, b.Y);
                }
            }

            if (b.Energy <= 0f)
            {
                SpawnPellet(PelletKind.Meat, b.X, b.Y);
                _bibites.RemoveAt(i);
            }
        }

        // Keep ecosystem alive if all predators or herbivores vanish
        int herbCount = 0, predCount = 0;
        foreach (var b in _bibites)
        {
            if (b.Species == BibiteSpecies.Predator) predCount++;
            else herbCount++;
        }
        if (herbCount < 4) SpawnBibite(BibiteSpecies.Herbivore);
        if (predCount < 2) SpawnBibite(BibiteSpecies.Predator);
    }
}
