using System;
using System.Collections.Generic;

namespace NeuroLab.Learning;

public sealed record ExperienceSample(
    float[] State,
    int ActionTaken,
    float Reward,
    float[] TargetOutput,
    float Priority,
    float[]? NextState = null,
    bool Done = false,
    float[]? OracleTarget = null);

/// <summary>
/// Bounded ring buffer storing state-action-target transitions for supervised/reward-weighted replay.
/// </summary>
public sealed class ExperienceBuffer
{
    private readonly ExperienceSample[] _buffer;
    private int _head;
    private int _count;
    private readonly object _sync = new();

    public int Capacity => _buffer.Length;
    public int Count
    {
        get { lock (_sync) return _count; }
    }

    public ExperienceBuffer(int capacity = 4096)
    {
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        _buffer = new ExperienceSample[capacity];
    }

    public void Add(
        float[] state,
        int actionTaken,
        float reward,
        float[] targetOutput,
        float priority = 1.0f,
        float[]? nextState = null,
        bool done = false,
        float[]? oracleTarget = null)
    {
        var sample = new ExperienceSample(
            (float[])state.Clone(),
            actionTaken,
            reward,
            (float[])targetOutput.Clone(),
            Math.Max(0.05f, priority),
            nextState != null ? (float[])nextState.Clone() : null,
            done,
            oracleTarget != null ? (float[])oracleTarget.Clone() : null);

        lock (_sync)
        {
            _buffer[_head] = sample;
            _head = (_head + 1) % _buffer.Length;
            if (_count < _buffer.Length) _count++;
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            Array.Clear(_buffer);
            _head = 0;
            _count = 0;
        }
    }

    public (float[][] Inputs, float[][] Targets) SampleBatch(int batchSize, Random rng)
    {
        lock (_sync)
        {
            if (_count == 0)
                return (Array.Empty<float[]>(), Array.Empty<float[]>());

            int n = Math.Min(batchSize, _count);
            var inputs = new float[n][];
            var targets = new float[n][];

            for (int i = 0; i < n; i++)
            {
                // Tournament selection biased toward higher priority samples
                int idxA = rng.Next(_count);
                int idxB = rng.Next(_count);
                var chosen = _buffer[idxA].Priority >= _buffer[idxB].Priority ? _buffer[idxA] : _buffer[idxB];
                inputs[i] = chosen.State;
                targets[i] = chosen.TargetOutput;
            }

            return (inputs, targets);
        }
    }

    public ExperienceSample[] SampleTransitions(int batchSize, Random rng)
    {
        lock (_sync)
        {
            if (_count == 0)
                return Array.Empty<ExperienceSample>();

            int n = Math.Min(batchSize, _count);
            var batch = new ExperienceSample[n];
            for (int i = 0; i < n; i++)
            {
                int idxA = rng.Next(_count);
                int idxB = rng.Next(_count);
                batch[i] = _buffer[idxA].Priority >= _buffer[idxB].Priority ? _buffer[idxA] : _buffer[idxB];
            }
            return batch;
        }
    }
}
