
using RealmStudioShapeRenderingLib;

namespace RealmStudioX.WorldGeneration.WorldGeneration;

/// <summary>
/// Provides a consistent mechanism for reporting progress
/// throughout the realm-generation pipeline.
/// </summary>
public sealed class WorldGenerationProgressReporter
{
    private readonly IProgress<WorldGenerationProgress>? _progress;

    public WorldGenerationProgressReporter(
        IProgress<WorldGenerationProgress>? progress)
    {
        _progress = progress;
    }

    public void Report(
        WorldGenerationPhase phase,
        string message,
        int completedSteps = 0,
        int totalSteps = 0,
        int? currentFeature = null,
        int? totalFeatures = null)
    {
        if (totalSteps < 0)
            throw new ArgumentOutOfRangeException(nameof(totalSteps));

        if (completedSteps < 0 || completedSteps > totalSteps)
            throw new ArgumentOutOfRangeException(nameof(completedSteps));

        _progress?.Report(new WorldGenerationProgress
        {
            Phase = phase,
            Message = message,
            CompletedSteps = completedSteps,
            TotalSteps = totalSteps,
            CurrentFeature = currentFeature,
            TotalFeatures = totalFeatures
        });
    }
}
