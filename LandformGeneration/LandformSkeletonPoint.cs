
namespace RealmStudioX.WorldGeneration.LandformGeneration;

using SkiaSharp;

/// <summary>
/// A sampled point along a landform skeleton branch.
/// HalfWidth describes the local radius of the branch.
/// </summary>
public readonly record struct LandformSkeletonPoint(
    SKPoint Position,
    float HalfWidth);
