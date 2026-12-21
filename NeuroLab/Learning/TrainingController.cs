using System;
using System.Threading;
using System.Threading.Tasks;
using _103KNN.Neuromorphic.Core;
using _103KNN.Neuromorphic.Training;
using NeuroLab.Games;
using NeuroLab.Integration;

namespace NeuroLab.Learning;

public sealed class TrainingConfig
{
    public float LearningRate { get; set; } = 0.002f;
    public bool DecayLearningRate { get; set; } = true;
    public float LearningRateDecay { get; set; } = 0.996f;
    public float MinLearningRate { get; set; } = 0.0005f;
    public bool AutoRestoreBestModel { get; set; } = true;
    public float StdpRate { get; set; } = 0f;
    public int BatchSize { get; set; } = 32;
    public float ExplorationRate { get; set; } = 0.10f;
    public bool UseGuidedLearning { get; set; } = false;
    public float OracleWeight { get; set; } = 0.85f;
    public bool DecayOracleWeight { get; set; } = true;
    public float OracleWeightDecay { get; set; } = 0.985f;
    public float MinOracleWeight { get; set; } = 0f;
    public bool UseTemporalDifference { get; set; } = true;
    public float Gamma { get; set; } = 0.95f;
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

    private readonly List<(float[] State, int Action, float Reward, float[] NextState, bool Done, float[]? Oracle, float[] PredOutputs)> _episodeTrajectory = new();

    private double _episodeReward;
    private double _episodeLossSum;
    private int _episodeLossCount;
    private double _episodeLatencySum;
    private long _episodeSpikeSum;
    private int _episodeSteps;
    private FrozenNeuromorphicNetwork? _targetEvaluator;
    private int _tdTrainSteps;
    private int _lastBufferCount;
    private byte[]? _bestCheckpointBytes;
    private double _bestRollingSuccessRate = -1.0;
    private double _bestRollingScore = double.NegativeInfinity;
    private int _bestEpisode;
    private int _episodesSinceBest;
    private int _restoredBestCount;

    public TrainingConfig Config { get; } = new();
    public ExperienceBuffer Buffer => _buffer;
    public EvaluationService Evaluation => _evaluation;
    public bool IsTrainingEnabled { get; set; } = true;
    public double LastLoss { get; private set; }
    public bool HasBestCheckpoint => _bestCheckpointBytes != null;
    public double BestRollingSuccessRate => Math.Max(0.0, _bestRollingSuccessRate);
    public int BestEpisode => _bestEpisode;
    public int RestoredBestCount => _restoredBestCount;

    public TrainingController(
        Engine103KnnAdapter adapter,
        ExperienceBuffer buffer,
        EvaluationService evaluation)
    {
        _adapter = adapter;
        _buffer = buffer;
        _evaluation = evaluation;
    }

    public void ResetEpisodeAccumulators()
    {
        _episodeTrajectory.Clear();
        _episodeReward = 0;
        _episodeLossSum = 0;
        _episodeLossCount = 0;
        _episodeLatencySum = 0;
        _episodeSpikeSum = 0;
        _episodeSteps = 0;
    }

    public void ResetBestCheckpoint()
    {
        _bestCheckpointBytes = null;
        _bestRollingSuccessRate = -1.0;
        _bestRollingScore = double.NegativeInfinity;
        _bestEpisode = 0;
        _episodesSinceBest = 0;
        _restoredBestCount = 0;
    }

    public bool RestoreBestCheckpoint()
    {
        if (_bestCheckpointBytes == null || !_adapter.SupportsFrozenFeedforwardEvaluator)
            return false;

        _adapter.RestoreCheckpointBytes(_bestCheckpointBytes);
        _targetEvaluator?.Dispose();
        _targetEvaluator = null;
        _tdTrainSteps = 0;
        _restoredBestCount++;
        return true;
    }

