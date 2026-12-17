using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NeuroLab.Games;
using NeuroLab.Integration;
using NeuroLab.Learning;
using NeuroLab.Services;
using Xunit;

namespace NeuroLab.Tests;

public sealed class EnvironmentSmokeTests
{
    public static IEnumerable<object[]> AllEnvironments()
    {
        yield return new object[] { new Func<IGameEnvironment>(() => new PongEnvironment()) };
        yield return new object[] { new Func<IGameEnvironment>(() => new SnakeEnvironment()) };
        yield return new object[] { new Func<IGameEnvironment>(() => new MazeEnvironment()) };
        yield return new object[] { new Func<IGameEnvironment>(() => new RacerEnvironment()) };
        yield return new object[] { new Func<IGameEnvironment>(() => new CatchEnvironment()) };
        yield return new object[] { new Func<IGameEnvironment>(() => new EcosystemEnvironment()) };
        yield return new object[] { new Func<IGameEnvironment>(() => new DodgeEnvironment()) };
        yield return new object[] { new Func<IGameEnvironment>(() => new DroneEnvironment()) };
        yield return new object[] { new Func<IGameEnvironment>(() => new LanderEnvironment()) };
        yield return new object[] { new Func<IGameEnvironment>(() => new BattleRoyaleEnvironment()) };
        yield return new object[] { new Func<IGameEnvironment>(() => new InfiltratorEnvironment()) };
    }

    [Theory]
    [MemberData(nameof(AllEnvironments))]
    public void Environment_Metadata_And_Step_With_103Knn_Succeeds(Func<IGameEnvironment> factory)
    {
        IGameEnvironment env = factory();
        try
        {
            Assert.False(string.IsNullOrWhiteSpace(env.Id));
            Assert.False(string.IsNullOrWhiteSpace(env.DisplayName));
            Assert.False(string.IsNullOrWhiteSpace(env.Description));
            Assert.True(env.InputDim > 0);
            Assert.True(env.OutputDim > 0);
            Assert.Equal(env.InputDim, env.InputLabels.Length);
            Assert.Equal(env.OutputDim, env.ActionLabels.Length);

            env.Reset(103);
            float[] initialState = env.GetState();
            Assert.Equal(env.InputDim, initialState.Length);
            Assert.All(initialState, v => Assert.False(float.IsNaN(v) || float.IsInfinity(v)));

            using var adapter = new Engine103KnnAdapter();
            adapter.Initialize(env.InputDim, new[] { 16, 8 }, env.OutputDim, packageKind: env.PackageKind);

            var buffer = new ExperienceBuffer(256);
            var eval = new EvaluationService();
            var controller = new TrainingController(adapter, buffer, eval);

            for (int step = 0; step < 20; step++)
            {
                var (pred, outcome, _) = controller.StepOnce(env, allowTraining: true);

                Assert.Equal(env.OutputDim, pred.Outputs.Length);
                Assert.InRange(pred.SelectedAction, 0, env.OutputDim - 1);
                Assert.All(pred.Outputs, o => Assert.False(float.IsNaN(o) || float.IsInfinity(o)));
                Assert.False(float.IsNaN(outcome.Reward) || float.IsInfinity(outcome.Reward));

                if (outcome.EpisodeEnded)
                {
                    env.Reset();
                    controller.ResetEpisodeAccumulators();
                }
            }
        }
        finally
        {
            (env as IDisposable)?.Dispose();
        }
    }

