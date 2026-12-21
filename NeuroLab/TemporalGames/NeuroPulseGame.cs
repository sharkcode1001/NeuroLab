using System;
using System.Collections.Generic;
using System.Diagnostics;
using _103KNN.Neuromorphic.Core;
using _103KNN.Temporal;

namespace NeuroLab.TemporalGames;

public sealed record TemporalRoundResult(
    int GameClass,
    int PredictedK3,
    int PredictedK1,
    float[] ProbsK3,
    float[] ProbsK1,
    GradedEvent[] Events,
    bool Shuffled,
    bool IsSilence,
    double LatencyUsK3,
    double SilenceLatencyUsK3,
    long SynOpsK3,
    int HiddenEventsK3,
    float LossK3);

/// <summary>
/// Common contract for native 103KNN.Temporal event-sequence games.
/// Every active round emits the exact same channel counts and total duration across classes,
/// so counting events or measuring total duration cannot solve the game — only order and gaps work.
/// </summary>
public interface ITemporalSequenceGame
{
    string Id { get; }
    string TitleEn { get; }
    string TitleEs { get; }
    string DescriptionEn { get; }
    string DescriptionEs { get; }
    int InputDim { get; }
    int OutputDim { get; }
    float DurationSeconds { get; }
    string[] ChannelLabels { get; }
    string[] ClassLabelsEn { get; }
    string[] ClassLabelsEs { get; }
    int ParametersK3 { get; }
    int ParametersK1 { get; }
    int StateFloatsK3 { get; }
    int StateFloatsK1 { get; }

    int RoundsTrained { get; }
    int CurrentStreak { get; }
    int BestStreak { get; }
    double RollingAccuracyK3 { get; }
    double RollingAccuracyK1 { get; }
    double LastSilenceLatencyUs { get; }
    long LastSilenceSynOps { get; }
    double LastBurstLatencyUs { get; }
    long LastBurstSynOps { get; }

    void ResetNetworks(int seed = 103);
    TemporalRoundResult StepRound(bool train, bool shuffleTimes, bool simulateSilence = false, float learningRate = 0.004f);
    void TrainBatch(int rounds, float learningRate = 0.004f);
    (double AccuracyK3, double AccuracyK1, double ShuffledAccuracyK3, double SilenceUs, long SilenceSynOps) Evaluate(int rounds = 200);
}

internal static class TemporalGameHelpers
{
    public static float[] Softmax(ReadOnlySpan<float> logits)
    {
        float max = float.NegativeInfinity;
        for (int i = 0; i < logits.Length; i++)
            if (logits[i] > max) max = logits[i];
        var probs = new float[logits.Length];
        float sum = 0f;
        for (int i = 0; i < logits.Length; i++)
        {
            float e = MathF.Exp(Math.Clamp(logits[i] - max, -20f, 20f));
            probs[i] = e;
            sum += e;
        }
        float inv = 1.0f / MathF.Max(sum, 1e-12f);
        for (int i = 0; i < probs.Length; i++) probs[i] *= inv;
        return probs;
    }

    public static int ArgMax(ReadOnlySpan<float> values)
    {
        int best = 0;
        float bestV = values[0];
        for (int i = 1; i < values.Length; i++)
        {
            if (values[i] > bestV)
            {
                bestV = values[i];
                best = i;
            }
        }
        return best;
    }

    public static GradedEvent[] ShuffleEventTimestamps(ReadOnlySpan<GradedEvent> source, Random rng)
    {
        var copy = source.ToArray();
        var times = new float[copy.Length];
        for (int i = 0; i < copy.Length; i++) times[i] = copy[i].Timestamp;
        for (int i = times.Length - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (times[i], times[j]) = (times[j], times[i]);
        }
        for (int i = 0; i < copy.Length; i++)
            copy[i] = new GradedEvent(copy[i].Source, times[i], copy[i].Amplitude, copy[i].Polarity);
        Array.Sort(copy, (a, b) => a.Timestamp.CompareTo(b.Timestamp));
        return copy;
    }

    public static double RollingRate(Queue<bool> window)
    {
        if (window.Count == 0) return 0.0;
        int ok = 0;
        foreach (bool b in window) if (b) ok++;
        return ok / (double)window.Count;
    }

    public static void PushWindow(Queue<bool> window, bool correct, int maxLen = 60)
    {
        window.Enqueue(correct);
        while (window.Count > maxLen) window.Dequeue();
    }
}

/// <summary>
/// NeuroPulse: rhythm & sequence lock defuser.
/// Every round fires all 5 channels once across the same 0.50 s window.
/// Classes differ ONLY in pulse order (A->B->C vs C->B->A) and temporal position (early vs late).
/// </summary>
public sealed class NeuroPulseGame : ITemporalSequenceGame
{
    private const int WindowSize = 60;
    private readonly Random _rng;
    private readonly Queue<bool> _winK3 = new();
    private readonly Queue<bool> _winK1 = new();
    private readonly float[] _logitsK3 = new float[4];
    private readonly float[] _logitsK1 = new float[4];
    private TemporalMultiTauNetwork _netK3 = null!;
    private TemporalMultiTauNetwork _netK1 = null!;

