namespace RealmStudioX.WorldGeneration.HeightMapGeneration;

using RealmStudioShapeRenderingLib;

/// <summary>
/// Describes the terrain characteristics that a landform can support.
/// This class does not generate elevations; it supplies parameters to
/// the subsequent elevation-feature and terrain-field stages.
/// </summary>
public sealed class LandformTerrainProfile
{
    public LandformTerrainType TerrainType { get; }

    /// <summary>
    /// Relative geometric size, from approximately 0 to 1.
    /// Derived from filled area and maximum interior distance.
    /// </summary>
    public float SizeFactor { get; }

    /// <summary>
    /// Upper limit for major elevation-feature peaks.
    /// This is a ceiling, not the expected peak elevation.
    /// </summary>
    public float MaximumPeakElevation { get; }

    public int MinimumMajorFeatureCount { get; }

    public int MaximumMajorFeatureCount { get; }

    /// <summary>
    /// Controls how quickly the broad terrain envelope rises inland.
    /// </summary>
    public float CoastFalloffExponent { get; }

    /// <summary>
    /// Maximum elevation contribution of the broad coastal envelope,
    /// expressed as a fraction of MaximumPeakElevation.
    /// </summary>
    public float CoastalElevationFraction { get; }

    public float LargeScaleNoiseAmplitude { get; }

    public float MediumScaleNoiseAmplitude { get; }

    public float SmallScaleNoiseAmplitude { get; }

    /// <summary>
    /// Probability of generating a below-sea-level feature.
    /// </summary>
    public float DepressionProbability { get; }

    /// <summary>
    /// Maximum depth of a generated depression, in map elevation units.
    /// </summary>
    public float MaximumDepressionDepth { get; }

    public float FilledArea { get; }

    public float MaximumInteriorDistance { get; }

    private LandformTerrainProfile(
        LandformTerrainType terrainType,
        float sizeFactor,
        float maximumPeakElevation,
        int minimumMajorFeatureCount,
        int maximumMajorFeatureCount,
        float coastFalloffExponent,
        float coastalElevationFraction,
        float largeScaleNoiseAmplitude,
        float mediumScaleNoiseAmplitude,
        float smallScaleNoiseAmplitude,
        float depressionProbability,
        float maximumDepressionDepth,
        float filledArea,
        float maximumInteriorDistance)
    {
        TerrainType = terrainType;
        SizeFactor = sizeFactor;
        MaximumPeakElevation = maximumPeakElevation;
        MinimumMajorFeatureCount = minimumMajorFeatureCount;
        MaximumMajorFeatureCount = maximumMajorFeatureCount;
        CoastFalloffExponent = coastFalloffExponent;
        CoastalElevationFraction = coastalElevationFraction;
        LargeScaleNoiseAmplitude = largeScaleNoiseAmplitude;
        MediumScaleNoiseAmplitude = mediumScaleNoiseAmplitude;
        SmallScaleNoiseAmplitude = smallScaleNoiseAmplitude;
        DepressionProbability = depressionProbability;
        MaximumDepressionDepth = maximumDepressionDepth;
        FilledArea = filledArea;
        MaximumInteriorDistance = maximumInteriorDistance;
    }

    public static LandformTerrainProfile Create(
        Landform landform,
        LandformTerrainAnalysisResult analysis,
        int mapWidth,
        int mapHeight,
        float configuredMaximumElevation,
        float configuredMinimumElevation)
    {
        ArgumentNullException.ThrowIfNull(landform);
        ArgumentNullException.ThrowIfNull(analysis);

        if (mapWidth <= 0 || mapHeight <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(mapWidth),
                "Map dimensions must be positive.");

        if (!float.IsFinite(configuredMaximumElevation) ||
            configuredMaximumElevation <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(configuredMaximumElevation));
        }

