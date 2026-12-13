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
}
