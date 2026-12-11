
namespace RealmStudioX.WorldGeneration.WorldGeneration;

using SkiaSharp;

/// <summary>
/// Describes the geography allocated for a generated world.
/// The plan owns no generated geometry; it only describes intended features.
/// </summary>
public sealed class WorldGenerationPlan
{
    public int Seed { get; }

    public SKRect MapBounds { get; }

    public float TargetLandArea { get; }

    public IReadOnlyList<WorldFeatureRectangle> FeatureRectangles { get; }

    public int ContinentCount =>
        FeatureRectangles.Count(f => f.Type == WorldFeatureType.Continent);

    public int IslandCount =>
        FeatureRectangles.Count(f => f.Type == WorldFeatureType.Island);

    public int ArchipelagoCount =>
        FeatureRectangles.Count(f => f.Type == WorldFeatureType.Archipelago);

    public int AtollCount =>
        FeatureRectangles.Count(f => f.Type == WorldFeatureType.Atoll);

    public int IcecapCount =>
        FeatureRectangles.Count(f => f.Type is
            WorldFeatureType.NorthernIcecap or
            WorldFeatureType.SouthernIcecap);

    internal WorldGenerationPlan(
        int seed,
        SKRect mapBounds,
        float targetLandArea,
        IReadOnlyList<WorldFeatureRectangle> featureRectangles)
    {
        Seed = seed;
        MapBounds = mapBounds;
        TargetLandArea = targetLandArea;
        FeatureRectangles = [.. featureRectangles];
    }
}

public enum WorldFeatureType
{
    NorthernIcecap,
    SouthernIcecap,
    Continent,
    Island,
    Archipelago,
    Atoll
}

/// <summary>
/// The allocation and placement for one planned world feature.
/// </summary>
public sealed class WorldFeatureRectangle
{
    public WorldFeatureType Type { get; set; }

    public SKRect Bounds { get; set; }
    public int Seed { get; set; } = 0;
}