
namespace RealmStudioX.WorldGeneration.WorldGeneration;

using RealmStudioShapeRenderingLib;

public static class WorldGenerationPresetDefaults
{
    private readonly record struct PresetValues(
        float OceanCoverage,
        float AverageSurfaceTemperature,
        bool GenerateNorthPolarIcecap,
        bool GenerateSouthPolarIcecap,
        LandformDensity ContinentDensity,
        LandformDensity IslandDensity,
        bool IncludeArchipelagos,
        bool IncludeAtolls);

    public static WorldGenerationSettings Create(WorldGenerationPreset preset)
    {
        var settings = new WorldGenerationSettings();
        Apply(settings, preset);
        return settings;
    }

    public static void Apply(
        WorldGenerationSettings settings,
        WorldGenerationPreset preset)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var defaults = GetDefaults(preset);

        settings.Preset = preset;
        settings.OceanCoverage = defaults.OceanCoverage;
        settings.AverageSurfaceTemperature = defaults.AverageSurfaceTemperature;
        settings.GenerateNorthPolarIcecap = defaults.GenerateNorthPolarIcecap;
        settings.GenerateSouthPolarIcecap = defaults.GenerateSouthPolarIcecap;
        settings.ContinentDensity = defaults.ContinentDensity;
        settings.IslandDensity = defaults.IslandDensity;
        settings.IncludeArchipelagos = defaults.IncludeArchipelagos;
        settings.IncludeAtolls = defaults.IncludeAtolls;
    }

    private static PresetValues GetDefaults(WorldGenerationPreset preset)
    {
        return preset switch
        {
            WorldGenerationPreset.Temperate => new(
                55.0f, 15.0f,
                true, true,
                LandformDensity.Moderate,
                LandformDensity.Moderate,
                true, true),

            WorldGenerationPreset.Tropical => new(
                55.0f, 27.0f,
                false, false,
                LandformDensity.Moderate,
                LandformDensity.Dense,
                true, true),

            WorldGenerationPreset.Desert => new(
                25.0f, 30.0f,
                false, false,
                LandformDensity.Moderate,
                LandformDensity.Sparse,
                false, false),

            WorldGenerationPreset.Arctic => new(
                55.0f, -15.0f,
                true, true,
                LandformDensity.Moderate,
                LandformDensity.Sparse,
                false, false),

            WorldGenerationPreset.LandWorld => new(
                40.0f, 15.0f,
                true, true,
                LandformDensity.Sparse,
                LandformDensity.Sparse,
                true, false),

            WorldGenerationPreset.WaterWorld => new(
                70.0f, 15.0f,
                true, true,
                LandformDensity.Sparse,
                LandformDensity.Dense,
                true, true),

            WorldGenerationPreset.OceanWorld => new(
                85.0f, 15.0f,
                true, true,
                LandformDensity.Sparse,
                LandformDensity.Sparse,
                true, true),

            WorldGenerationPreset.NotSet =>
                throw new ArgumentException(
                    "A world generation preset must be selected.",
                    nameof(preset)),

            _ => throw new ArgumentOutOfRangeException(
                nameof(preset), preset, "Unknown world generation preset.")
        };
    }
}
