
using SkiaSharp;

namespace RealmStudioX.WorldGeneration.LandformGeneration;

/// <summary>
/// Contains the individual landforms produced by a group generator.
/// The result owns all contained LandformGenerationResult instances
/// and must be disposed.
/// </summary>
public sealed class LandformGroupGenerationResult : IDisposable
{
    public IReadOnlyList<LandformGenerationResult> Landforms { get; }
    public SKRect Bounds { get; set; } = SKRect.Empty;

    public int Seed { get; }

    internal LandformGroupGenerationResult(
        IReadOnlyList<LandformGenerationResult> landforms,
        int seed)
    {
        ArgumentNullException.ThrowIfNull(landforms);

        if (landforms.Count == 0)
            throw new ArgumentException(
                "A landform group must contain at least one landform.",
                nameof(landforms));

        Landforms = landforms;
        Seed = seed;
    }

    public void Dispose()
    {
        foreach (LandformGenerationResult landform in Landforms)
            landform.Dispose();
    }
}
