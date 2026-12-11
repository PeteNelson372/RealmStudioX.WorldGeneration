namespace RealmStudioX.WorldGeneration.WorldGeneration;

using RealmStudioX.WorldGeneration.LandformGeneration;

public enum WorldRegionType
{
    NorthernIcecap,
    SouthernIcecap,
    Continent,
    Island
}

public sealed record WorldRegion(
    WorldRegionType Type,
    LandformGenerationArea Area);

public sealed class WorldRegionLayout
{
    public IReadOnlyList<WorldRegion> Regions { get; }

    public int Seed { get; }

    public int ContinentCount =>
        Regions.Count(r => r.Type == WorldRegionType.Continent);

    public int IslandCount =>
        Regions.Count(r => r.Type == WorldRegionType.Island);

    public int IcecapCount =>
        Regions.Count(r =>
            r.Type is WorldRegionType.NorthernIcecap
                or WorldRegionType.SouthernIcecap);

    internal WorldRegionLayout(
        IReadOnlyList<WorldRegion> regions,
        int seed)
    {
        Regions = [.. regions];
        Seed = seed;
    }
}