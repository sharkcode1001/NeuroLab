using System;
using System.Collections.Generic;

namespace NeuroLab.Games;

/// <summary>
/// NeuroLander: Autonomous 2D lunar rocket landing environment.
/// Watch the 103KNN SNN progress from uncontrolled crashes to stabilized hover and soft pad touchdowns.
/// </summary>
public sealed class LanderEnvironment : IGameEnvironment
{
    public const int MaxSteps = 420;
    public const float PadY = 0.88f;
    public const float PadHalfWidth = 0.095f;
    public const float MaxSafeVy = 0.11f;
    public const float MaxSafeVx = 0.09f;
    private const int TerrainSegments = 32;

    private Random _rng = new(103);
    private float _prevPotential;

    public string Id => "lander";
    public string DisplayName => "NeuroLander";
    public string Description => "Autonomous lunar rocket landing: align over the pad, brake descent, and touch down softly.";
    public int InputDim => 20;
    public int OutputDim => 4;

    public string[] InputLabels { get; } =
    {
        "PadLeft", "PadRight", "PadHeight", "GroundAlt",
        "GndRayFL", "GndRayL", "GndRayC", "GndRayR", "GndRayFR",
        "PadRayFL", "PadRayL", "PadRayC", "PadRayR", "PadRayFR",
        "VelLeft", "VelRight", "VelDown", "VelUp", "BrakeNeed", "Fuel"
    };

    public string[] ActionLabels { get; } =
    {
        "Coast", "Main Thrust", "Thrust Left", "Thrust Right"
    };

    public double CurrentScore { get; private set; }
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    public float X { get; private set; }
    public float Y { get; private set; }
    public float Vx { get; private set; }
    public float Vy { get; private set; }
    public float Angle { get; private set; } // 0 = upright, + = tilted right
    public float AngularVel { get; private set; }
    public float Fuel { get; private set; }
    public float PadX { get; private set; } = 0.5f;

    public bool MainThrustActive { get; private set; }
    public bool LeftRcsActive { get; private set; }
    public bool RightRcsActive { get; private set; }
    public bool Landed { get; private set; }
    public bool Crashed { get; private set; }

    public int LandingsCount { get; private set; }
    public int AttemptsCount { get; private set; }
    public string LastOutcomeSummary { get; private set; } = "Ready for descent";

    public float[] TerrainHeights { get; } = new float[TerrainSegments + 1];
    public List<(float X, float Y)> Trail { get; } = new(48);
    public (float HitX, float HitY, float Proximity, bool HitPad)[] LastRayHits { get; } = new (float, float, float, bool)[5];

    public LanderEnvironment()
    {
        Reset(103);
    }

    public void Reset(int? seed = null)
    {
        if (seed.HasValue)
            _rng = new Random(seed.Value);

        PadX = 0.34f + (float)_rng.NextDouble() * 0.32f;
        BuildTerrain();

        X = 0.20f + (float)_rng.NextDouble() * 0.60f;
        Y = 0.12f;
        Vx = ((float)_rng.NextDouble() - 0.5f) * 0.14f;
        Vy = 0.03f;
        Angle = ((float)_rng.NextDouble() - 0.5f) * 0.36f;
        AngularVel = ((float)_rng.NextDouble() - 0.5f) * 0.18f;
        Fuel = 1.0f;

        MainThrustActive = false;
        LeftRcsActive = false;
        RightRcsActive = false;
        Landed = false;
        Crashed = false;

        StepCount = 0;
        CurrentScore = 0;
        IsEpisodeOver = false;
        Trail.Clear();
        Trail.Add((X, Y));

        _prevPotential = ComputePotential();
    }

