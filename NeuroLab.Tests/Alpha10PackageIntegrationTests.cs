using NeuroLab.Games;
using NeuroLab.Integration;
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
}
