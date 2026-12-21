using System;
using System.Collections.Generic;
using System.Diagnostics;
using _103KNN.Neuromorphic.Core;
using _103KNN.Temporal;

namespace NeuroLab.TemporalGames;

/// <summary>
/// NeuroSonar: directional echo-localization radar with true lazy silence intervals.
/// Every ping return fires all 6 channels once over the exact same 0.60 s window.
/// Classes differ ONLY in sweep direction (N→E→S→W vs W→S→E→N) and inter-echo gap progression
/// (shrinking = approaching, expanding = retreating).
/// </summary>
public sealed class NeuroSonarGame : ITemporalSequenceGame
{
    private const int WindowSize = 60;
    private readonly Random _rng;
    private readonly Queue<bool> _winK3 = new();
    private readonly Queue<bool> _winK1 = new();
    private readonly float[] _logitsK3 = new float[4];
    private readonly float[] _logitsK1 = new float[4];
    private TemporalMultiTauNetwork _netK3 = null!;
    private TemporalMultiTauNetwork _netK1 = null!;

    public string Id => "sonar";
    public string TitleEn => "NeuroSonar — Echo Radar";
    public string TitleEs => "NeuroSonar — Radar de Ecos";
    public string DescriptionEn => "6-channel sonar with real silence between pings. All 6 channels fire once per 0.60 s echo; only sweep direction and shrinking/expanding gaps classify the contact.";
    public string DescriptionEs => "Sonar de 6 canales con silencio real entre pings. Los 6 canales disparan una vez en cada eco de 0,60 s; solo el sentido del barrido y los huecos crecientes/decrecientes clasifican el contacto.";
    public int InputDim => 6;
    public int OutputDim => 4;
    public float DurationSeconds => 0.60f;
    public string[] ChannelLabels { get; } = { "PING", "N", "E", "S", "W", "RET" };
    public string[] ClassLabelsEn { get; } = { "APPROACH CW", "RETREAT CW", "APPROACH CCW", "RETREAT CCW" };
    public string[] ClassLabelsEs { get; } = { "ACERCA HOR", "ALEJA HOR", "ACERCA ANTI", "ALEJA ANTI" };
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

    public NeuroSonarGame(int seed = 207)
    {
        _rng = new Random(seed);
        ResetNetworks(seed);
    }

    public void ResetNetworks(int seed = 207)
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
        bool retreat = cls is 1 or 3;
        bool ccw = cls is 2 or 3;

        // Shrinking gaps (approaching): 0.20, 0.14, 0.08 -> times 0.04, 0.24, 0.38, 0.46
        // Expanding gaps (retreating):  0.08, 0.14, 0.20 -> times 0.04, 0.12, 0.26, 0.46
        float[] baseTimes = retreat
            ? new[] { 0.04f, 0.12f, 0.26f, 0.46f }
            : new[] { 0.04f, 0.24f, 0.38f, 0.46f };

        int[] dirOrder = ccw
            ? new[] { 4, 3, 2, 1 } // W -> S -> E -> N
            : new[] { 1, 2, 3, 4 }; // N -> E -> S -> W

        float Jitter() => (float)((rng.NextDouble() * 2.0 - 1.0) * 0.012);
        float Amp() => 0.88f + (float)(rng.NextDouble() * 0.24);

        var events = new GradedEvent[6];
        events[0] = new GradedEvent(0, 0.00f, Amp(), 1);
        for (int i = 0; i < 4; i++)
        {
            float t = Math.Clamp(baseTimes[i] + Jitter(), 0.02f, 0.56f);
            events[i + 1] = new GradedEvent(dirOrder[i], t, Amp(), 1);
        }
        events[5] = new GradedEvent(5, DurationSeconds, Amp(), 1);
        Array.Sort(events, (a, b) => a.Timestamp.CompareTo(b.Timestamp));
        return (cls, events);
    }

    public TemporalRoundResult StepRound(bool train, bool shuffleTimes, bool simulateSilence = false, float learningRate = 0.002f)
    {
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
        TemporalGameHelpers.PushWindow(_winK3, ok3, WindowSize);
        TemporalGameHelpers.PushWindow(_winK1, pred1 == cls, WindowSize);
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

    public void TrainBatch(int rounds, float learningRate = 0.002f)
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
        var evalRng = new Random(9941);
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
