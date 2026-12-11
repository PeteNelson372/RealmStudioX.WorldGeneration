
namespace RealmStudioX.WorldGeneration.WorldGeneration;

using RealmStudioX.WorldGeneration.LandformGeneration;
using SkiaSharp;

/// <summary>
/// Contains the generated geography and metadata for a world.
/// The result owns all contained landform geometry and must be disposed.
/// </summary>
public sealed class WorldGenerationResult : IDisposable
{
    private bool _disposed;

    public IReadOnlyList<LandformGenerationResult> Landforms { get; }

    /// <summary>
    /// The original rectangles allocated for each world feature.
    /// These are the rectangles passed to the geometry generators.
    /// </summary>
    public IReadOnlyList<WorldFeatureRectangle> FeatureRectangles { get; }

    public SKRect Bounds = SKRect.Empty;

    public int Seed { get; }

    internal WorldGenerationResult(
        IReadOnlyList<LandformGenerationResult> landforms,
        IReadOnlyList<WorldFeatureRectangle> featureRectangles,
        int seed)
    {
        ArgumentNullException.ThrowIfNull(landforms);
        ArgumentNullException.ThrowIfNull(featureRectangles);

        Landforms = [.. landforms];
        FeatureRectangles = [.. featureRectangles];

        Seed = seed;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        foreach (LandformGenerationResult landform in Landforms)
            landform.Dispose();

        _disposed = true;
    }
}
