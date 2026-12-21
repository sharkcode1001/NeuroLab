using System;
using System.Collections.Generic;
using System.Diagnostics;
using _103KNN.Neuromorphic.Core;
using _103KNN.Neuromorphic.Tasks;
using _103KNN.Neuromorphic.Training;
using _103KNN.Temporal;
using NeuroLab.Games;

namespace NeuroLab.Integration;

public sealed record AdapterPrediction(
    float[] Outputs,
    int SelectedAction,
    NeuromorphicInferenceMetrics Metrics,
    double LatencyMs);

public sealed record NetworkVisualSnapshot(
    int[] LayerSizes,
    float[][] LayerWeights,
    float[]? LastInput,
    float[]? LastOutput,
    long LifFiredCount,
    long PropagatedEventCount,
    long SynapticOpsCount);

/// <summary>
/// Isolates the 103KNN.Neuromorphic SNN engine from the game environments.
/// Exposes forward inference, supervised + STDP batch training, live metrics, and persistence.
/// </summary>
public sealed class Engine103KnnAdapter : IDisposable
{
    private readonly object _sync = new();
    private NeuromorphicFeedforwardNetwork? _network;
    private NeuromorphicEventNetwork? _eventNetwork;
    private TemporalMultiTauNetwork? _temporalNetwork;
    private int[] _topology = Array.Empty<int>();
    private float[]? _lastInput;
    private float[]? _lastOutput;
    private NeuromorphicInferenceMetrics _lastMetrics;
    private int _trainingSteps;
    private long _accumulatedEngineTicks;
    private double _lastPredictMs;
    private double _lastTrainMs;

    public int InputDim => _topology.Length > 0 ? _topology[0] : 0;
    public int OutputDim => _topology.Length > 0 ? _topology[^1] : 0;
    public IReadOnlyList<int> Topology => _topology;
    public string TopologySummary => _topology.Length > 0 ? string.Join(" → ", _topology) : "—";
    public int TotalNeurons { get; private set; }
    public int TotalSynapses { get; private set; }
    public double NetworkMemoryKb { get; private set; }
    public double LastPredictMs => _lastPredictMs;
    public double LastTrainMs => _lastTrainMs;
    public NeuromorphicInferenceMetrics LastMetrics => _lastMetrics;
    public bool IsInitialized => _network != null || _eventNetwork != null || _temporalNetwork != null;
    public bool SupportsFrozenFeedforwardEvaluator => _network != null;
    public int TrainingSteps => _trainingSteps;
    public NeuromorphicPackageKind ActivePackageKind { get; private set; } = NeuromorphicPackageKind.Core;
    public string ActiveNuGetPackageName => ActivePackageKind switch
    {
        NeuromorphicPackageKind.Tasks => "103KNN.Neuromorphic.Tasks",
        NeuromorphicPackageKind.Recurrent => "103KNN.Neuromorphic.Recurrent",
        NeuromorphicPackageKind.Convolutional => "103KNN.Neuromorphic.Convolutional",
        NeuromorphicPackageKind.Reservoir => "103KNN.Neuromorphic.Reservoir",
        NeuromorphicPackageKind.EventCore => "103KNN.Neuromorphic.Core (Event + Mini-Batch)",
        NeuromorphicPackageKind.Temporal => "103KNN.Temporal (K=3 Multi-Tau)",
        _ => "103KNN.Neuromorphic.Core (Feedforward)"
    };

    public double ConsumeEngineTimeMs()
    {
        long ticks = Interlocked.Exchange(ref _accumulatedEngineTicks, 0);
        return ticks * 1000.0 / Stopwatch.Frequency;
    }