    public string Id => "pulse";
    public string TitleEn => "NeuroPulse — Sequence Lock";
    public string TitleEs => "NeuroPulse — Cerradura de Pulsos";
    public string DescriptionEn => "All 5 channels fire once per 0.50 s round. Only arrival order (A→B→C vs C→B→A) and timing (early vs late) identify the lock code.";
    public string DescriptionEs => "Los 5 canales disparan una vez en cada ronda de 0,50 s. Solo el orden (A→B→C vs C→B→A) y el tiempo (temprano vs tardío) revelan la clave.";
    public int InputDim => 5;
    public int OutputDim => 4;
    public float DurationSeconds => 0.50f;
    public string[] ChannelLabels { get; } = { "SYNC", "A", "B", "C", "END" };
    public string[] ClassLabelsEn { get; } = { "EARLY A→B→C", "LATE A→B→C", "EARLY C→B→A", "LATE C→B→A" };
    public string[] ClassLabelsEs { get; } = { "TEMP A→B→C", "TARD A→B→C", "TEMP C→B→A", "TARD C→B→A" };
    public int ParametersK3 => _netK3.ParameterCount;
    public int ParametersK1 => _netK1.ParameterCount;
    public int StateFloatsK3 => _netK3.HiddenStateFloats;
    public int StateFloatsK1 => _netK1.HiddenStateFloats;

    public int RoundsTrained { get; private set; }
    public int CurrentStreak { get; private set; }
    public int BestStreak { get; private set; }
    public double RollingAccuracyK3 => TemporalGameHelpers.RollingRate(_winK3);
    public double RollingAccuracyK1 => TemporalGameHelpers.RollingRate(_winK1);
    public double LastSilenceLatencyUs { get; private set; }
    public long LastSilenceSynOps { get; private set; }
    public double LastBurstLatencyUs { get; private set; }
    public long LastBurstSynOps { get; private set; }

    public NeuroPulseGame(int seed = 103)
    {
        _rng = new Random(seed);
        ResetNetworks(seed);
    }

    public void ResetNetworks(int seed = 103)
    {
        _netK3 = new TemporalMultiTauNetwork(
            inputDim: InputDim,
            hiddenDim: 64,
            outputDim: OutputDim,
            lambdas: TemporalMultiTauNetwork.DefaultLambdasK3,
            baseThreshold: 0.25f,
            thresholdAdaptationRate: 0.05f,
            refractoryPeriod: 0.01f,
            seed: seed)
        { MaxHiddenEventsPerStep = 64 };

        _netK1 = new TemporalMultiTauNetwork(
            inputDim: InputDim,
            hiddenDim: 64,
            outputDim: OutputDim,
            lambdas: new[] { 4.0f },
            baseThreshold: 0.25f,
            thresholdAdaptationRate: 0.05f,
            refractoryPeriod: 0.01f,
            seed: seed)
        { MaxHiddenEventsPerStep = 64 };

        RoundsTrained = 0;
        CurrentStreak = 0;
        BestStreak = 0;
        _winK3.Clear();
        _winK1.Clear();
    }

    public (int Label, GradedEvent[] Events) GenerateRound(Random rng, int? forcedClass = null)
    {
        int cls = forcedClass ?? rng.Next(4);
        bool late = cls is 1 or 3;
        bool reverse = cls is 2 or 3;

        float t0 = late ? 0.31f : 0.05f;
        float gap = 0.05f;
        float Jitter() => (float)((rng.NextDouble() * 2.0 - 1.0) * 0.009);
        float Amp() => 0.90f + (float)(rng.NextDouble() * 0.20);

        float t1 = Math.Clamp(t0 + Jitter(), 0.02f, 0.46f);
        float t2 = Math.Clamp(t0 + gap + Jitter(), 0.03f, 0.47f);
        float t3 = Math.Clamp(t0 + 2f * gap + Jitter(), 0.04f, 0.48f);

        int c1 = reverse ? 3 : 1;
        int c2 = 2;
        int c3 = reverse ? 1 : 3;

        var events = new GradedEvent[]
        {
            new(0, 0.00f, Amp(), 1),
            new(c1, t1, Amp(), 1),
            new(c2, t2, Amp(), 1),
            new(c3, t3, Amp(), 1),
            new(4, DurationSeconds, Amp(), 1)
        };
        Array.Sort(events, (a, b) => a.Timestamp.CompareTo(b.Timestamp));
        return (cls, events);
    }