    private void BuildTerrain()
    {
        for (int i = 0; i <= TerrainSegments; i++)
        {
            float tx = (float)i / TerrainSegments;
            if (MathF.Abs(tx - PadX) <= PadHalfWidth * 1.08f)
            {
                TerrainHeights[i] = PadY;
            }
            else
            {
                float wave = MathF.Sin(tx * 17.0f + PadX * 9.0f) * 0.045f +
                             MathF.Cos(tx * 31.0f) * 0.025f;
                TerrainHeights[i] = Math.Clamp(PadY - 0.035f + wave, 0.72f, 0.94f);
            }
        }
    }

    private float SampleTerrainY(float x)
    {
        if (MathF.Abs(x - PadX) <= PadHalfWidth)
            return PadY;

        float fx = Math.Clamp(x, 0f, 1f) * TerrainSegments;
        int idx = Math.Clamp((int)fx, 0, TerrainSegments - 1);
        float t = fx - idx;
        return TerrainHeights[idx] * (1f - t) + TerrainHeights[idx + 1] * t;
    }

    private float ComputePotential()
    {
        float dx = MathF.Abs(X - PadX);
        float dy = MathF.Max(0f, PadY - Y);
        float dist = MathF.Sqrt(dx * dx + dy * dy);
        float speed = MathF.Sqrt(Vx * Vx + Vy * Vy);
        return -dist * 24f - speed * 8f - MathF.Abs(Angle) * 6f;
    }

    private float CastDownwardRay(float angleOffsetRad, out float hitX, out float hitY, out bool hitPad)
    {
        const float maxDist = 1.45f; // Full arena span (no short range cutoff)
        const float normScale = 1.25f;
        const float step = 0.014f;
        float dirAngle = MathF.PI * 0.5f + Angle + angleOffsetRad;
        float dx = MathF.Cos(dirAngle);
        float dy = MathF.Sin(dirAngle);

        float dist = 0f;
        hitX = X + dx * maxDist;
        hitY = Y + dy * maxDist;
        hitPad = false;

        while (dist < maxDist)
        {
            dist += step;
            float rx = X + dx * dist;
            float ry = Y + dy * dist;

            if (rx <= 0.04f || rx >= 0.96f || ry <= 0.02f)
            {
                hitX = Math.Clamp(rx, 0.04f, 0.96f);
                hitY = Math.Clamp(ry, 0.02f, 1.0f);
                hitPad = false;
                return 1f - Math.Clamp(dist / normScale, 0.02f, 1f);
            }

            if (ry >= SampleTerrainY(rx) - 0.025f)
            {
                hitX = rx;
                hitY = ry;
                hitPad = MathF.Abs(rx - PadX) <= PadHalfWidth;
                return 1f - Math.Clamp(dist / normScale, 0.02f, 1f);
            }
        }

        return 0f;
    }