    [Fact]
    public void Adapter_Save_And_Load_Roundtrip_Succeeds()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"neurolab_smoke_{Guid.NewGuid():N}.json");
        try
        {
            using var adapter = new Engine103KnnAdapter();
            adapter.Initialize(6, new[] { 16, 8 }, 3);
            var before = adapter.Predict(new float[] { 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f });

            adapter.SaveModel(tempPath);
            Assert.True(File.Exists(tempPath));

            using var reloaded = new Engine103KnnAdapter();
            reloaded.Initialize(6, new[] { 16, 8 }, 3);
            reloaded.LoadModel(tempPath);
            var after = reloaded.Predict(new float[] { 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f });

            Assert.Equal(before.Outputs.Length, after.Outputs.Length);
            Assert.Equal(before.SelectedAction, after.SelectedAction);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Theory]
    [InlineData("103knn_pong_checkpoint.json", 6, 3)]
    [InlineData("103knn_maze_checkpoint.json", 6, 3)]
    [InlineData("103knn_racer_checkpoint.json", 6, 4)]
    public void Repository_Checkpoints_Load_And_Predict_Cleanly(string fileName, int inputDim, int outputDim)
    {
        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string checkpointPath = Path.Combine(repoRoot, "checkpoints", fileName);
        Assert.True(File.Exists(checkpointPath), $"Missing checkpoint: {checkpointPath}");

        using var adapter = new Engine103KnnAdapter();
        adapter.Initialize(inputDim, new[] { 32, 16 }, outputDim);
        adapter.LoadModel(checkpointPath);

        var input = new float[inputDim];
        Array.Fill(input, 0.5f);
        var pred = adapter.Predict(input);

        Assert.Equal(outputDim, pred.Outputs.Length);
        Assert.InRange(pred.SelectedAction, 0, outputDim - 1);
        Assert.All(pred.Outputs, o => Assert.False(float.IsNaN(o) || float.IsInfinity(o)));
    }

    [Fact]
    public void Adapter_LoadModel_Rejects_Dimension_Mismatch_Without_Corrupting_State()
    {
        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string pongCheckpoint = Path.Combine(repoRoot, "checkpoints", "103knn_pong_checkpoint.json");

        using var adapter = new Engine103KnnAdapter();
        adapter.Initialize(8, new[] { 16 }, 7);

        Assert.Throws<InvalidOperationException>(() =>
            adapter.LoadModel(pongCheckpoint, expectedInputDim: 8, expectedOutputDim: 7));

        // Existing 8->7 network should remain intact and usable
        var pred = adapter.Predict(new float[8]);
        Assert.Equal(7, pred.Outputs.Length);
    }

    [Fact]
    public void BattleRoyale_SingleNeuralNet_Vs_CompetitiveRivals_Runs_Cleanly()
    {
        using var royale = new BattleRoyaleEnvironment { AllBotsUseNeuralNet = false };
        royale.Reset(103);

        for (int i = 0; i < 30; i++)
        {
            var outcome = royale.Step(0);
            Assert.False(float.IsNaN(outcome.Reward) || float.IsInfinity(outcome.Reward));
            if (outcome.EpisodeEnded)
                royale.Reset();
        }

        Assert.Equal(0, royale.Bots[1].LastSpikes);
    }

    [Fact]
    public void GifRecorder_EncodeAnimatedGif_Produces_Valid_Looping_Gif89a()
    {
        var frame1 = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgr32, null, new byte[16 * 16 * 4], 16 * 4);
        var frame2 = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgr32, null, new byte[16 * 16 * 4], 16 * 4);
        frame1.Freeze();
        frame2.Freeze();

        byte[] gif = GifRecorder.EncodeAnimatedGif(new[] { frame1, frame2 }, delayCentiseconds: 7);

        Assert.True(gif.Length > 40);
        Assert.Equal("GIF89a", Encoding.ASCII.GetString(gif, 0, 6));
        Assert.Equal(0x3B, gif[^1]);

        string ascii = Encoding.ASCII.GetString(gif);
        Assert.Contains("NETSCAPE2.0", ascii, StringComparison.Ordinal);
    }

    [Fact]
    public void Phase1_Fixes_Determinism_SnakePreReset_And_BattleRoyaleAction()
    {
        // 1. Snake pre-Reset guard
        var snake = new SnakeEnvironment();
        var oracle = snake.GetOracleTarget();
        Assert.NotNull(oracle);
        Assert.Equal(snake.OutputDim, oracle!.Length);
        Assert.Equal(snake.InputDim, snake.GetState().Length);

        // 2. BattleRoyale uses external action for Hero (Id == 0)
        using var royale = new BattleRoyaleEnvironment { AllBotsUseNeuralNet = false };
        royale.Reset(103);
        royale.Step(3);
        Assert.Equal(3, royale.Bots[0].LastAction);
        royale.Step(2);
        Assert.Equal(2, royale.Bots[0].LastAction);

        // 3. Deterministic Reset(seed: null) on Maze(Test), Infiltrator, Ecosystem, Racer
        var m1 = new MazeEnvironment { CurrentSplit = MazeSplit.Unseen };
        var m2 = new MazeEnvironment { CurrentSplit = MazeSplit.Unseen };
        m1.Reset();
        m2.Reset();
        Assert.Equal(m1.CurrentMazeSeed, m2.CurrentMazeSeed);
        Assert.Equal(m1.GetState(), m2.GetState());

        var inf1 = new InfiltratorEnvironment();
        var inf2 = new InfiltratorEnvironment();
        inf1.Reset();
        inf2.Reset();
        Assert.Equal(inf1.GetState(), inf2.GetState());

        var eco1 = new EcosystemEnvironment();
        var eco2 = new EcosystemEnvironment();
        Assert.Equal(eco1.GetState(), eco2.GetState());

        var rac1 = new RacerEnvironment();
        var rac2 = new RacerEnvironment();
        rac1.Reset();
        rac2.Reset();
        Assert.Equal(rac1.GetState(), rac2.GetState());
    }

    [Fact]
    public void Phase2B_TDTarget_And_DecayingOracleWeight_Work()
    {
        float[] curQ = { 0.4f, 0.5f, 0.6f };
        float[] tdPos = RewardSystem.BuildTdTargetVector(3, curQ, actionTaken: 1, reward: 5.0f, maxNextQ: 0.8f, done: false, gamma: 0.95f);
        float[] tdNeg = RewardSystem.BuildTdTargetVector(3, curQ, actionTaken: 1, reward: -5.0f, maxNextQ: 0.2f, done: true, gamma: 0.95f);
        Assert.True(tdPos[1] > tdNeg[1]);
        Assert.Equal(0.4f, tdPos[0], precision: 4);

        using var adapter = new Engine103KnnAdapter();
        adapter.Initialize(6, new[] { 16, 8 }, 3);
        var buffer = new ExperienceBuffer(256);
        var eval = new EvaluationService();
        var ctrl = new TrainingController(adapter, buffer, eval);
        ctrl.Config.UseGuidedLearning = true;
        ctrl.Config.OracleWeight = 0.85f;
        ctrl.Config.DecayOracleWeight = true;
        ctrl.Config.OracleWeightDecay = 0.9f;

        var pong = new PongEnvironment();
        pong.Reset(103);
        for (int i = 0; i < 400; i++)
        {
            var (_, outcome, completed) = ctrl.StepOnce(pong, allowTraining: true);
            if (completed != null) break;
        }
        Assert.True(ctrl.Config.OracleWeight < 0.85f || eval.TotalEpisodes == 0);
    }

    [Fact]
    public void Alpha6_Binary103k_FrozenEvaluator_PredictBatch_And_EventNetwork_Work()
    {
        using var adapter = new Engine103KnnAdapter();
        adapter.Initialize(6, new[] { 16, 8 }, 3);
        var s0 = new[] { 0.2f, 0.8f, 0.1f, 0.5f, 0.3f, 0.9f };
        var s1 = new[] { 0.7f, 0.1f, 0.6f, 0.2f, 0.8f, 0.4f };

        float[][] batch = adapter.PredictBatch(new[] { s0, s1 });
        Assert.Equal(2, batch.Length);
        Assert.Equal(3, batch[0].Length);

        using var frozen = adapter.CreateFrozenEvaluator();
        var fDest = new float[3];
        frozen.Predict(s0, fDest);
        for (int k = 0; k < 3; k++)
            Assert.Equal(batch[0][k], fDest[k], 5);

        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"neurolab_a6_{Guid.NewGuid():N}.103k");
        try
        {
            adapter.SaveModel(path);
            using var reloaded = new Engine103KnnAdapter();
            reloaded.LoadModel(path, expectedInputDim: 6, expectedOutputDim: 3);
            float[] afterLoad = reloaded.Predict(s0).Outputs;
            for (int k = 0; k < 3; k++)
                Assert.Equal(batch[0][k], afterLoad[k], 5);
        }
        finally
        {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }

        // Verify alpha.6 GradedEvent + FrozenEventModel from NuGet package
        var maps = new List<_103KNN.Neuromorphic.Training.NeuromorphicLayerMap> { new(4, 8), new(8, 2) };
        using var evNet = new _103KNN.Neuromorphic.Training.NeuromorphicEventNetwork(maps, seed: 103);
        var frozenEv = evNet.FreezeTemporal();
        var st = frozenEv.CreateState();
        var evOut = new float[2];
        frozenEv.PredictEvents(st, new[] { new _103KNN.Neuromorphic.Core.GradedEvent(0, 0.1f, 0.9f, 1) }, evOut, out var m);
        Assert.Equal(1, m.EventsProcessed);
    }

    [Fact]
    public void MultiSample_PredictBatch_Frozen_And_103k_Match_Predict_And_TdIsOrderInvariant()
    {
        using var adapter = new Engine103KnnAdapter();
        adapter.Initialize(6, new[] { 24, 12 }, 3, seed: 103);
        var rng = new Random(2026);
        const int n = 50;
        var samples = new float[n][];
        for (int i = 0; i < n; i++)
        {
            samples[i] = new float[6];
            for (int d = 0; d < 6; d++) samples[i][d] = (float)rng.NextDouble();
        }

        var singlePreds = new float[n][];
        for (int i = 0; i < n; i++)
            singlePreds[i] = adapter.Predict(samples[i]).Outputs;

        float[][] batchPreds = adapter.PredictBatch(samples);
        using var frozen = adapter.CreateFrozenEvaluator();
        var fDest = new float[3];

        for (int i = 0; i < n; i++)
        {
            for (int k = 0; k < 3; k++)
                Assert.Equal(singlePreds[i][k], batchPreds[i][k], 5);

            frozen.Predict(samples[i], fDest);
            for (int k = 0; k < 3; k++)
                Assert.Equal(singlePreds[i][k], fDest[k], 5);
        }

        // Verify temporal state assumption for TD: predicting sample[0] after many other samples matches predicting it standalone
        float[] afterMany = adapter.Predict(samples[0]).Outputs;
        for (int k = 0; k < 3; k++)
            Assert.Equal(singlePreds[0][k], afterMany[k], 5);

        // Verify .103k roundtrip on all 50 samples
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"neurolab_50_{Guid.NewGuid():N}.103k");
        try
        {
            adapter.SaveModel(path);
            using var reloaded = new Engine103KnnAdapter();
            reloaded.LoadModel(path, expectedInputDim: 6, expectedOutputDim: 3);
            float[][] reloadedBatch = reloaded.PredictBatch(samples);
            for (int i = 0; i < n; i++)
                for (int k = 0; k < 3; k++)
                    Assert.Equal(singlePreds[i][k], reloadedBatch[i][k], 5);
        }
        finally
        {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
    }

    [Fact]
    public void Pong_BotDifficulty_And_SuccessDefinition_Are_Independent()
    {
        var pong = new PongEnvironment
        {
            BotSpeedFactor = 0.85f,
            CountRallyAsSuccessOnLoss = false
        };
        pong.Reset(103);
        Assert.Equal(0.85f, pong.BotSpeedFactor);
        Assert.False(pong.CountRallyAsSuccessOnLoss);
    }

    [Fact]
    public void Lander_LateralPadSensors_And_NonSaturatingTdTargets_Work()
    {
        var lander = new LanderEnvironment();
        lander.Reset(103);
        Assert.Equal(17, lander.InputDim);
        Assert.Equal(17, lander.InputLabels.Length);
        float[] state = lander.GetState();
        Assert.Equal(17, state.Length);
        Assert.All(state, v => Assert.InRange(v, 0f, 1f));
        Assert.Equal(5, lander.LastRayHits.Length);

        // Verify lateral pad direction is observable even outside the downward cone
        // PadLeft is index 14, PadRight is index 15
        bool hasLateralSignal = state[14] > 0f || state[15] > 0f || MathF.Abs(lander.PadX - lander.X) < 1e-4f;
        Assert.True(hasLateralSignal);

        // Verify TD targets preserve reward magnitude ordering (+160 > +80 > -14 > -50)
        float[] curQ = { 0.5f, 0.5f, 0.5f, 0.5f };
        float t160 = RewardSystem.BuildTdTargetVector(4, curQ, 1, 160f, 0f, true, 0.95f)[1];
        float t80 = RewardSystem.BuildTdTargetVector(4, curQ, 1, 80f, 0f, true, 0.95f)[1];
        float tm14 = RewardSystem.BuildTdTargetVector(4, curQ, 1, -14f, 0f, true, 0.95f)[1];
        float tm50 = RewardSystem.BuildTdTargetVector(4, curQ, 1, -50f, 0f, true, 0.95f)[1];

        Assert.True(t160 > t80, $"Expected t160 ({t160}) > t80 ({t80})");
        Assert.True(t80 > tm14, $"Expected t80 ({t80}) > tm14 ({tm14})");
        Assert.True(tm14 > tm50, $"Expected tm14 ({tm14}) > tm50 ({tm50})");
    }

    [Fact]
    public void Lander_Penalties_Are_Graded_By_Severity()
    {
        // Level 1: On-pad near-miss (slightly fast) < violent on-pad crash
        float mildOnPad = LanderEnvironment.ComputeOnPadCrashPenalty(0.01f, 0.02f, 0.13f, 0.05f);
        float hardOnPad = LanderEnvironment.ComputeOnPadCrashPenalty(0.08f, 0.25f, 0.35f, 0.90f);
        Assert.True(mildOnPad < hardOnPad, $"Expected mildOnPad ({mildOnPad}) < hardOnPad ({hardOnPad})");
        Assert.InRange(mildOnPad, 8f, 15f);

        // Level 2: Gentle miss just outside pad < far high-speed miss
        float nearMiss = LanderEnvironment.ComputeMissPadPenalty(0.02f, 0.02f, 0.06f, 0.05f);
        float farCrash = LanderEnvironment.ComputeMissPadPenalty(0.40f, 0.30f, 0.35f, 0.90f);
        Assert.True(nearMiss < farCrash, $"Expected nearMiss ({nearMiss}) < farCrash ({farCrash})");
        Assert.True(mildOnPad < nearMiss, $"Expected mildOnPad ({mildOnPad}) < nearMiss ({nearMiss})");

        // Level 3: Out of fuel near pad < out of fuel high & far
        float fuelNear = LanderEnvironment.ComputeOutOfFuelPenalty(0.03f, 0.10f);
        float fuelFar = LanderEnvironment.ComputeOutOfFuelPenalty(0.45f, 0.75f);
        Assert.True(fuelNear < fuelFar, $"Expected fuelNear ({fuelNear}) < fuelFar ({fuelFar})");

        // Level 4: Out of bounds is more severe than gentle misses, and ceiling/fast exit is worst
        float oobSideSlow = LanderEnvironment.ComputeOutOfBoundsPenalty(0.05f, 0.02f, hitCeiling: false);
        float oobCeilingFast = LanderEnvironment.ComputeOutOfBoundsPenalty(0.20f, -0.35f, hitCeiling: true);
        Assert.True(nearMiss < oobSideSlow, $"Expected nearMiss ({nearMiss}) < oobSideSlow ({oobSideSlow})");
        Assert.True(oobSideSlow < oobCeilingFast, $"Expected oobSideSlow ({oobSideSlow}) < oobCeilingFast ({oobCeilingFast})");
    }
}
