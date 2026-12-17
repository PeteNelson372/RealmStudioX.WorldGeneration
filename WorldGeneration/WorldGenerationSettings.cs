namespace RealmStudioX.WorldGeneration.WorldGeneration;

using RealmStudioShapeRenderingLib;

public sealed class WorldGenerationSettings
{
    // Overall preset
    public WorldGenerationPreset Preset { get; set; }
        = WorldGenerationPreset.Temperate;

    // Physical characteristics


    /// <summary>
    /// Percentage of the world surface covered by ocean (0–100).
    /// </summary>
    public float OceanCoverage { get; set; } = 60.0f;

    /// <summary>
    /// Average surface temperature in degrees Celsius.
    /// </summary>
    public float AverageSurfaceTemperature { get; set; } = 15.0f;

    public bool GenerateNorthPolarIcecap { get; set; } = true;

    public bool GenerateSouthPolarIcecap { get; set; } = true;

    // Geography generation preferences
    public LandformDensity ContinentDensity { get; set; }
        = LandformDensity.Moderate;

    public LandformDensity IslandDensity { get; set; }
        = LandformDensity.Moderate;

    public bool IncludeArchipelagos { get; set; } = true;

    public bool IncludeAtolls { get; set; } = true;

    public bool GenerateHeightmap { get; set; } = true;

    // Reproducibility
    public int? Seed { get; set; }
}