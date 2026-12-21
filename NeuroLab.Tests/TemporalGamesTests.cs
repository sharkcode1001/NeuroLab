using NeuroLab.Games;
using NeuroLab.TemporalGames;
using Xunit;

namespace NeuroLab.Tests;

public sealed class TemporalGamesTests
{
    [Fact]
    public void NeuroPulse_TrainsWellAboveChance_AndShuffleCollapses()
    {
        var game = new NeuroPulseGame(seed: 103);
        game.TrainBatch(1500, learningRate: 0.003f);

        var eval = game.Evaluate(200);
        Assert.True(eval.AccuracyK3 >= 0.80,
            $"Expected NeuroPulse K=3 >= 0.80, got K3={eval.AccuracyK3:P1}, K1={eval.AccuracyK1:P1}, Shuf={eval.ShuffledAccuracyK3:P1}");
        Assert.True(eval.ShuffledAccuracyK3 <= eval.AccuracyK3 - 0.35,
            $"Expected shuffle drop >= 35 pp; K3={eval.AccuracyK3:P1}, K1={eval.AccuracyK1:P1}, Shuf={eval.ShuffledAccuracyK3:P1}");
        Assert.Equal(0, eval.SilenceSynOps);
    }

    [Fact]
    public void NeuroSonar_TrainsWellAboveChance_AndShuffleCollapses()
    {
        var game = new NeuroSonarGame(seed: 207);
        game.TrainBatch(1500, learningRate: 0.002f);

        var eval = game.Evaluate(200);
        Assert.True(eval.AccuracyK3 >= 0.60,
            $"Expected NeuroSonar K=3 >= 0.60, got K3={eval.AccuracyK3:P1}, K1={eval.AccuracyK1:P1}, Shuf={eval.ShuffledAccuracyK3:P1}");
        Assert.True(eval.ShuffledAccuracyK3 <= eval.AccuracyK3 - 0.30,
            $"Expected shuffle drop >= 30 pp; K3={eval.AccuracyK3:P1}, K1={eval.AccuracyK1:P1}, Shuf={eval.ShuffledAccuracyK3:P1}");
        Assert.Equal(0, eval.SilenceSynOps);
    }

    [Fact]
    public void PulseAndSonarEnvironments_CompleteWaves_AndReportZeroSilenceSynOps()
    {
        var pulse = new PulseEnvironment();
        var sonar = new SonarEnvironment();

        for (int i = 0; i < PulseEnvironment.TotalFramesPerWave; i++)
            pulse.AdvanceFrame(trainLive: false);
        Assert.True(pulse.IsEpisodeOver);
        Assert.Equal(0, pulse.Core.LastSilenceSynOps);

        for (int i = 0; i < SonarEnvironment.TotalFramesPerWave; i++)
            sonar.AdvanceFrame(trainLive: false);
        Assert.True(sonar.IsEpisodeOver);
        Assert.Equal(0, sonar.Core.LastSilenceSynOps);
    }
}
