using System;

namespace NeuroLab.Learning;

/// <summary>
/// Converts environment rewards and optional teacher/oracle demonstrations into
/// supervised target vectors compatible with 103KNN's TrainStep (Surrogate-Gradient + STDP).
/// </summary>
public static class RewardSystem
{
    /// <summary>
    /// Builds a target activation vector in [0, 1] for 103KNN.
    /// When an oracle target is provided and guidedMode is active, blends reward feedback with the oracle target.
    /// Otherwise shapes targets purely from observed reward polarity.
    /// </summary>
    public static float[] BuildTargetVector(
        int actionCount,
        float[] currentOutputs,
        int actionTaken,
        float reward,
        float[]? oracleTarget = null,
        float oracleWeight = 0.85f)
    {
        var target = new float[actionCount];

        if (oracleTarget != null && oracleTarget.Length == actionCount && oracleWeight > 0f)
        {
            for (int i = 0; i < actionCount; i++)
            {
                float baseVal = currentOutputs.Length == actionCount ? Math.Clamp(currentOutputs[i], 0f, 1f) : 0.2f;
                target[i] = Math.Clamp(baseVal * (1f - oracleWeight) + oracleTarget[i] * oracleWeight, 0f, 1f);
            }
            return target;
        }

        // Reward-shaped target using discounted return G_t
        for (int i = 0; i < actionCount; i++)
        {
            float cur = currentOutputs.Length == actionCount ? Math.Clamp(currentOutputs[i], 0.05f, 0.95f) : 0.33f;
            if (reward > 0f)
            {
                float strength = Math.Clamp(0.55f + reward * 0.25f, 0.55f, 1.0f);
                target[i] = i == actionTaken ? strength : Math.Max(0.0f, cur * 0.35f);
            }
            else if (reward < -0.5f)
            {
                // Strong penalty (e.g. crash/miss): suppress taken action, gently nudge alternatives
                target[i] = i == actionTaken ? 0.0f : Math.Min(0.85f, cur + 0.15f);
            }
            else
            {
                target[i] = i == actionTaken ? Math.Max(0.0f, cur - 0.15f) : cur;
            }
        }

        return target;
    }

    /// <summary>
    /// Recomputes a 1-step Bellman TD target vector in [0, 1] from live network predictions,
    /// optionally blended with a decaying DAgger oracle target.
    /// </summary>
    public static float[] BuildTdTargetVector(
        int actionCount,
        float[] currentQ,
        int actionTaken,
        float reward,
        float maxNextQ,
        bool done,
        float gamma = 0.95f,
        float[]? oracleTarget = null,
        float oracleWeight = 0f)
    {
        var target = new float[actionCount];
        for (int i = 0; i < actionCount; i++)
            target[i] = i < currentQ.Length ? Math.Clamp(currentQ[i], 0f, 1f) : 0.5f;

        if (actionTaken >= 0 && actionTaken < actionCount)
        {
            float rScaled = Math.Clamp(reward * 0.08f, -0.8f, 0.8f);
            float future = done ? 0f : gamma * (Math.Clamp(maxNextQ, 0f, 1f) - 0.5f);
            target[actionTaken] = Math.Clamp(0.5f + rScaled + future, 0f, 1f);
        }

        if (oracleTarget != null && oracleTarget.Length == actionCount && oracleWeight > 0f)
        {
            float w = Math.Clamp(oracleWeight, 0f, 1f);
            for (int i = 0; i < actionCount; i++)
                target[i] = Math.Clamp(target[i] * (1f - w) + oracleTarget[i] * w, 0f, 1f);
        }

        return target;
    }
}
