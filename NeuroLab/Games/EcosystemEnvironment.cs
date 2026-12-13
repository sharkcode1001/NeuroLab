using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

public enum PelletKind
{
    Plant,
    Meat,
    Toxic
}

public enum EcoSeason
{
    Spring,
    Summer,
    Autumn,
    Winter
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
    public string Description => "Evolutionary ecosystem: foraging, predators, energy, and reproduction.";
    public int InputDim => 8;
    public int OutputDim => 4;
    public string[] InputLabels => new[]
    {
        "Energy", "Health", "Food Dist", "Food Angle",
        "Pred Dist", "Pred Angle", "Bibite Dist", "Density"
    };
    public string[] ActionLabels => new[] { "Swim", "Turn Left", "Turn Right", "Boost" };

    public float PlayerX { get; private set; } = 0.5f;
    public float PlayerY { get; private set; } = 0.5f;
    public float PlayerAngle { get; private set; }
    public float Energy { get; private set; } = 50f;
    public float Health { get; private set; } = 20f;
    public const float MaxEnergy = 100f;
    public const float MaxHealth = 100f;

    public float PlayerSizeScale { get; private set; } = 1.0f;
    public EcoSeason CurrentSeason { get; private set; } = EcoSeason.Spring;
    public float SpeedGene { get; private set; } = 1.0f;
    public float VisionGene { get; private set; } = 1.0f;

    public int OffspringCount { get; private set; }
    public int Generation { get; private set; } = 1;
    public int FoodEaten { get; private set; }
    public int PredatorKills { get; private set; }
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
        Energy = 65f;
        Health = 60f;
        PlayerSizeScale = 1.0f;
        CurrentSeason = EcoSeason.Spring;
        SpeedGene = 1.0f;
        VisionGene = 1.0f;
        OffspringCount = 0;
        FoodEaten = 0;
        PredatorKills = 0;
        StepCount = 0;
        IsEpisodeOver = false;

        _pellets.Clear();
        for (int i = 0; i < 25; i++)
            SpawnPellet(PelletKind.Plant);

        _bibites.Clear();
        for (int i = 0; i < 6; i++)
            SpawnBibite(BibiteSpecies.Herbivore);
        for (int i = 0; i < 2; i++)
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
            Energy = 50f, // All enemies start with 50 energy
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