    /// <summary>
    /// Runs a single step in the environment using 103KNN, records experience, and optionally trains.
    /// </summary>
    public (AdapterPrediction Prediction, StepOutcome Outcome, EpisodeMetric? CompletedEpisode) StepOnce(
        IGameEnvironment env,
        bool allowTraining)
    {
        if (env is BattleRoyaleEnvironment br && !br.IsHeroAlive)
        {
            _adapter.ClearLastActivity();
            StepOutcome dormantOutcome;
            lock (env)
            {
                dormantOutcome = env.Step(0);
            }
            var dormantPred = new AdapterPrediction(Array.Empty<float>(), -1, default, 0);
            EpisodeMetric? dormantCompleted = null;

            if (dormantOutcome.EpisodeEnded)
            {
                int nextEp = _evaluation.TotalEpisodes + 1;
                double avgLoss = _episodeLossCount > 0 ? _episodeLossSum / _episodeLossCount : LastLoss;
                double avgLat = _episodeSteps > 0 ? _episodeLatencySum / _episodeSteps : 0;
                long avgSpikes = _episodeSteps > 0 ? _episodeSpikeSum / _episodeSteps : 0;

                dormantCompleted = new EpisodeMetric(
                    nextEp,
                    dormantOutcome.Score,
                    _episodeReward,
                    dormantOutcome.IsSuccess ? 100.0 : 0.0,
                    avgLoss,
                    avgLat,
                    avgSpikes,
                    dormantOutcome.IsSuccess);

                _evaluation.RecordEpisode(dormantCompleted);
                ResetEpisodeAccumulators();
                lock (env)
                {
                    env.Reset();
                }
            }

            return (dormantPred, dormantOutcome, dormantCompleted);
        }

        float[] state;
        lock (env)
        {
            state = env.GetState();
        }
        var pred = _adapter.Predict(state);

        int action = pred.SelectedAction;
        if (allowTraining && Config.ExplorationRate > 0f && _rng.NextDouble() < Config.ExplorationRate)
        {
            action = _rng.Next(env.OutputDim);
        }

        float[]? oracle;
        StepOutcome outcome;
        float[] nextState;
        lock (env)
        {
            oracle = Config.UseGuidedLearning ? env.GetOracleTarget() : null;
            outcome = env.Step(action);
            nextState = outcome.EpisodeEnded ? Array.Empty<float>() : env.GetState();
        }

        _episodeReward += outcome.Reward;
        _episodeLatencySum += pred.LatencyMs;
        _episodeSpikeSum += pred.Metrics.LifFiredCount;
        _episodeSteps++;

        if (allowTraining)
        {
            _episodeTrajectory.Add(((float[])state.Clone(), action, outcome.Reward, (float[])nextState.Clone(), outcome.EpisodeEnded, oracle, (float[])pred.Outputs.Clone()));

            if (_episodeTrajectory.Count >= 128 && !outcome.EpisodeEnded)
            {
                CommitTrajectoryReturns(env.OutputDim, gamma: Config.Gamma);
            }

            if (_episodeSteps % 4 == 0 && _buffer.Count >= Math.Min(16, Config.BatchSize))
            {
                float loss = TrainFromBuffer(env.OutputDim);
                LastLoss = loss;
                _episodeLossSum += loss;
                _episodeLossCount++;
            }
        }

        EpisodeMetric? completed = null;
        if (outcome.EpisodeEnded)
        {
            if (allowTraining && _episodeTrajectory.Count > 0)
            {
                CommitTrajectoryReturns(env.OutputDim, gamma: Config.Gamma, isElite: outcome.IsSuccess);
                for (int u = 0; u < 2 && _buffer.Count >= Math.Min(16, Config.BatchSize); u++)
                {
                    float loss = TrainFromBuffer(env.OutputDim);
                    LastLoss = loss;
                    _episodeLossSum += loss;
                    _episodeLossCount++;
                }
            }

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

            if (allowTraining && _evaluation.TotalEpisodes >= 20)
            {
                double curSuccess = _evaluation.RollingSuccessRate;
                double curScore = _evaluation.RollingScore;
                bool isBetter = curSuccess > _bestRollingSuccessRate + 0.01 ||
                                (Math.Abs(curSuccess - _bestRollingSuccessRate) <= 0.01 && curScore > _bestRollingScore);
                if (isBetter)
                {
                    _bestRollingSuccessRate = curSuccess;
                    _bestRollingScore = curScore;
                    _bestEpisode = nextEp;
                    _episodesSinceBest = 0;
                    _bestCheckpointBytes = _adapter.SupportsFrozenFeedforwardEvaluator
                        ? _adapter.CaptureCheckpointBytes()
                        : null;
                }
                else
                {
                    _episodesSinceBest++;
                    if (Config.AutoRestoreBestModel &&
                        _bestCheckpointBytes != null &&
                        _episodesSinceBest >= 40 &&
                        _bestRollingSuccessRate >= 10.0 &&
                        curSuccess + 15.0 < _bestRollingSuccessRate)
                    {
                        RestoreBestCheckpoint();
                        _episodesSinceBest = 0;
                        if (Config.DecayLearningRate && Config.LearningRate > Config.MinLearningRate)
                        {
                            Config.LearningRate = Math.Max(Config.MinLearningRate, Config.LearningRate * 0.7f);
                        }
                    }
                }
            }

            if (allowTraining && Config.DecayLearningRate && Config.LearningRate > Config.MinLearningRate)
            {
                Config.LearningRate = Math.Max(Config.MinLearningRate, Config.LearningRate * Config.LearningRateDecay);
            }
            if (Config.AnnealExploration && Config.ExplorationRate > Config.MinExploration)
            {
                Config.ExplorationRate = Math.Max(Config.MinExploration, Config.ExplorationRate * 0.992f);
            }
            if (Config.UseGuidedLearning && Config.DecayOracleWeight && Config.OracleWeight > Config.MinOracleWeight)
            {
                Config.OracleWeight = Math.Max(Config.MinOracleWeight, Config.OracleWeight * Config.OracleWeightDecay);
            }

            ResetEpisodeAccumulators();
            lock (env)
            {
                env.Reset();
            }
        }

        return (pred, outcome, completed);
    }

