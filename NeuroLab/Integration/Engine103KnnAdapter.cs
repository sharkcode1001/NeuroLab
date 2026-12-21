using System;
using System.Collections.Generic;
using System.Diagnostics;
using _103KNN.Neuromorphic.Core;
using _103KNN.Neuromorphic.Tasks;
using _103KNN.Neuromorphic.Training;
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
    public bool IsInitialized => _network != null;
    public int TrainingSteps => _trainingSteps;
    public NeuromorphicPackageKind ActivePackageKind { get; private set; } = NeuromorphicPackageKind.Core;
    public string ActiveNuGetPackageName => ActivePackageKind switch
    {
        NeuromorphicPackageKind.Tasks => "103KNN.Neuromorphic.Tasks",
        NeuromorphicPackageKind.Recurrent => "103KNN.Neuromorphic.Recurrent",
        NeuromorphicPackageKind.Convolutional => "103KNN.Neuromorphic.Convolutional",
        NeuromorphicPackageKind.Reservoir => "103KNN.Neuromorphic.Reservoir",
        _ => "103KNN.Neuromorphic.Core"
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
            if (packageKind == NeuromorphicPackageKind.Tasks)
            {
                int[]? hiddenSizes = layers.Count > 2 ? layers.GetRange(1, layers.Count - 2).ToArray() : null;
                _network = NeuromorphicTasks.CreateTabularClassifier(inputDim, outputDim, hiddenSizes);
                ActivePackageKind = NeuromorphicPackageKind.Tasks;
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
            if (_network == null)
                throw new InvalidOperationException("103KNN adapter is not initialized.");

            var sw = Stopwatch.StartNew();
            float[] outputs = _network.Predict(state, out var metrics);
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
            if (_network == null)
                throw new InvalidOperationException("103KNN adapter is not initialized.");

            if (inputs.Length == 0) return 0f;
            _trainingSteps++;
            var sw = Stopwatch.StartNew();
            float loss = _network.TrainStep(inputs, targets, learningRate, stdpRate);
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
                    Array.Empty<int>(),
                    Array.Empty<float[]>(),
                    null,
                    null,
                    0, 0, 0);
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
        lock (_sync)
        {
            if (_network == null)
                throw new InvalidOperationException("No initialized network.");
            return _network.PredictBatch(inputs);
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

    public void Dispose()
    {
        lock (_sync)
        {
            _network?.Dispose();
            _network = null;
        }
    }
}