    private EcoPellet? FindNearestEdiblePellet(out float dist)
    {
        EcoPellet? best = null;
        dist = 1.5f;
        foreach (var p in _pellets)
        {
            if (p.Kind == PelletKind.Toxic) continue;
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
        var food = FindNearestEdiblePellet(out float fDist);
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
            Math.Clamp(Health / MaxHealth, 0f, 1f),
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

        var food = FindNearestEdiblePellet(out _);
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

        // Climate Season Cycle (rotates every 120 steps)
        CurrentSeason = (EcoSeason)((StepCount / 120) % 4);

        var prevFood = FindNearestEdiblePellet(out float prevFoodDist);
        var prevPred = FindNearestBibite(BibiteSpecies.Predator, out float prevPredDist);

        // 0 = Swim, 1 = Turn Left, 2 = Turn Right, 3 = Boost
        float baseSpeed = 0.0085f * SpeedGene;
        float energyCost = 0.10f;

        // Season modifiers
        if (CurrentSeason == EcoSeason.Summer)
        {
            baseSpeed *= 1.2f;
            energyCost *= 1.25f;
        }
        else if (CurrentSeason == EcoSeason.Winter)
        {
            baseSpeed *= 0.85f;
            Energy = Math.Max(0f, Energy - 0.03f); // Cold weather energy drain
        }

        float speed = baseSpeed;
        switch (action)
        {
            case 1:
                PlayerAngle -= 0.16f;
                speed = baseSpeed * 0.72f;
                break;
            case 2:
                PlayerAngle += 0.16f;
                speed = baseSpeed * 0.72f;
                break;
            case 3:
                speed = baseSpeed * 1.8f;
                energyCost *= 1.8f;
                break;
        }

        PlayerX = Math.Clamp(PlayerX + MathF.Cos(PlayerAngle) * speed, 0.03f, 0.97f);
        PlayerY = Math.Clamp(PlayerY + MathF.Sin(PlayerAngle) * speed, 0.03f, 0.97f);
        if (PlayerX <= 0.031f || PlayerX >= 0.969f || PlayerY <= 0.031f || PlayerY >= 0.969f)
            PlayerAngle += MathF.PI * 0.5f;

        Energy = Math.Max(0f, Energy - energyCost);
        if (Energy <= 0f) Health -= 0.6f;

        float reward = -0.02f;

        // Directional shaping: reward approaching edible food & evading close predators
        if (prevPred != null && prevPredDist < 0.22f)
        {
            float newPredDist = Distance(PlayerX, PlayerY, prevPred.X, prevPred.Y);
            reward += newPredDist > prevPredDist ? 0.35f : -0.45f;
        }
        else if (prevFood != null)
        {
            float newFoodDist = Distance(PlayerX, PlayerY, prevFood.X, prevFood.Y);
            reward += newFoodDist < prevFoodDist ? 0.18f : -0.10f;
        }

        // Eat pellets and combat against predators!
        float eatRadius = 0.028f * PlayerSizeScale;
        for (int i = _pellets.Count - 1; i >= 0; i--)
        {
            var p = _pellets[i];
            if (Distance(PlayerX, PlayerY, p.X, p.Y) < eatRadius)
            {
                if (p.Kind == PelletKind.Plant)
                {
                    // Green food: +2 health/size, +10 energy
                    Energy = Math.Min(MaxEnergy, Energy + 10f);
                    Health = Math.Min(MaxHealth, Health + 2f);
                    PlayerSizeScale = Math.Min(2.0f, PlayerSizeScale + 0.05f);
                    FoodEaten++;
                    reward += 2.0f;
                }
                else if (p.Kind == PelletKind.Toxic)
                {
                    // Red toxic food: Decreases size and damages health
                    Health = Math.Max(0f, Health - 4f);
                    PlayerSizeScale = Math.Max(0.5f, PlayerSizeScale - 0.05f);
                    reward -= 3.0f;
                }
                else
                {
                    // Meat food: +3 health/size, +15 energy
                    Energy = Math.Min(MaxEnergy, Energy + 15f);
                    Health = Math.Min(MaxHealth, Health + 3f);
                    PlayerSizeScale = Math.Min(2.0f, PlayerSizeScale + 0.06f);
                    FoodEaten++;
                    reward += 4.0f;
                }
                _pellets.RemoveAt(i);
            }
        }

        // Combat: Player vs Predators
        for (int i = _bibites.Count - 1; i >= 0; i--)
        {
            var b = _bibites[i];
            if (b.Species == BibiteSpecies.Predator && Distance(PlayerX, PlayerY, b.X, b.Y) < 0.028f)
            {
                // Winner keeps difference: winner_health - loser_health
                if (Health > b.Energy)
                {
                    // Player wins: keeps difference (Health - enemy_energy)
                    Health = Health - b.Energy;
                    PredatorKills++;
                    reward += 10.0f;
                    SpawnPellet(PelletKind.Meat, b.X, b.Y);
                    _bibites.RemoveAt(i);
                }
                else if (b.Energy > Health)
                {
                    // Enemy wins: keeps difference (enemy_energy - Health), player dies
                    b.Energy = b.Energy - Health;
                    Health = 0f;
                    reward -= 5.0f;
                    _bibites.RemoveAt(i);
                }
                // If equal, both die
                else
                {
                    Health = 0f;
                    _bibites.RemoveAt(i);
                }
            }
        }

        // Health is gained only by eating (no passive walking regeneration)

        // No player reproduction - removed genetic offspring system

        // Grow new plants or toxic pellets based on season
        if (_pellets.Count < 30 && _rng.NextDouble() < (CurrentSeason == EcoSeason.Spring ? 0.35 : 0.20))
        {
            PelletKind kindToSpawn = PelletKind.Plant;
            if (CurrentSeason == EcoSeason.Autumn && _rng.NextDouble() < 0.45)
            {
                kindToSpawn = PelletKind.Toxic;
            }
            else if (_rng.NextDouble() < 0.15)
            {
                kindToSpawn = PelletKind.Toxic;
            }
            SpawnPellet(kindToSpawn);
        }

        // Update autonomous ecosystem bibites
        UpdateBibites(ref reward);

        // Episode ends ONLY when health reaches 0 (agent dies)
        if (Health <= 0f)
        {
            Health = 0f;
            IsEpisodeOver = true;
            return new StepOutcome(-10f, true, StepCount >= 300, CurrentScore);
        }

        return new StepOutcome(reward, false, false, CurrentScore); // Ongoing episode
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

                float pSpeed = 0.0072f;
                b.X = Math.Clamp(b.X + MathF.Cos(b.Angle) * pSpeed, 0.03f, 0.97f);
                b.Y = Math.Clamp(b.Y + MathF.Sin(b.Angle) * pSpeed, 0.03f, 0.97f);

                // Predators ONLY eat meat (from dead NPCs/player)
                for (int pi = _pellets.Count - 1; pi >= 0; pi--)
                {
                    var p = _pellets[pi];
                    if (p.Kind == PelletKind.Meat && Distance(b.X, b.Y, p.X, p.Y) < 0.025f)
                    {
                        b.Energy = Math.Min(MaxEnergy, b.Energy + 5f);
                        _pellets.RemoveAt(pi);
                    }
                }

                // Combat: Predator vs Player - winner keeps difference
                if (Distance(b.X, b.Y, PlayerX, PlayerY) < 0.028f)
                {
                    if (b.Energy > Health)
                    {
                        b.Energy = b.Energy - Health;
                        Health = 0f;
                        playerReward -= 5.0f;
                    }
                    else if (Health > b.Energy)
                    {
                        Health = Health - b.Energy;
                        b.Energy = 0f;
                        Energy = Math.Min(MaxEnergy, Energy + 10f);
                    }
                    else
                    {
                        Health = 0f;
                        b.Energy = 0f;
                    }
                }

                // Combat: Predator vs other NPCs - winner keeps difference
                for (int j = _bibites.Count - 1; j >= 0; j--)
                {
                    if (j == i) continue;
                    var other = _bibites[j];
                    if (Distance(b.X, b.Y, other.X, other.Y) < 0.025f)
                    {
                        if (b.Energy > other.Energy)
                        {
                            b.Energy = b.Energy - other.Energy;
                            other.Energy = 0f;
                            b.Energy = Math.Min(MaxEnergy, b.Energy + 3f);
                        }
                        else if (other.Energy > b.Energy)
                        {
                            other.Energy = other.Energy - b.Energy;
                            b.Energy = 0f;
                            other.Energy = Math.Min(MaxEnergy, other.Energy + 3f);
                        }
                        else
                        {
                            b.Energy = 0f;
                            other.Energy = 0f;
                        }
                    }
                }
            }
            else
            {
                // Herbivores seek nearest plant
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
                    b.Energy = Math.Min(MaxEnergy, b.Energy + 3f);
                    _pellets.Remove(nearestPlant);
                }

                // Herbivore combat vs Predator: winner keeps difference
                for (int j = _bibites.Count - 1; j >= 0; j--)
                {
                    if (j == i) continue;
                    var other = _bibites[j];
                    if (other.Species == BibiteSpecies.Predator && Distance(b.X, b.Y, other.X, other.Y) < 0.025f)
                    {
                        if (b.Energy > other.Energy)
                        {
                            b.Energy = b.Energy - other.Energy;
                            other.Energy = 0f;
                            b.Energy = Math.Min(MaxEnergy, b.Energy + 2f);
                        }
                        else if (other.Energy > b.Energy)
                        {
                            other.Energy = other.Energy - b.Energy;
                            b.Energy = 0f;
                            other.Energy = Math.Min(MaxEnergy, other.Energy + 3f);
                        }
                        else
                        {
                            b.Energy = 0f;
                            other.Energy = 0f;
                        }
                    }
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
