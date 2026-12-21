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
    public void SilenceFrames_ReportZeroSynOps_InBothGames()
    {
        var pulse = new NeuroPulseGame(seed: 11);
        var sonar = new NeuroSonarGame(seed: 29);

        var pr = pulse.StepRound(train: false, shuffleTimes: false, simulateSilence: true);
        var sr = sonar.StepRound(train: false, shuffleTimes: false, simulateSilence: true);

        Assert.True(pr.IsSilence);
        Assert.Equal(0, pr.SynOpsK3);
        Assert.Equal(0, pulse.LastSilenceSynOps);

        Assert.True(sr.IsSilence);
        Assert.Equal(0, sr.SynOpsK3);
        Assert.Equal(0, sonar.LastSilenceSynOps);
    }
}