    public float[] GetState()
    {
        // Unipolar channels [0, 1] so TTFS encoding fires earliest for urgent directions
        // (avoids 0.5-centered encoding where far-left = 0.0 produces zero spikes)
        float padLeft = Math.Clamp((X - PadX) * 2.2f, 0f, 1f);
        float padRight = Math.Clamp((PadX - X) * 2.2f, 0f, 1f);
        float padHeight = Math.Clamp((PadY - Y) / 0.85f, 0f, 1f);
        float groundAlt = Math.Clamp((SampleTerrainY(X) - Y) / 0.85f, 0f, 1f);

        // 5 downward raycast sensors spanning 120 degrees (-60°, -30°, 0°, +30°, +60°)
        // Split into Ground/Obstacle proximity vs Landing Pad proximity
        const float deg60 = MathF.PI / 3f;
        const float deg30 = MathF.PI / 6f;
        float[] angles = { deg60, deg30, 0f, -deg30, -deg60 };
        float gndFL = 0f, gndL = 0f, gndC = 0f, gndR = 0f, gndFR = 0f;
        float padFL = 0f, padL = 0f, padC = 0f, padR = 0f, padFR = 0f;

        for (int i = 0; i < 5; i++)
        {
            float prox = CastDownwardRay(angles[i], out float hx, out float hy, out bool hitPad);
            LastRayHits[i] = (hx, hy, prox, hitPad);
            float gVal = (prox > 0f && !hitPad) ? prox : 0f;
            float pVal = (prox > 0f && hitPad) ? prox : 0f;
            switch (i)
            {
                case 0: gndFL = gVal; padFL = pVal; break;
                case 1: gndL = gVal;  padL = pVal;  break;
                case 2: gndC = gVal;  padC = pVal;  break;
                case 3: gndR = gVal;  padR = pVal;  break;
                case 4: gndFR = gVal; padFR = pVal; break;
            }
        }

        float velLeft = Math.Clamp(-Vx / MaxSafeVx, 0f, 1f);
        float velRight = Math.Clamp(Vx / MaxSafeVx, 0f, 1f);
        float velDown = Math.Clamp(Vy / MaxSafeVy, 0f, 1f);
        float velUp = Math.Clamp(-Vy / MaxSafeVy, 0f, 1f);
        float desiredVy = 0.035f + MathF.Min(padHeight, groundAlt) * 0.13f;
        float brakeNeed = Math.Clamp((Vy - desiredVy) / (MaxSafeVy * 0.65f), 0f, 1f);
        float fuel = Math.Clamp(Fuel, 0f, 1f);

        return new[]
        {
            padLeft, padRight, padHeight, groundAlt,
            gndFL, gndL, gndC, gndR, gndFR,
            padFL, padL, padC, padR, padFR,
            velLeft, velRight, velDown, velUp, brakeNeed, fuel
        };
    }

