using System;

namespace NeuroLab.Games;

public enum NeuromorphicPackageKind
{
    Core,
    Tasks,
    Recurrent,
    Convolutional,
    Reservoir,
    EventCore,
    Temporal
}

public sealed record StepOutcome(
    float Reward,
    bool EpisodeEnded,
    bool IsSuccess,
    double Score);

public interface IGameEnvironment
{
    string Id { get; }
    string DisplayName { get; }
    string Description { get; }
    int InputDim { get; }
    int OutputDim { get; }
    string[] InputLabels { get; }
    string[] ActionLabels { get; }

    double CurrentScore { get; }
    int StepCount { get; }
    bool IsEpisodeOver { get; }

    void Reset(int? seed = null);
    float[] GetState();
    StepOutcome Step(int action);

    /// <summary>
    /// Optional teacher/oracle target vector in [0, 1] for supervised/guided bootstrapping.
    /// Returns null if no oracle is applicable.
    /// </summary>
    float[]? GetOracleTarget();

    /// <summary>
    /// Corresponding 103KNN.Neuromorphic NuGet package used by this game environment.
    /// </summary>
    NeuromorphicPackageKind PackageKind => NeuromorphicPackageKind.Core;
}
