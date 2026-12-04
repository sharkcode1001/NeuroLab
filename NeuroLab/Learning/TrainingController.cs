using System;
using System.Threading;
using System.Threading.Tasks;
using _103KNN.Neuromorphic.Core;
using NeuroLab.Games;
using NeuroLab.Integration;

namespace NeuroLab.Learning;

public sealed class TrainingConfig
{
    public float LearningRate { get; set; } = 0.008f;
    public float StdpRate { get; set; } = 0.002f;
    public int BatchSize { get; set; } = 32;
    public float ExplorationRate { get; set; } = 0.10f;
    public bool UseGuidedLearning { get; set; } = false;
    public float OracleWeight { get; set; } = 0.85f;
    public bool AnnealExploration { get; set; } = false;
    public float MinExploration { get; set; } = 0.02f;
}

/// <summary>
/// Orchestrates live step execution and fast headless batch episode training on 103KNN.
/// </summary>
public sealed class TrainingController
{
    private readonly Engine103KnnAdapter _adapter;
    private readonly ExperienceBuffer _buffer;
    private readonly EvaluationService _evaluation;
    private readonly Random _rng = new(42);

    // Independent 103KNN networks & replay buffers for the 2 rival cars in NeuroRacer
    private readonly Engine103KnnAdapter[] _racerRivalAdapters = { new(), new() };
    private readonly ExperienceBuffer[] _racerRivalBuffers = { new(2048), new(2048) };

    private double _episodeReward;
    private double _episodeLossSum;
    private int _episodeLossCount;
    private double _episodeLatencySum;
    private long _episodeSpikeSum;
    private int _episodeSteps;

    public TrainingConfig Config { get; } = new();
    public ExperienceBuffer Buffer => _buffer;
    public EvaluationService Evaluation => _evaluation;
    public bool IsTrainingEnabled { get; set; } = true;
    public double LastLoss { get; private set; }

    public TrainingController(
        Engine103KnnAdapter adapter,
        ExperienceBuffer buffer,
        EvaluationService evaluation)
    {
        _adapter = adapter;
        _buffer = buffer;
        _evaluation = evaluation;
    }

    public void InitializeRacerRivals(int inputDim, int[] hiddenLayers, int outputDim, CognitiveConfig config)
    {
        for (int i = 0; i < 2; i++)
        {
            _racerRivalAdapters[i].Initialize(inputDim, hiddenLayers, outputDim, config, seed: 207 + i * 104);
            _racerRivalBuffers[i].Clear();
        }
    }

    public void ResetEpisodeAccumulators()
    {
        _episodeReward = 0;
        _episodeLossSum = 0;
        _episodeLossCount = 0;
        _episodeLatencySum = 0;
        _episodeSpikeSum = 0;
        _episodeSteps = 0;
    }

    /// <summary>
    /// Runs a single step in the environment using 103KNN, records experience, and optionally trains.
    /// </summary>
    public (AdapterPrediction Prediction, StepOutcome Outcome, EpisodeMetric? CompletedEpisode) StepOnce(
        IGameEnvironment env,
        bool allowTraining)
    {
        float[] state = env.GetState();
        var pred = _adapter.Predict(state);

        int action = pred.SelectedAction;
        if (allowTraining && Config.ExplorationRate > 0f && _rng.NextDouble() < Config.ExplorationRate)
        {
            action = _rng.Next(env.OutputDim);
        }

        float[]? oracle = Config.UseGuidedLearning ? env.GetOracleTarget() : null;
        StepOutcome outcome;

        if (env is RacerEnvironment racer && _racerRivalAdapters[0].IsInitialized && _racerRivalAdapters[1].IsInitialized)
        {
            float[] state1 = racer.GetStateForCar(1);
            float[] state2 = racer.GetStateForCar(2);
            var pred1 = _racerRivalAdapters[0].Predict(state1);
            var pred2 = _racerRivalAdapters[1].Predict(state2);

            int act1 = pred1.SelectedAction;
            int act2 = pred2.SelectedAction;
            if (allowTraining && Config.ExplorationRate > 0f)
            {
                if (_rng.NextDouble() < Config.ExplorationRate) act1 = _rng.Next(env.OutputDim);
                if (_rng.NextDouble() < Config.ExplorationRate) act2 = _rng.Next(env.OutputDim);
            }

            float[]? oracle1 = Config.UseGuidedLearning ? racer.GetOracleTargetForCar(1) : null;
            float[]? oracle2 = Config.UseGuidedLearning ? racer.GetOracleTargetForCar(2) : null;

            outcome = racer.StepAll(action, act1, act2);

            if (allowTraining)
            {
                TrainRivalRacer(0, state1, pred1, act1, racer.Cars[1].LastReward, oracle1, env.OutputDim);
                TrainRivalRacer(1, state2, pred2, act2, racer.Cars[2].LastReward, oracle2, env.OutputDim);
            }
        }
        else
        {
            outcome = env.Step(action);
        }

        _episodeReward += outcome.Reward;
        _episodeLatencySum += pred.LatencyMs;
        _episodeSpikeSum += pred.Metrics.LifFiredCount;
        _episodeSteps++;

        if (allowTraining)
        {
            float[] target = RewardSystem.BuildTargetVector(
                env.OutputDim,
                pred.Outputs,
                action,
                outcome.Reward,
                oracle,
                Config.UseGuidedLearning ? Config.OracleWeight : 0f);

            float priority = 1.0f + Math.Abs(outcome.Reward) * 0.5f;
            _buffer.Add(state, action, outcome.Reward, target, priority);

            if (_buffer.Count >= Math.Min(16, Config.BatchSize))
            {
                var (inputs, targets) = _buffer.SampleBatch(Config.BatchSize, _rng);
                float loss = _adapter.TrainBatch(inputs, targets, Config.LearningRate, Config.StdpRate);
                LastLoss = loss;
                _episodeLossSum += loss;
                _episodeLossCount++;
            }
        }

        EpisodeMetric? completed = null;
        if (outcome.EpisodeEnded)
        {
            int nextEp = _evaluation.TotalEpisodes + 1;
            double avgLoss = _episodeLossCount > 0 ? _episodeLossSum / _episodeLossCount : LastLoss;
            double avgLat = _episodeSteps > 0 ? _episodeLatencySum / _episodeSteps : pred.LatencyMs;
            long avgSpikes = _episodeSteps > 0 ? _episodeSpikeSum / _episodeSteps : pred.Metrics.LifFiredCount;

            completed = new EpisodeMetric(
                nextEp,
                outcome.Score,
                _episodeReward,
                outcome.IsSuccess ? 100.0 : 0.0,
                avgLoss,
                avgLat,
                avgSpikes,
                outcome.IsSuccess);

            _evaluation.RecordEpisode(completed);

            if (Config.AnnealExploration && Config.ExplorationRate > Config.MinExploration)
            {
                Config.ExplorationRate = Math.Max(Config.MinExploration, Config.ExplorationRate * 0.992f);
            }

            ResetEpisodeAccumulators();
            env.Reset();
        }

        return (pred, outcome, completed);
    }