    private float TrainFromBuffer(int outputDim)
    {
        if (!Config.UseTemporalDifference)
        {
            var (inputs, targets) = _buffer.SampleBatch(Config.BatchSize, _rng);
            return _adapter.TrainBatch(inputs, targets, Config.LearningRate, Config.StdpRate);
        }

        var transitions = _buffer.SampleTransitions(Config.BatchSize, _rng);
        if (transitions.Length == 0) return 0f;

        var tdInputs = new float[transitions.Length][];
        var tdTargets = new float[transitions.Length][];
        float oracleWeight = Config.UseGuidedLearning ? Config.OracleWeight : 0f;

        var needCurIdx = new List<int>(transitions.Length);
        var needCurStates = new List<float[]>(transitions.Length);
        var needNextIdx = new List<int>(transitions.Length);
        var needNextStates = new List<float[]>(transitions.Length);

        for (int i = 0; i < transitions.Length; i++)
        {
            var tr = transitions[i];
            tdInputs[i] = tr.State;
            if (tr.NextState == null)
            {
                tdTargets[i] = tr.TargetOutput;
                continue;
            }
            needCurIdx.Add(i);
            needCurStates.Add(tr.State);
            if (!tr.Done && tr.NextState.Length == tr.State.Length)
            {
                needNextIdx.Add(i);
                needNextStates.Add(tr.NextState);
            }
        }

        float[][] curQs = needCurStates.Count > 0 ? _adapter.PredictBatch(needCurStates.ToArray()) : Array.Empty<float[]>();

        if (_buffer.Count < _lastBufferCount)
        {
            _targetEvaluator?.Dispose();
            _targetEvaluator = null;
            _tdTrainSteps = 0;
        }
        _lastBufferCount = _buffer.Count;

        float[][] nextQs;
        if (!_adapter.SupportsFrozenFeedforwardEvaluator)
        {
            _targetEvaluator?.Dispose();
            _targetEvaluator = null;
            nextQs = needNextStates.Count > 0 ? _adapter.PredictBatch(needNextStates.ToArray()) : Array.Empty<float[]>();
        }
        else
        {
            int stateDim = needNextStates.Count > 0 ? needNextStates[0].Length : 0;
            if (_targetEvaluator == null ||
                (stateDim > 0 && (_targetEvaluator.InputDim != stateDim || _targetEvaluator.OutputDim != outputDim)) ||
                _tdTrainSteps % 150 == 0)
            {
                _targetEvaluator?.Dispose();
                _targetEvaluator = _adapter.CreateFrozenEvaluator();
            }
            if (needNextStates.Count > 0)
            {
                nextQs = new float[needNextStates.Count][];
                for (int k = 0; k < needNextStates.Count; k++)
                {
                    var q = new float[outputDim];
                    _targetEvaluator.Predict(needNextStates[k], q);
                    nextQs[k] = q;
                }
            }
            else
            {
                nextQs = Array.Empty<float[]>();
            }
        }
        _tdTrainSteps++;

        var nextQByTransition = new float[transitions.Length][];
        for (int k = 0; k < needNextIdx.Count; k++)
            nextQByTransition[needNextIdx[k]] = nextQs[k];

        for (int k = 0; k < needCurIdx.Count; k++)
        {
            int i = needCurIdx[k];
            var tr = transitions[i];
            var currentQ = curQs[k];
            float maxNextQ = 0.5f;
            var nextQ = nextQByTransition[i];
            if (nextQ != null && nextQ.Length > 0)
            {
                maxNextQ = nextQ[0];
                for (int a = 1; a < nextQ.Length; a++)
                    if (nextQ[a] > maxNextQ) maxNextQ = nextQ[a];
            }

            tdTargets[i] = RewardSystem.BuildTdTargetVector(
                outputDim,
                currentQ,
                tr.ActionTaken,
                tr.Reward,
                maxNextQ,
                tr.Done,
                Config.Gamma,
                tr.OracleTarget,
                oracleWeight);
        }

        return _adapter.TrainBatch(tdInputs, tdTargets, Config.LearningRate, Config.StdpRate);
    }

