using System;

namespace NeuroLab.Games;

/// <summary>
/// NeuroPong: Two paddles (Left = Human or Auto-Bot, Right = 103KNN AI) and a ball in [0, 1] x [0, 1].
/// Evaluates trajectory prediction, speed adaptation, and retention.
/// </summary>
public sealed class PongEnvironment : IGameEnvironment
{
    public string Id => "pong";
    public string DisplayName => "NeuroPong";
    public string Description => "Opponent that learns to anticipate where the ball will land.";
    public NeuromorphicPackageKind PackageKind => NeuromorphicPackageKind.Core;
    public int InputDim => 6;
    public int OutputDim => 3;
    public string[] InputLabels => new[] { "Ball X", "Ball Y", "Vel X", "Vel Y", "Paddle Y", "Impact ΔY" };
    public string[] ActionLabels => new[] { "Up", "Down", "Stay" };

    public float BallX { get; private set; } = 0.5f;
    public float BallY { get; private set; } = 0.5f;
    public float BallVx { get; private set; } = 0.014f;
    public float BallVy { get; private set; } = 0.009f;

    public float LeftPaddleY { get; private set; } = 0.5f;
    public float RightPaddleY { get; private set; } = 0.5f;
    public float PaddleHeight { get; } = 0.18f;
    public float PaddleSpeed { get; } = 0.022f;

    public float SpeedMultiplier { get; set; } = 1.0f;
    public float BotSpeedFactor { get; set; } = 0.55f;
    public bool CountRallyAsSuccessOnLoss { get; set; } = true;
    public bool HumanControlsLeft { get; set; } = false;
    public int HumanMoveDirection { get; set; } = 0; // -1 Up, +1 Down, 0 Stay

    public int HumanScore { get; private set; }
    public int AiScore { get; private set; }
    public int AiHits { get; private set; }
    public int AiMisses { get; private set; }
    public int RallyHits { get; private set; }

    public double CurrentScore => RallyHits * 10.0;
    public int StepCount { get; private set; }
    public bool IsEpisodeOver { get; private set; }

    private Random _rng = new(103);

    public void Reset(int? seed = null)
    {
        if (seed.HasValue) _rng = new Random(seed.Value);
        ResetBall(towardRight: true);
        LeftPaddleY = 0.5f;
        RightPaddleY = 0.5f;
        StepCount = 0;
        RallyHits = 0;
        IsEpisodeOver = false;
    }

    public void ResetMatchScores()
    {
        HumanScore = 0;
        AiScore = 0;
        AiHits = 0;
        AiMisses = 0;
    }

    private void ResetBall(bool towardRight)
    {
        BallX = 0.5f;
        BallY = 0.25f + (float)_rng.NextDouble() * 0.5f;
        float baseVx = 0.014f * SpeedMultiplier;
        BallVx = towardRight ? baseVx : -baseVx;
        float angle = ((float)_rng.NextDouble() * 2f - 1f) * 0.013f * SpeedMultiplier;
        if (Math.Abs(angle) < 0.003f) angle = 0.006f * SpeedMultiplier;
        BallVy = angle;
    }

    public float EstimateImpactY()
    {
        if (BallVx <= 0f) return 0.5f;
        float x = BallX;
        float y = BallY;
        float vx = BallVx;
        float vy = BallVy;
        float targetX = 0.94f;
        int guard = 0;
        while (x < targetX && guard++ < 200)
        {
            x += vx;
            y += vy;
            if (y < 0.02f) { y = 0.02f; vy = -vy; }
            else if (y > 0.98f) { y = 0.98f; vy = -vy; }
        }
        return Math.Clamp(y, 0f, 1f);
    }

    public float[] GetState()
    {
        float impactY = EstimateImpactY();
        float deltaY = Math.Clamp((impactY - RightPaddleY) * 0.5f + 0.5f, 0f, 1f);
        float normVx = Math.Clamp(BallVx / (0.03f * Math.Max(1f, SpeedMultiplier)) * 0.5f + 0.5f, 0f, 1f);
        float normVy = Math.Clamp(BallVy / (0.03f * Math.Max(1f, SpeedMultiplier)) * 0.5f + 0.5f, 0f, 1f);

        return new[]
        {
            Math.Clamp(BallX, 0f, 1f),
            Math.Clamp(BallY, 0f, 1f),
            normVx,
            normVy,
            Math.Clamp(RightPaddleY, 0f, 1f),
            deltaY
        };
    }