    public void Initialize(
        int inputDim,
        IReadOnlyList<int> hiddenLayers,
        int outputDim,
        CognitiveConfig? config = null,
        int seed = 103,
        NeuromorphicPackageKind packageKind = NeuromorphicPackageKind.Core)
    {
        if (inputDim <= 0) throw new ArgumentOutOfRangeException(nameof(inputDim));
        if (outputDim <= 0) throw new ArgumentOutOfRangeException(nameof(outputDim));

        var layers = new List<int> { inputDim };
        if (hiddenLayers != null)
        {
            foreach (int h in hiddenLayers)
            {
                if (h > 0) layers.Add(h);
            }
        }
        layers.Add(outputDim);

        var maps = new List<NeuromorphicLayerMap>();
        int neurons = inputDim;
        int synapses = 0;
        for (int i = 0; i < layers.Count - 1; i++)
        {
            maps.Add(new NeuromorphicLayerMap(layers[i], layers[i + 1]));
            neurons += layers[i + 1];
            synapses += layers[i] * layers[i + 1] + layers[i + 1]; // weights + biases
        }

        var cfg = config ?? new CognitiveConfig
        {
            BaseThreshold = 0.25f,
            MembraneDecay = 0.90f,
            LateralInhibitionFactor = 0.05f,
            ThresholdAdaptationRate = 0.02f,
            TimeWindow = 1.0f,
            ExecutionMode = NeuromorphicExecutionMode.Hybrid,
            EncodingMode = TimeToFirstSpikeMode.GlobalScale,
            GlobalEncodingScale = 1.0f
        };

        lock (_sync)
        {
            _network?.Dispose();
            _network = null;
            _eventNetwork?.Dispose();
            _eventNetwork = null;
            _temporalNetwork = null;

            if (packageKind == NeuromorphicPackageKind.Tasks)
            {
                int[]? hiddenSizes = layers.Count > 2 ? layers.GetRange(1, layers.Count - 2).ToArray() : null;
                _network = NeuromorphicTasks.CreateTabularClassifier(inputDim, outputDim, hiddenSizes);
                ActivePackageKind = NeuromorphicPackageKind.Tasks;
            }
            else if (packageKind == NeuromorphicPackageKind.EventCore)
            {
                var evCfg = new CognitiveConfig
                {
                    BaseThreshold = 0.08f,
                    MembraneDecay = 0.90f,
                    ThresholdAdaptationRate = 0.01f,
                    TimeWindow = 1.0f,
                    ExecutionMode = NeuromorphicExecutionMode.Hybrid
                };
                _eventNetwork = new NeuromorphicEventNetwork(maps, evCfg, refractoryPeriod: 0.002f, seed: seed)
                {
                    MaxHiddenEventsPerStep = Math.Max(32, layers.Count > 2 ? layers[1] : 32)
                };
                ActivePackageKind = NeuromorphicPackageKind.EventCore;
            }
            else if (packageKind == NeuromorphicPackageKind.Temporal)
            {
                int hid = layers.Count > 2 ? layers[1] : 32;
                _temporalNetwork = new TemporalMultiTauNetwork(
                    inputDim, hid, outputDim,
                    TemporalMultiTauNetwork.DefaultLambdasK3,
                    baseThreshold: 0.08f,
                    thresholdAdaptationRate: 0.01f,
                    refractoryPeriod: 0.002f,
                    seed: seed);
                ActivePackageKind = NeuromorphicPackageKind.Temporal;
            }
            else
            {
                _network = new NeuromorphicFeedforwardNetwork(maps, cfg, seed);
                ActivePackageKind = NeuromorphicPackageKind.Core;
            }
            _topology = layers.ToArray();
            TotalNeurons = neurons;
            TotalSynapses = synapses;
            // Weights + AdamM + AdamV (3x float) + Biases + BiasM + BiasV (3x float)
            NetworkMemoryKb = (synapses * 3.0 * sizeof(float)) / 1024.0;
            _trainingSteps = 0;
            _lastPredictMs = 0;
            _lastTrainMs = 0;
            Interlocked.Exchange(ref _accumulatedEngineTicks, 0);
            _lastInput = null;
            _lastOutput = null;
            _lastMetrics = default;
        }
    }