    private void CommitTrajectoryReturns(int outputDim, float gamma, bool isElite = false)
    {
        float g = 0f;
        float oracleWeight = Config.UseGuidedLearning ? Config.OracleWeight : 0f;

        for (int i = _episodeTrajectory.Count - 1; i >= 0; i--)
        {
            var step = _episodeTrajectory[i];
            g = step.Reward + gamma * g;

            float[] target = RewardSystem.BuildTargetVector(
                outputDim,
                step.PredOutputs,
                step.Action,
                g,
                step.Oracle,
                oracleWeight);

            float priority = (step.Reward > 0f || g > 0f)
                ? 1.0f + Math.Min(8.0f, Math.Max(0f, step.Reward) * 0.5f + Math.Max(0f, g) * 0.25f)
                : 1.0f + Math.Min(2.0f, Math.Abs(step.Reward) * 0.05f);
            _buffer.Add(step.State, step.Action, step.Reward, target, priority, step.NextState, step.Done, step.Oracle, isElite);
        }

        _episodeTrajectory.Clear();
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
            lock (env)
            {
                env.Reset();
            }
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
                else if (env is not RacerEnvironment && env is not CatchEnvironment && env is not EcosystemEnvironment && env is not DroneEnvironment && env is not BattleRoyaleEnvironment && env is not InfiltratorEnvironment && env is not LanderEnvironment && safetySteps > 1200)
                {
                    lock (env)
                    {
                        env.Reset();
                    }
                    ResetEpisodeAccumulators();
                    completed++;
                    safetySteps = 0;
                }
                else if ((env is RacerEnvironment || env is CatchEnvironment || env is EcosystemEnvironment || env is DroneEnvironment || env is BattleRoyaleEnvironment || env is InfiltratorEnvironment || env is LanderEnvironment) && safetySteps > 6000)
                {
                    // Only cap headless batch training if an agent survives 6000+ steps
                    lock (env)
                    {
                        env.Reset();
                    }
                    ResetEpisodeAccumulators();
                    completed++;
                    safetySteps = 0;
                }
            }
        }, ct);
    }
}