    public TemporalRoundResult StepRound(bool train, bool shuffleTimes, bool simulateSilence = false, float learningRate = 0.004f)
    {
        // Measure true lazy silence pass on empty event span
        long tSil0 = Stopwatch.GetTimestamp();
        _netK3.PredictEvents(ReadOnlySpan<GradedEvent>.Empty, _logitsK3, out var silMetrics);
        double silenceUs = (Stopwatch.GetTimestamp() - tSil0) * 1_000_000.0 / Stopwatch.Frequency;
        LastSilenceLatencyUs = silenceUs;
        LastSilenceSynOps = silMetrics.SynapticOps;

        if (simulateSilence)
        {
            var emptyProbs = TemporalGameHelpers.Softmax(_logitsK3);
            return new TemporalRoundResult(0, -1, -1, emptyProbs, emptyProbs, Array.Empty<GradedEvent>(), false, true, 0, silenceUs, 0, 0, 0f);
        }

        var (cls, rawEvents) = GenerateRound(_rng);
        var evalEvents = shuffleTimes ? TemporalGameHelpers.ShuffleEventTimestamps(rawEvents, _rng) : rawEvents;

        _netK3.ResetState();
        long t0 = Stopwatch.GetTimestamp();
        _netK3.PredictEvents(evalEvents, _logitsK3, out var m3);
        double burstUs = (Stopwatch.GetTimestamp() - t0) * 1_000_000.0 / Stopwatch.Frequency;
        LastBurstLatencyUs = burstUs;
        LastBurstSynOps = m3.SynapticOps;

        _netK1.ResetState();
        _netK1.PredictEvents(evalEvents, _logitsK1, out _);

        int pred3 = TemporalGameHelpers.ArgMax(_logitsK3);
        int pred1 = TemporalGameHelpers.ArgMax(_logitsK1);
        var probs3 = TemporalGameHelpers.Softmax(_logitsK3);
        var probs1 = TemporalGameHelpers.Softmax(_logitsK1);

        bool ok3 = pred3 == cls;
        bool ok1 = pred1 == cls;
        TemporalGameHelpers.PushWindow(_winK3, ok3, WindowSize);
        TemporalGameHelpers.PushWindow(_winK1, ok1, WindowSize);
        if (ok3)
        {
            CurrentStreak++;
            if (CurrentStreak > BestStreak) BestStreak = CurrentStreak;
        }
        else
        {
            CurrentStreak = 0;
        }

        float loss3 = 0f;
        if (train && !shuffleTimes)
        {
            loss3 = _netK3.TrainEventsCrossEntropy(rawEvents, cls, learningRate, resetState: true);
            _netK1.TrainEventsCrossEntropy(rawEvents, cls, learningRate, resetState: true);
            RoundsTrained++;
        }

        return new TemporalRoundResult(cls, pred3, pred1, probs3, probs1, evalEvents, shuffleTimes, false, burstUs, silenceUs, m3.SynapticOps, (int)m3.HiddenEventsEmitted, loss3);
    }

    public void TrainBatch(int rounds, float learningRate = 0.003f)
    {
        for (int i = 0; i < rounds; i++)
        {
            float frac = i / (float)Math.Max(rounds, 1);
            float lr = learningRate * (1.0f - 0.75f * frac);
            var (cls, events) = GenerateRound(_rng);
            _netK3.TrainEventsCrossEntropy(events, cls, lr, resetState: true);
            _netK1.TrainEventsCrossEntropy(events, cls, lr, resetState: true);
            RoundsTrained++;
        }
    }

    public (double AccuracyK3, double AccuracyK1, double ShuffledAccuracyK3, double SilenceUs, long SilenceSynOps) Evaluate(int rounds = 200)
    {
        var evalRng = new Random(9973);
        int ok3 = 0, ok1 = 0, okShuf = 0;
        var l3 = new float[OutputDim];
        var l1 = new float[OutputDim];

        long ts0 = Stopwatch.GetTimestamp();
        _netK3.PredictEvents(ReadOnlySpan<GradedEvent>.Empty, l3, out var silM);
        double silUs = (Stopwatch.GetTimestamp() - ts0) * 1_000_000.0 / Stopwatch.Frequency;

        for (int i = 0; i < rounds; i++)
        {
            var (cls, events) = GenerateRound(evalRng, i % OutputDim);
            _netK3.ResetState();
            _netK3.PredictEvents(events, l3, out _);
            if (TemporalGameHelpers.ArgMax(l3) == cls) ok3++;

            _netK1.ResetState();
            _netK1.PredictEvents(events, l1, out _);
            if (TemporalGameHelpers.ArgMax(l1) == cls) ok1++;

            var shuf = TemporalGameHelpers.ShuffleEventTimestamps(events, evalRng);
            _netK3.ResetState();
            _netK3.PredictEvents(shuf, l3, out _);
            if (TemporalGameHelpers.ArgMax(l3) == cls) okShuf++;
        }

        return (ok3 / (double)rounds, ok1 / (double)rounds, okShuf / (double)rounds, silUs, silM.SynapticOps);
    }
}