    public AdapterPrediction Predict(float[] state)
    {
        ArgumentNullException.ThrowIfNull(state);

        lock (_sync)
        {
            if (!IsInitialized)
                throw new InvalidOperationException("103KNN adapter is not initialized.");

            var sw = Stopwatch.StartNew();
            float[] outputs;
            NeuromorphicInferenceMetrics metrics;

            if (_eventNetwork != null)
            {
                var evs = EncodeStateAsEvents(state);
                outputs = new float[OutputDim];
                _eventNetwork.ResetState();
                _eventNetwork.PredictEvents(evs, outputs, out var em);
                metrics = new NeuromorphicInferenceMetrics(em.HiddenEventsEmitted, em.EventsProcessed + em.HiddenEventsEmitted, em.SynapticOps);
            }
            else if (_temporalNetwork != null)
            {
                var evs = EncodeStateAsEvents(state);
                outputs = new float[OutputDim];
                _temporalNetwork.ResetState();
                _temporalNetwork.PredictEvents(evs, outputs, out var em);
                metrics = new NeuromorphicInferenceMetrics(em.HiddenEventsEmitted, em.EventsProcessed + em.HiddenEventsEmitted, em.SynapticOps);
            }
            else
            {
                outputs = _network!.Predict(state, out metrics);
            }
            sw.Stop();
            Interlocked.Add(ref _accumulatedEngineTicks, sw.ElapsedTicks);
            _lastPredictMs = sw.Elapsed.TotalMilliseconds;

            int bestIdx = 0;
            float bestVal = outputs.Length > 0 ? outputs[0] : 0f;
            for (int i = 1; i < outputs.Length; i++)
            {
                if (outputs[i] > bestVal)
                {
                    bestVal = outputs[i];
                    bestIdx = i;
                }
            }

            _lastInput = (float[])state.Clone();
            _lastOutput = (float[])outputs.Clone();
            _lastMetrics = metrics;

            return new AdapterPrediction(outputs, bestIdx, metrics, sw.Elapsed.TotalMilliseconds);
        }
    }

    public float TrainBatch(float[][] inputs, float[][] targets, float learningRate = 0.006f, float stdpRate = 0.002f)
    {
        lock (_sync)
        {
            if (!IsInitialized)
                throw new InvalidOperationException("103KNN adapter is not initialized.");

            if (inputs.Length == 0) return 0f;
            _trainingSteps++;
            var sw = Stopwatch.StartNew();
            float loss;
            if (_eventNetwork != null)
            {
                float sum = 0f;
                float lr = MathF.Max(learningRate, 0.005f);
                for (int i = 0; i < inputs.Length; i++)
                    sum += _eventNetwork.TrainEvents(EncodeStateAsEvents(inputs[i]), targets[i], lr, resetState: true);
                loss = sum / inputs.Length;
            }
            else if (_temporalNetwork != null)
            {
                float sum = 0f;
                int trained = 0;
                float lr = MathF.Max(learningRate, 0.003f);
                for (int i = 0; i < inputs.Length; i++)
                {
                    var tgt = targets[i];
                    float maxV = float.NegativeInfinity, minV = float.PositiveInfinity;
                    int bestIdx = 0;
                    for (int c = 0; c < tgt.Length; c++)
                    {
                        float tv = tgt[c];
                        if (tv > maxV) { maxV = tv; bestIdx = c; }
                        if (tv < minV) minV = tv;
                    }
                    // Skip flat/ambiguous Q-value targets so cross-entropy doesn't collapse to a single default action
                    if (maxV - minV < 0.05f) continue;
                    sum += _temporalNetwork.TrainEventsCrossEntropy(EncodeStateAsEvents(inputs[i]), bestIdx, lr, resetState: true);
                    trained++;
                }
                loss = trained > 0 ? sum / trained : 0f;
            }
            else
            {
                loss = _network!.TrainStep(inputs, targets, learningRate, stdpRate);
            }
            sw.Stop();
            Interlocked.Add(ref _accumulatedEngineTicks, sw.ElapsedTicks);
            _lastTrainMs = sw.Elapsed.TotalMilliseconds;
            return loss;
        }
    }