        if (!float.IsFinite(configuredMinimumElevation) ||
            configuredMinimumElevation > 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(configuredMinimumElevation));
        }

        float filledArea = analysis.FilledArea;
        float maximumInteriorDistance =
            analysis.MaximumInteriorDistance;

        float sizeFactor = CalculateSizeFactor(
            filledArea,
            maximumInteriorDistance,
            mapWidth,
            mapHeight);

        // These values describe the relative terrain character of
        // each classification. Geometric size subsequently refines
        // the peak ceiling and feature count.
        float typePeakFraction;
        int baseMinimumFeatures;
        int baseMaximumFeatures;
        float coastExponent;
        float coastalFraction;
        float largeNoise;
        float mediumNoise;
        float smallNoise;
        float depressionProbability;

        switch (landform.TerrainType)
        {
            case LandformTerrainType.Continent:
                typePeakFraction = 0.78f;
                baseMinimumFeatures = 2;
                baseMaximumFeatures = 8;
                coastExponent = 1.35f;
                coastalFraction = 0.08f;
                largeNoise = 0.090f;
                mediumNoise = 0.050f;
                smallNoise = 0.020f;
                depressionProbability = 0.025f;
                break;

            case LandformTerrainType.Island:
                typePeakFraction = 0.70f;
                baseMinimumFeatures = 1;
                baseMaximumFeatures = 4;
                coastExponent = 1.55f;
                coastalFraction = 0.06f;
                largeNoise = 0.070f;
                mediumNoise = 0.040f;
                smallNoise = 0.016f;
                depressionProbability = 0.015f;
                break;

            case LandformTerrainType.ArchipelagoIsland:
                typePeakFraction = 0.70f;
                baseMinimumFeatures = 0;
                baseMaximumFeatures = 2;
                coastExponent = 1.65f;
                coastalFraction = 0.045f;
                largeNoise = 0.055f;
                mediumNoise = 0.030f;
                smallNoise = 0.012f;
                depressionProbability = 0.010f;
                break;

            case LandformTerrainType.CoastalIsland:
                typePeakFraction = 0.70f;
                baseMinimumFeatures = 0;
                baseMaximumFeatures = 2;
                coastExponent = 1.65f;
                coastalFraction = 0.04f;
                largeNoise = 0.045f;
                mediumNoise = 0.025f;
                smallNoise = 0.010f;
                depressionProbability = 0.005f;
                break;

            case LandformTerrainType.AtollIsland:
                typePeakFraction = 0.18f;
                baseMinimumFeatures = 0;
                baseMaximumFeatures = 1;
                coastExponent = 1.8f;
                coastalFraction = 0.025f;
                largeNoise = 0.020f;
                mediumNoise = 0.012f;
                smallNoise = 0.006f;
                depressionProbability = 0.001f;
                break;

            case LandformTerrainType.NorthernIcecap:
            case LandformTerrainType.SouthernIcecap:
                typePeakFraction = 0.12f;
                baseMinimumFeatures = 0;
                baseMaximumFeatures = 3;
                coastExponent = 1.25f;
                coastalFraction = 0.10f;
                largeNoise = 0.025f;
                mediumNoise = 0.015f;
                smallNoise = 0.006f;
                depressionProbability = 0.005f;
                break;

            case LandformTerrainType.Unclassified:
            default:
                // A conservative general-purpose profile. This keeps
                // older or manually created landforms usable.
                typePeakFraction = 0.45f;
                baseMinimumFeatures = 1;
                baseMaximumFeatures = 3;
                coastExponent = 1.5f;
                coastalFraction = 0.05f;
                largeNoise = 0.055f;
                mediumNoise = 0.030f;
                smallNoise = 0.012f;
                depressionProbability = 0.010f;
                break;
        }

        float maximumPeakElevation =
            configuredMaximumElevation *
            typePeakFraction *
            sizeFactor;

        if (landform.TerrainType == LandformTerrainType.AtollIsland)
        {
            // Atolls remain low-lying, but larger atolls can support
            // somewhat greater elevation variation.
            float atollHeightCap =
                300f + 700f * sizeFactor;

            maximumPeakElevation = Math.Min(
                maximumPeakElevation,
                atollHeightCap);
        }

        maximumPeakElevation = Math.Clamp(
            maximumPeakElevation,
            0f,
            configuredMaximumElevation);

        int minimumFeatures = Math.Max(
            0,
            (int)MathF.Floor(baseMinimumFeatures * sizeFactor));

        int maximumFeatures = Math.Max(
            minimumFeatures,
            (int)MathF.Ceiling(baseMaximumFeatures * sizeFactor));

        maximumFeatures = Math.Max(
            minimumFeatures,
            maximumFeatures);

        float maximumDepressionDepth = Math.Min(
            500f,
            MathF.Abs(configuredMinimumElevation));

        return new LandformTerrainProfile(
            landform.TerrainType,
            sizeFactor,
            maximumPeakElevation,
            minimumFeatures,
            maximumFeatures,
            coastExponent,
            coastalFraction,
            largeNoise,
            mediumNoise,
            smallNoise,
            depressionProbability,
            maximumDepressionDepth,
            filledArea,
            maximumInteriorDistance);
    }

    private static float CalculateSizeFactor(
        float filledArea,
        float maximumInteriorDistance,
        int mapWidth,
        int mapHeight)
    {
        float shortDimension = Math.Min(mapWidth, mapHeight);

        if (filledArea <= 0f ||
            maximumInteriorDistance <= 0f)
        {
            return 0.01f;
        }

        float areaRatio =
            MathF.Sqrt(filledArea) / shortDimension;

        float interiorRatio =
            maximumInteriorDistance / shortDimension;

        // Normalize against larger reference dimensions so that
        // substantial landforms do not immediately saturate at 1.
        float areaScale = Math.Clamp(
            areaRatio / 0.35f,
            0f,
            1f);

        float interiorScale = Math.Clamp(
            interiorRatio / 0.18f,
            0f,
            1f);

        // Combine both measurements. The geometric mean prevents
        // a large but very narrow landform from receiving an
        // excessively large size factor.
        float sizeFactor = MathF.Sqrt(
            areaScale * interiorScale);

        return Math.Clamp(sizeFactor, 0.01f, 1f);
    }
}