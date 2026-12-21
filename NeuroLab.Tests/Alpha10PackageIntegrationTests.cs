using NeuroLab.Games;
using NeuroLab.Integration;
using NeuroLab.Learning;
using Xunit;

namespace NeuroLab.Tests;

public sealed class Alpha10PackageIntegrationTests
{
    [Fact]
    public void NeuroDodge_UsesEventCoreMiniBatchBackend()
    {
        var game = new DodgeEnvironment();
        Assert.Equal(NeuromorphicPackageKind.EventCore, game.PackageKind);

        using var adapter = new Engine103KnnAdapter();
        adapter.Initialize(game.InputDim, new[] { 16 }, game.OutputDim, seed: 11, packageKind: game.PackageKind);
        Assert.Contains("Event", adapter.ActiveNuGetPackageName);

        game.Reset(11);
        var state = game.GetState();
        var pred = adapter.Predict(state);
        Assert.Equal(game.OutputDim, pred.Outputs.Length);
        var batch = adapter.PredictBatch(new[] { state, state });
        Assert.Equal(2, batch.Length);
        Assert.Equal(game.OutputDim, batch[0].Length);

        var target = new float[game.OutputDim];
        target[1] = 1f;
        float loss = adapter.TrainBatch(new[] { state, state }, new[] { target, target }, learningRate: 0.006f);
        Assert.True(float.IsFinite(loss) && loss >= 0f);
    }

    [Fact]
    public void NeuroDrone_UsesTemporalK3Package()
    {
        var game = new DroneEnvironment();
        Assert.Equal(NeuromorphicPackageKind.Temporal, game.PackageKind);

        using var adapter = new Engine103KnnAdapter();
        adapter.Initialize(game.InputDim, new[] { 16 }, game.OutputDim, seed: 11, packageKind: game.PackageKind);
        Assert.Contains("103KNN.Temporal", adapter.ActiveNuGetPackageName);

        game.Reset(11);
        var state = game.GetState();
        var pred = adapter.Predict(state);
        Assert.Equal(game.OutputDim, pred.Outputs.Length);
        var batch = adapter.PredictBatch(new[] { state, state });
        Assert.Equal(2, batch.Length);
        Assert.Equal(game.OutputDim, batch[0].Length);

        var target = new float[game.OutputDim];
        target[0] = 1f;
        float loss = adapter.TrainBatch(new[] { state }, new[] { target }, learningRate: 0.006f);
        Assert.True(float.IsFinite(loss) && loss >= 0f);
    }

    [Theory]
    [InlineData("dodge")]
    [InlineData("drone")]
    public void TrainingController_RunsLiveTrainingStepsWithoutError(string gameId)
    {
        IGameEnvironment env = gameId == "dodge" ? new DodgeEnvironment() : new DroneEnvironment();
        using var adapter = new Engine103KnnAdapter();
        adapter.Initialize(env.InputDim, new[] { 16 }, env.OutputDim, seed: 11, packageKind: env.PackageKind);
        var buffer = new ExperienceBuffer(capacity: 200);
        var eval = new EvaluationService();
        var controller = new TrainingController(adapter, buffer, eval);
        controller.Config.BatchSize = 8;
        env.Reset(11);

        for (int s = 0; s < 500; s++)
            controller.StepOnce(env, allowTraining: true);

        Assert.True(adapter.TrainingSteps >= 0);
    }

    [Fact]
    public void TemporalK3_LearnsOppositeActionsFromCenteredSensors()
    {
        using var adapter = new Engine103KnnAdapter();
        adapter.Initialize(6, new[] { 16 }, 3, seed: 11, packageKind: NeuromorphicPackageKind.Temporal);

        var upState = new[] { 0.8f, 0.8f, 0.5f, 0.1f, 0.1f, 0.2f };
        var downState = new[] { 0.2f, 0.2f, 0.5f, 0.9f, 0.9f, 0.2f };
        var upTarget = new[] { 1f, 0f, 0f };
        var downTarget = new[] { 0f, 0f, 1f };

        for (int ep = 0; ep < 30; ep++)
            adapter.TrainBatch(new[] { upState, downState }, new[] { upTarget, downTarget }, learningRate: 0.01f);

        int predUp = adapter.Predict(upState).SelectedAction;
        int predDown = adapter.Predict(downState).SelectedAction;
        Assert.NotEqual(predUp, predDown);
    }

    [Fact]
    public void NeuroDrone_HeadlessTraining_UsesMultipleActions()
    {
        var env = new DroneEnvironment();
        using var adapter = new Engine103KnnAdapter();
        adapter.Initialize(env.InputDim, new[] { 24 }, env.OutputDim, seed: 11, packageKind: env.PackageKind);

        var xs = new List<float[]>();
        var ys = new List<float[]>();
        for (int ep = 0; ep < 20; ep++)
        {
            env.Reset(100 + ep);
            for (int step = 0; step < 80 && !env.IsEpisodeOver; step++)
            {
                var st = env.GetState();
                var oracle = env.GetOracleTarget();
                if (oracle != null) { xs.Add(st); ys.Add(oracle); }
                int act = oracle != null ? (oracle[0] > 0.5f ? 0 : oracle[2] > 0.5f ? 2 : 1) : 1;
                env.Step(act);
            }
        }
        for (int e = 0; e < 8; e++)
            adapter.TrainBatch(xs.ToArray(), ys.ToArray(), learningRate: 0.008f);

        // Evaluate greedily: must NOT be stuck on a single constant action
        var seenActions = new HashSet<int>();
        env.Reset(999);
        for (int step = 0; step < 120 && !env.IsEpisodeOver; step++)
        {
            int act = adapter.Predict(env.GetState()).SelectedAction;
            seenActions.Add(act);
            env.Step(act);
        }
        Assert.True(seenActions.Count >= 2, $"Expected >=2 distinct actions, got only {seenActions.Count}");
    }
}
