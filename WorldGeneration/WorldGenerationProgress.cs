
using RealmStudioShapeRenderingLib;

namespace RealmStudioX.WorldGeneration.WorldGeneration;

/// <summary>
/// Describes the current state of realm generation.
/// </summary>
public sealed record WorldGenerationProgress
{
    public WorldGenerationPhase Phase { get; init; }

    public string Message { get; init; } = string.Empty;

    /// <summary>
    /// Number of completed steps in the current phase.
    /// </summary>
    public int CompletedSteps { get; init; }

    /// <summary>
    /// Total number of steps in the current phase.
    /// </summary>
    public int TotalSteps { get; init; }

    /// <summary>
    /// One-based index of the feature currently being generated.
    /// </summary>
    public int? CurrentFeature { get; init; }

    public int? TotalFeatures { get; init; }

    /// <summary>
    /// Completion percentage within the current phase.
    /// Returns zero when the phase has no measurable steps.
    /// </summary>
    public double Percentage =>
        TotalSteps > 0
            ? Math.Clamp(
                CompletedSteps * 100.0 / TotalSteps,
                0.0,
                100.0)
            : 0.0;
}