    public NetworkVisualSnapshot GetVisualSnapshot()
    {
        lock (_sync)
        {
            if (_network == null)
            {
                return new NetworkVisualSnapshot(
                    (int[])_topology.Clone(),
                    Array.Empty<float[]>(),
                    _lastInput != null ? (float[])_lastInput.Clone() : null,
                    _lastOutput != null ? (float[])_lastOutput.Clone() : null,
                    _lastMetrics.LifFiredCount,
                    _lastMetrics.PropagatedEventCount,
                    _lastMetrics.SynapticOpsCount);
            }

            var layerWeights = new float[_network.Layers.Count][];
            for (int i = 0; i < _network.Layers.Count; i++)
            {
                layerWeights[i] = (float[])_network.Layers[i].Weights.Clone();
            }

            return new NetworkVisualSnapshot(
                (int[])_topology.Clone(),
                layerWeights,
                _lastInput != null ? (float[])_lastInput.Clone() : null,
                _lastOutput != null ? (float[])_lastOutput.Clone() : null,
                _lastMetrics.LifFiredCount,
                _lastMetrics.PropagatedEventCount,
                _lastMetrics.SynapticOpsCount);
        }
    }

    public void SaveModel(string baseFilePath)
    {
        lock (_sync)
        {
            if (_network == null)
                throw new InvalidOperationException("No initialized network to save.");
            if (baseFilePath.EndsWith(".103k", StringComparison.OrdinalIgnoreCase))
                NeuromorphicModelPersistence.SaveBinaryCheckpoint(_network, baseFilePath);
            else
                NeuromorphicModelPersistence.SaveCheckpoint(_network, baseFilePath);
        }
    }

    public float[][] PredictBatch(float[][] inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        lock (_sync)
        {
            if (!IsInitialized)
                throw new InvalidOperationException("No initialized network.");

            if (_eventNetwork != null)
            {
                var results = new float[inputs.Length][];
                for (int i = 0; i < inputs.Length; i++)
                {
                    var outBuf = new float[OutputDim];
                    _eventNetwork.ResetState();
                    _eventNetwork.PredictEvents(EncodeStateAsEvents(inputs[i]), outBuf, out _);
                    results[i] = outBuf;
                }
                return results;
            }
            if (_temporalNetwork != null)
            {
                var results = new float[inputs.Length][];
                for (int i = 0; i < inputs.Length; i++)
                {
                    var outBuf = new float[OutputDim];
                    _temporalNetwork.ResetState();
                    _temporalNetwork.PredictEvents(EncodeStateAsEvents(inputs[i]), outBuf, out _);
                    results[i] = outBuf;
                }
                return results;
            }
            return _network!.PredictBatch(inputs);
        }
    }

    public FrozenNeuromorphicNetwork CreateFrozenEvaluator()
    {
        lock (_sync)
        {
            if (_network == null)
                throw new InvalidOperationException("No initialized network.");
            return _network.Freeze();
        }
    }

