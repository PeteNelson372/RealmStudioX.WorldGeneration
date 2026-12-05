
namespace RealmStudioX.WorldGeneration.LandformGeneration;

using SkiaSharp;

/// <summary>
/// Describes the structural centerlines of a generated landform.
/// </summary>
public sealed class LandformSkeleton
{
    public SKRect Bounds { get; }

    public int Seed { get; }

    public IReadOnlyList<LandformSkeletonBranch> Branches { get; }

    internal LandformSkeleton(
        SKRect bounds,
        int seed,
        IReadOnlyList<LandformSkeletonBranch> branches)
    {
        ArgumentNullException.ThrowIfNull(branches);

        Bounds = bounds;
        Seed = seed;
        Branches = branches;
    }
}