    private void TrainRivalRacer(
        int rivalIndex,
        float[] state,
        AdapterPrediction pred,
        int action,
        float reward,
        float[]? oracle,
        int outputDim)
    {
        float[] target = RewardSystem.BuildTargetVector(
            outputDim,
            pred.Outputs,
            action,
            reward,
            oracle,
            Config.UseGuidedLearning ? Config.OracleWeight : 0f);

        float priority = 1.0f + Math.Abs(reward) * 0.5f;
        var buf = _racerRivalBuffers[rivalIndex];
        buf.Add(state, action, reward, target, priority);

        if (buf.Count >= Math.Min(16, Config.BatchSize))
        {
            var (inputs, targets) = buf.SampleBatch(Config.BatchSize, _rng);
            _racerRivalAdapters[rivalIndex].TrainBatch(inputs, targets, Config.LearningRate, Config.StdpRate);
        }
    }

    /// <summary>
    /// Runs N complete episodes headlessly in a background task for rapid learning experiments.
    /// </summary>
    public async Task RunHeadlessEpisodesAsync(
        IGameEnvironment env,
        int episodeCount,
        bool train,
        IProgress<int>? progress = null,
        double? targetSuccessRate = null,
        CancellationToken ct = default)
    {
        await Task.Run(() =>
        {
            env.Reset();
            ResetEpisodeAccumulators();
            int completed = 0;
            int safetySteps = 0;

            while (completed < episodeCount && !ct.IsCancellationRequested)
            {
                var (_, outcome, _) = StepOnce(env, train);
                safetySteps++;

                if (outcome.EpisodeEnded)
                {
                    completed++;
                    safetySteps = 0;
                    if (completed % 5 == 0 || completed == episodeCount)
                        progress?.Report(completed);

                    if (targetSuccessRate.HasValue && completed >= 12 && _evaluation.RollingSuccessRate >= targetSuccessRate.Value)
                    {
                        progress?.Report(completed);
                        break;
                    }
                }
                else if (env is not SurvivalEnvironment && env is not EcosystemEnvironment && env is not ConquestEnvironment && env is not TowerEnvironment && env is not ArenaEnvironment && env is not BattleRoyaleEnvironment && env is not InfiltratorEnvironment && safetySteps > 1200)
                {
                    env.Reset();
                    ResetEpisodeAccumulators();
                    completed++;
                    safetySteps = 0;
                }
                else if ((env is SurvivalEnvironment || env is EcosystemEnvironment || env is ConquestEnvironment || env is TowerEnvironment || env is ArenaEnvironment || env is BattleRoyaleEnvironment || env is InfiltratorEnvironment) && safetySteps > 6000)
                {
                    // Only cap headless batch training if an agent survives 6000+ steps
                    env.Reset();
                    ResetEpisodeAccumulators();
                    completed++;
                    safetySteps = 0;
                }
            }
        }, ct);
    }
}