    public byte[] CaptureCheckpointBytes()
    {
        string tempPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"neurolab_best_{Guid.NewGuid():N}.103k");
        try
        {
            lock (_sync)
            {
                if (_network == null)
                    throw new InvalidOperationException("No initialized network.");
                NeuromorphicModelPersistence.SaveBinaryCheckpoint(_network, tempPath);
            }
            return System.IO.File.ReadAllBytes(tempPath);
        }
        finally
        {
            if (System.IO.File.Exists(tempPath))
                System.IO.File.Delete(tempPath);
        }
    }

    public void RestoreCheckpointBytes(byte[] checkpointBytes)
    {
        ArgumentNullException.ThrowIfNull(checkpointBytes);
        string tempPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"neurolab_restore_{Guid.NewGuid():N}.103k");
        try
        {
            System.IO.File.WriteAllBytes(tempPath, checkpointBytes);
            var loaded = NeuromorphicModelPersistence.LoadBinary(tempPath);
            lock (_sync)
            {
                if (_network != null &&
                    (loaded.Layers.Count == 0 ||
                     loaded.Layers[0].InputDim != InputDim ||
                     loaded.Layers[^1].OutputDim != OutputDim))
                {
                    loaded.Dispose();
                    return;
                }
                _network?.Dispose();
                _network = loaded;
            }
        }
        finally
        {
            if (System.IO.File.Exists(tempPath))
                System.IO.File.Delete(tempPath);
        }
    }

    public void LoadModel(string baseFilePath, int? expectedInputDim = null, int? expectedOutputDim = null)
    {
        var loaded = baseFilePath.EndsWith(".103k", StringComparison.OrdinalIgnoreCase)
            ? NeuromorphicModelPersistence.LoadBinary(baseFilePath)
            : NeuromorphicModelPersistence.Load(baseFilePath);
        var topo = new List<int>();
        int neurons = 0;
        int synapses = 0;
        if (loaded.Layers.Count > 0)
        {
            topo.Add(loaded.Layers[0].InputDim);
            neurons = loaded.Layers[0].InputDim;
            foreach (var layer in loaded.Layers)
            {
                topo.Add(layer.OutputDim);
                neurons += layer.OutputDim;
                synapses += layer.InputDim * layer.OutputDim + layer.OutputDim;
            }
        }

        int loadedIn = topo.Count > 0 ? topo[0] : 0;
        int loadedOut = topo.Count > 0 ? topo[^1] : 0;
        if ((expectedInputDim.HasValue && loadedIn != expectedInputDim.Value) ||
            (expectedOutputDim.HasValue && loadedOut != expectedOutputDim.Value))
        {
            loaded.Dispose();
            throw new InvalidOperationException(
                $"Model topology mismatch: expected {expectedInputDim}→{expectedOutputDim}, got {loadedIn}→{loadedOut}.");
        }

        lock (_sync)
        {
            _network?.Dispose();
            _network = loaded;
            _topology = topo.ToArray();
            TotalNeurons = neurons;
            TotalSynapses = synapses;
            NetworkMemoryKb = (synapses * 3.0 * sizeof(float)) / 1024.0;
            _lastInput = null;
            _lastOutput = null;
            _lastMetrics = default;
        }
    }

    public void ClearLastActivity()
    {
        lock (_sync)
        {
            _lastInput = null;
            _lastOutput = null;
            _lastMetrics = default;
            _lastPredictMs = 0;
        }
    }

    private static GradedEvent[] EncodeStateAsEvents(float[] state)
    {
        // Center [0, 1] game sensors around 0.5 -> [-1, +1] bipolar graded events (removes DC bias!)
        var list = new List<GradedEvent>(state.Length);
        for (int i = 0; i < state.Length; i++)
        {
            float centered = (state[i] - 0.5f) * 2.0f;
            if (MathF.Abs(centered) < 0.01f) continue;
            list.Add(new GradedEvent(i, i * 0.005f, MathF.Abs(centered), (sbyte)(centered >= 0f ? 1 : -1)));
        }
        return list.Count == 0 ? Array.Empty<GradedEvent>() : list.ToArray();
    }

    private static int ArgMax(float[] values)
    {
        int best = 0;
        for (int i = 1; i < values.Length; i++)
            if (values[i] > values[best]) best = i;
        return best;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _network?.Dispose();
            _network = null;
            _eventNetwork?.Dispose();
            _eventNetwork = null;
            _temporalNetwork = null;
        }
    }
}
