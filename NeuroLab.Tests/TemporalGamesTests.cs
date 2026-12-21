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
    public void PulseSonarAndGateEnvironments_CompleteWaves_AndReportZeroSilenceSynOps()
    {
        var pulse = new PulseEnvironment();
        var sonar = new SonarEnvironment();
        var gate = new NeuroGateEnvironment();

        for (int i = 0; i < PulseEnvironment.TotalFramesPerWave; i++)
            pulse.AdvanceFrame(trainLive: false);
        Assert.True(pulse.IsEpisodeOver);
        Assert.Equal(0, pulse.Core.LastSilenceSynOps);

        for (int i = 0; i < SonarEnvironment.TotalFramesPerWave; i++)
            sonar.AdvanceFrame(trainLive: false);
        Assert.True(sonar.IsEpisodeOver);
        Assert.Equal(0, sonar.Core.LastSilenceSynOps);

        for (int i = 0; i < NeuroGateEnvironment.TotalFramesPerWave; i++)
            gate.AdvanceFrame(trainLive: false);
        Assert.True(gate.IsEpisodeOver);
        Assert.Equal(0, gate.Core.LastSilenceSynOps);
    }

    [Fact]
    public void NeuroGate_TrainsWellAboveChance_AndShuffleCollapses()
    {
        var gate = new NeuroGateEnvironment();
        gate.TrainBatchAndEval(1500, train: true, lr: 0.002f);

        Assert.True(gate.LastEvalK3 >= 0.75,
            $"Expected NeuroGate K=3 >= 0.75, got K3={gate.LastEvalK3:P1}, K1={gate.LastEvalK1:P1}, Shuf={gate.LastEvalShuffle:P1}");
        Assert.True(gate.LastEvalShuffle <= gate.LastEvalK3 - 0.30,
            $"Expected shuffle drop >= 30 pp; K3={gate.LastEvalK3:P1}, Shuf={gate.LastEvalShuffle:P1}");
    }

    [Fact]
    public void NeuroMeteor_TrainsWellAboveChance_AndNeverStucksInSilence()
    {
        var meteor = new NeuroMeteorEnvironment { IncludeSilenceWaves = true };
        meteor.TrainBatchAndEval(1500, train: true, lr: 0.002f);

        Assert.True(meteor.LastEvalK3 >= 0.75,
            $"Expected NeuroMeteor K=3 >= 0.75, got K3={meteor.LastEvalK3:P1}, K1={meteor.LastEvalK1:P1}, Shuf={meteor.LastEvalShuffle:P1}");
        Assert.True(meteor.LastEvalShuffle <= meteor.LastEvalK3 - 0.30,
            $"Expected shuffle drop >= 30 pp; K3={meteor.LastEvalK3:P1}, Shuf={meteor.LastEvalShuffle:P1}");

        // Regression test: run 10 full waves with silence enabled and ensure active rounds keep advancing!
        meteor.ResetBrain(103);
        for (int w = 0; w < 10; w++)
        {
            for (int f = 0; f < NeuroMeteorEnvironment.TotalFramesPerWave; f++)
                meteor.AdvanceFrame(trainLive: false);
            meteor.Reset();
        }
        Assert.True(meteor.TotalRounds >= 6, $"Expected >= 6 active waves out of 10 (not stuck in silence), got {meteor.TotalRounds}");
        Assert.Equal(0, meteor.Core.LastSilenceSynOps);
    }

    [Fact]
    public void TemporalLander_TrainsWellAboveChance_AndNeverStucksInSilence()
    {
        var lander = new TemporalLanderEnvironment { IncludeSilenceWaves = true };
        lander.TrainBatchAndEval(1500, train: true, lr: 0.002f);

        Assert.True(lander.LastEvalK3 >= 0.75,
            $"Expected TemporalLander K=3 >= 0.75, got K3={lander.LastEvalK3:P1}, K1={lander.LastEvalK1:P1}, Shuf={lander.LastEvalShuffle:P1}");
        Assert.True(lander.LastEvalShuffle <= lander.LastEvalK3 - 0.30,
            $"Expected shuffle drop >= 30 pp; K3={lander.LastEvalK3:P1}, Shuf={lander.LastEvalShuffle:P1}");

        lander.ResetBrain(103);
        for (int w = 0; w < 10; w++)
        {
            for (int f = 0; f < TemporalLanderEnvironment.TotalFramesPerWave; f++)
                lander.AdvanceFrame(trainLive: false);
            lander.Reset();
        }
        Assert.True(lander.TotalRounds >= 6, $"Expected >= 6 active drops out of 10, got {lander.TotalRounds}");
        Assert.Equal(0, lander.Core.LastSilenceSynOps);
    }
}