    public StepOutcome Step(int action)
    {
        if (IsEpisodeOver)
            return new StepOutcome(0f, true, Landed, CurrentScore);

        StepCount++;
        const float dt = 0.035f;
        const float gravity = 0.23f;
        const float mainThrust = 0.48f;
        const float sideThrust = 0.30f;

        MainThrustActive = false;
        LeftRcsActive = false;
        RightRcsActive = false;

        float targetAngle = 0f;

        // Apply action (1=Main Thrust, 2=Thrust Left, 3=Thrust Right, 0=Coast)
        if (action == 1 && Fuel > 0f)
        {
            MainThrustActive = true;
            Vy -= mainThrust * dt;
            Fuel = MathF.Max(0f, Fuel - 0.0040f);
        }
        else if (action == 2 && Fuel > 0f)
        {
            MainThrustActive = true;
            RightRcsActive = true;
            targetAngle = -0.19f;
            Vx -= sideThrust * dt;
            Vy -= mainThrust * 0.82f * dt;
            Fuel = MathF.Max(0f, Fuel - 0.0045f);
        }
        else if (action == 3 && Fuel > 0f)
        {
            MainThrustActive = true;
            LeftRcsActive = true;
            targetAngle = 0.19f;
            Vx += sideThrust * dt;
            Vy -= mainThrust * 0.82f * dt;
            Fuel = MathF.Max(0f, Fuel - 0.0045f);
        }

        // Smooth SAS attitude stabilization toward targetAngle
        float angleDiff = targetAngle - Angle;
        AngularVel = (AngularVel + angleDiff * 14f * dt) * 0.78f;
        Vy += gravity * dt;
        Vx *= 0.992f;

        X += Vx * dt;
        Y += Vy * dt;
        Angle += AngularVel * dt;

        // Wrap angle to [-PI, PI]
        while (Angle > MathF.PI) Angle -= MathF.Tau;
        while (Angle < -MathF.PI) Angle += MathF.Tau;

        if (StepCount % 2 == 0)
        {
            Trail.Add((X, Y));
            if (Trail.Count > 45)
                Trail.RemoveAt(0);
        }

        float potential = ComputePotential();
        float reward = (potential - _prevPotential) * 0.45f - 0.04f;
        _prevPotential = potential;

        if (MainThrustActive) reward -= 0.03f;
        if (LeftRcsActive || RightRcsActive) reward -= 0.01f;

        bool ended = false;
        bool success = false;

        float groundY = SampleTerrainY(X);
        if (X < 0.04f || X > 0.96f || Y < 0.02f)
        {
            ended = true;
            Crashed = true;
            reward -= 50f;
            AttemptsCount++;
            LastOutcomeSummary = "Out of bounds";
        }
        else if (Y >= groundY - 0.025f)
        {
            ended = true;
            AttemptsCount++;
            bool onPad = MathF.Abs(X - PadX) <= PadHalfWidth;
            bool upright = MathF.Abs(Angle) <= 0.30f;
            bool softV = MathF.Abs(Vy) <= MaxSafeVy && MathF.Abs(Vx) <= MaxSafeVx;

            if (onPad && upright && softV)
            {
                Y = PadY - 0.025f;
                Landed = true;
                success = true;
                LandingsCount++;

                float centerBonus = (1f - MathF.Abs(X - PadX) / PadHalfWidth) * 30f;
                float attitudeBonus = (1f - MathF.Abs(Angle) / 0.30f) * 15f;
                float softnessBonus = (1f - MathF.Abs(Vy) / MaxSafeVy) * 15f;
                float fuelBonus = Fuel * 20f;

                float landingPoints = 80f + centerBonus + attitudeBonus + softnessBonus + fuelBonus;
                reward += landingPoints;
                CurrentScore = landingPoints;
                LastOutcomeSummary = $"Soft touchdown! (+{landingPoints:F0} pts, Fuel {Fuel * 100:F0}%)";
            }
            else if (!onPad)
            {
                Crashed = true;
                reward -= 50f;
                LastOutcomeSummary = "Missed landing pad";
            }
            else
            {
                Crashed = true;
                float uprightFactor = 1f - Math.Clamp(MathF.Abs(Angle) / 1.0f, 0f, 1f);
                float softFactor = 1f - Math.Clamp((MathF.Abs(Vy) + MathF.Abs(Vx)) / 0.8f, 0f, 1f);

                // On pad but tilted/too fast: softer penalty than missing the pad
                float crashPenalty = 32f - (uprightFactor * 10f + softFactor * 8f);
                reward -= Math.Max(10f, crashPenalty);

                LastOutcomeSummary = !upright ? "Tilted impact" : "Too fast on impact";
            }
        }
        else if (Fuel <= 0f)
        {
            ended = true;
            Crashed = true;
            AttemptsCount++;
            reward -= 35f;
            LastOutcomeSummary = "Out of fuel";
        }

        if (!Landed)
            CurrentScore = 0;
        IsEpisodeOver = ended;

        return new StepOutcome(reward, ended, success, CurrentScore);
    }

    public float[]? GetOracleTarget()
    {
        float height = MathF.Max(0f, PadY - Y);
        float desiredVx = Math.Clamp((PadX - X) * 0.85f, -0.20f, 0.20f);
        float vxErr = desiredVx - Vx;
        float desiredVy = 0.035f + height * 0.13f;

        int bestAction = 0; // Coast
        bool insidePad = MathF.Abs(PadX - X) <= PadHalfWidth * 0.85f;
        if (height < 0.25f && Vy > MaxSafeVy * 0.85f)
            bestAction = 1; // Prioritize soft touchdown braking near the ground
        else if (height < 0.12f && insidePad && Vy > desiredVy * 1.15f)
            bestAction = 1; // Keep upright and brake softly when already over the pad
        else if (vxErr < (insidePad && height < 0.12f ? -0.055f : -0.035f))
            bestAction = 2; // Thrust Left
        else if (vxErr > (insidePad && height < 0.12f ? 0.055f : 0.035f))
            bestAction = 3; // Thrust Right
        else if (Vy > desiredVy)
            bestAction = 1; // Main Thrust

        var target = new float[OutputDim];
        target[bestAction] = 1f;
        return target;
    }
}