    public float[]? GetOracleTarget()
    {
        float targetY = BallVx > 0f ? EstimateImpactY() : 0.5f;
        float diff = targetY - RightPaddleY;
        if (diff < -0.025f) return new[] { 1f, 0f, 0f }; // Up
        if (diff > 0.025f) return new[] { 0f, 1f, 0f };  // Down
        return new[] { 0f, 0f, 1f };                      // Stay
    }

    public StepOutcome Step(int action)
    {
        StepCount++;

        // Move AI (Right Paddle): 0 = Up, 1 = Down, 2 = Stay
        if (action == 0) RightPaddleY -= PaddleSpeed;
        else if (action == 1) RightPaddleY += PaddleSpeed;
        RightPaddleY = Math.Clamp(RightPaddleY, PaddleHeight * 0.5f, 1f - PaddleHeight * 0.5f);

        // Move Left Paddle (Human or Auto-Bot)
        if (HumanControlsLeft)
        {
            LeftPaddleY += HumanMoveDirection * PaddleSpeed;
        }
        else
        {
            // Competitive sparring bot on the left (allows trained AI to score)
            float target = BallVx < 0f ? BallY : 0.5f;
            if (target < LeftPaddleY - 0.025f) LeftPaddleY -= PaddleSpeed * BotSpeedFactor;
            else if (target > LeftPaddleY + 0.025f) LeftPaddleY += PaddleSpeed * BotSpeedFactor;
        }
        LeftPaddleY = Math.Clamp(LeftPaddleY, PaddleHeight * 0.5f, 1f - PaddleHeight * 0.5f);

        // Advance Ball
        BallX += BallVx;
        BallY += BallVy;

        if (BallY <= 0.02f)
        {
            BallY = 0.02f;
            BallVy = Math.Abs(BallVy);
        }
        else if (BallY >= 0.98f)
        {
            BallY = 0.98f;
            BallVy = -Math.Abs(BallVy);
        }

        float reward = 0f;
        bool episodeEnded = false;
        bool isSuccess = false;

        // Shaping reward: aligning with estimated impact point
        float impactY = EstimateImpactY();
        float distToImpact = Math.Abs(impactY - RightPaddleY);
        reward += distToImpact < PaddleHeight * 0.45f ? 0.05f : -0.02f;

        // Left paddle collision
        if (BallX <= 0.06f && BallVx < 0f)
        {
            if (Math.Abs(BallY - LeftPaddleY) <= PaddleHeight * 0.58f)
            {
                BallX = 0.06f;
                BallVx = Math.Abs(BallVx);
                float offset = (BallY - LeftPaddleY) / (PaddleHeight * 0.5f);
                BallVy = Math.Clamp(BallVy + offset * 0.005f, -0.022f * SpeedMultiplier, 0.022f * SpeedMultiplier);
            }
            else if (BallX <= 0.01f)
            {
                AiScore++;
                reward += 2.0f;
                episodeEnded = true;
                isSuccess = true;
            }
        }

        // Right paddle (AI) collision
        if (BallX >= 0.94f && BallVx > 0f)
        {
            if (Math.Abs(BallY - RightPaddleY) <= PaddleHeight * 0.58f)
            {
                BallX = 0.94f;
                BallVx = -Math.Abs(BallVx);
                float offset = (BallY - RightPaddleY) / (PaddleHeight * 0.5f);
                BallVy = Math.Clamp(BallVy + offset * 0.005f, -0.022f * SpeedMultiplier, 0.022f * SpeedMultiplier);
                AiHits++;
                RallyHits++;
                reward += 5.0f;
            }
            else if (BallX >= 0.99f)
            {
                HumanScore++;
                AiMisses++;
                reward -= 5.0f;
                episodeEnded = true;
                isSuccess = CountRallyAsSuccessOnLoss && RallyHits >= 3;
            }
        }

        IsEpisodeOver = episodeEnded;
        return new StepOutcome(reward, episodeEnded, isSuccess, CurrentScore);
    }
}
