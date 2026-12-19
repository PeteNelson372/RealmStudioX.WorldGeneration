
namespace RealmStudioX.WorldGeneration.HeightMapGeneration;

using RealmStudioShapeRenderingLib;
using RealmStudioX.WorldGeneration.WorldGeneration;
using SkiaSharp;

/// <summary>
/// Controls procedural terrain-height generation.
/// Elevation limits are taken from the target MapHeightMap.
/// </summary>
public sealed class HeightMapGenerationSettings
{
    public int? Seed { get; set; }

    /// <summary>
    /// Number of broad terrain features across the shorter map dimension.
    /// </summary>
    public float LargeScaleFeatureCount { get; set; } = 3.0f;

    /// <summary>
    /// Number of medium terrain features across the shorter map dimension.
    /// </summary>
    public float MediumScaleFeatureCount { get; set; } = 9.0f;

    /// <summary>
    /// Number of small terrain features across the shorter map dimension.
    /// </summary>
    public float SmallScaleFeatureCount { get; set; } = 27.0f;

    /// <summary>
    /// Number of fine terrain-detail features across the shorter map dimension.
    /// This adds smaller hills, ridges, and drainage texture without replacing
    /// the broad and medium-scale terrain structure.
    /// </summary>
    public float FineScaleFeatureCount { get; set; } = 64.0f;

    public float LargeScaleWeight { get; set; } = 0.60f;
    public float MediumScaleWeight { get; set; } = 0.28f;
    public float SmallScaleWeight { get; set; } = 0.12f;

    /// <summary>
    /// Positive bias raises the average land elevation.
    /// Applied relative to the configured noise amplitudes.
    /// </summary>
    public float ElevationBias { get; set; } = 0.30f;
}

/// <summary>
/// Generates elevations into a detached buffer.
/// Landform geometry determines which cells are land.
/// </summary>
public static class HeightMapGenerator
{
    private const float CoastlineTolerance = 1.0f;

    // A modest increase to the existing terrain variation. This applies only
    // to the fluctuating noise components; elevation bias and all mountain
    // generation behavior remain unchanged.
    private const float TerrainNoiseStrength = 1.15f;

    /// <summary>
    /// Generates a heightmap into a detached buffer.
    /// The live MapHeightMap is not modified by this method.
    /// </summary>
    public static HeightMapGenerationResult GenerateStaged(
        MapHeightMap heightMap,
        MapLayer landformLayer,
        HeightMapGenerationSettings settings,
        WorldGenerationProgressReporter? progressReporter = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(heightMap);
        ArgumentNullException.ThrowIfNull(landformLayer);
        ArgumentNullException.ThrowIfNull(settings);

        cancellationToken.ThrowIfCancellationRequested();

        float[,] liveElevations = heightMap.HeightMap
            ?? throw new InvalidOperationException(
                "The MapHeightMap must be initialized before terrain generation.");

        int width = liveElevations.GetLength(0);
        int height = liveElevations.GetLength(1);

        if (width <= 0 || height <= 0)
        {
            throw new InvalidOperationException(
                "The heightmap has invalid dimensions.");
        }

        ValidateSettings(settings, heightMap);

        // All work is performed in a detached array. The caller commits
        // this array only after generation completes successfully.
        float[,] elevations = new float[width, height];

        int seed = settings.Seed ?? Random.Shared.Next();

        List<Landform> landforms = [];

        foreach (MapComponent2D shape in landformLayer.Shapes)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (shape is Landform landform && !landform.HitPath.IsEmpty)
                landforms.Add(landform);
        }

        if (landforms.Count == 0)
        {
            progressReporter?.Report(
                WorldGenerationPhase.HeightmapGeneration,
                "No landforms were found; heightmap left at sea level.",
                1,
                1);

            return new HeightMapGenerationResult(elevations, seed);
        }

        int shortDimension = Math.Min(width, height);

        float largeFrequency =
            settings.LargeScaleFeatureCount / shortDimension;

        float mediumFrequency =
            settings.MediumScaleFeatureCount / shortDimension;

        float smallFrequency =
            settings.SmallScaleFeatureCount / shortDimension;

        float fineFrequency =
            settings.FineScaleFeatureCount / shortDimension;

        float totalWeight =
            settings.LargeScaleWeight +
            settings.MediumScaleWeight +
            settings.SmallScaleWeight;

        float largeWeight = settings.LargeScaleWeight / totalWeight;
        float mediumWeight = settings.MediumScaleWeight / totalWeight;
        float smallWeight = settings.SmallScaleWeight / totalWeight;

        progressReporter?.Report(
            WorldGenerationPhase.HeightmapGeneration,
            "Analyzing landforms and generating terrain features.",
            0,
            landforms.Count);

        for (int landformIndex = 0;
             landformIndex < landforms.Count;
             landformIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Landform landform = landforms[landformIndex];

            // ---------------------------------------------------------
            // Stage 1: Analyze landform geometry.
            // ---------------------------------------------------------

            LandformTerrainAnalysisResult analysis =
                LandformTerrainAnalysis.Analyze(
                    landform,
                    width,
                    height,
                    cancellationToken);

            // ---------------------------------------------------------
            // Stage 2: Determine the terrain profile.
            // ---------------------------------------------------------

            LandformTerrainProfile profile =
                LandformTerrainProfile.Create(
                    landform,
                    analysis,
                    width,
                    height,
                    heightMap.MaximumElevation,
                    heightMap.MinimumElevation);

            // ---------------------------------------------------------
            // Stage 3: Construct the complete underlying terrain field.
            // Mountains are deliberately generated only after this field
            // exists, so candidate selection sees the actual terrain.
            // ---------------------------------------------------------

            SKRect bounds = analysis.RasterBounds;
            int left = Math.Max(0, (int)bounds.Left);
            int top = Math.Max(0, (int)bounds.Top);
            int right = Math.Min(width - 1, (int)bounds.Right - 1);
            int bottom = Math.Min(height - 1, (int)bounds.Bottom - 1);
            int localWidth = right - left + 1;
            int localHeight = bottom - top + 1;

            if (localWidth <= 0 || localHeight <= 0)
                continue;

            float[,] baseField = new float[localWidth, localHeight];
            float[,] warpedField = new float[localWidth, localHeight];

            for (int localY = 0; localY < localHeight; localY++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int y = top + localY;
                for (int localX = 0; localX < localWidth; localX++)
                {
                    int x = left + localX;
                    if (!analysis.IsLand(x, y))
                        continue;

                    float coastDistance = analysis.GetDistanceToCoast(x, y);
                    if (analysis.HasCoastline && coastDistance <= CoastlineTolerance)
                        continue;

                    float normalizedCoastDistance = analysis.GetNormalizedCoastDistance(x, y);
                    float baseElevation = EvaluateBaseElevation(normalizedCoastDistance, profile);
                    
                    baseElevation += EvaluateTerrainNoise(
                        x, y, normalizedCoastDistance, profile, settings, seed,
                        largeFrequency, mediumFrequency, smallFrequency, fineFrequency,
                        largeWeight, mediumWeight, smallWeight);

                    baseField[localX, localY] = Math.Clamp(
                        baseElevation, 0f, heightMap.MaximumElevation);
                }
            }

            // ---------------------------------------------------------
            // Stage 4: Find ridge high points and generate mountain
            // parameter sets independently of the legacy feature system.
            // ---------------------------------------------------------

            IReadOnlyList<MountainParameters> mountains =
                MountainParametersGenerator.Generate(
                    baseField, left, top, analysis, profile,
                    CombineSeed(seed, landformIndex), cancellationToken);

            System.Diagnostics.Debug.WriteLine(
                $"Landform {landformIndex + 1}/{landforms.Count}: " +
                $"Type={profile.TerrainType}, Area={analysis.FilledArea:N0}, " +
                $"Mountains={mountains.Count}");

            // ---------------------------------------------------------
            // Stage 5: Warp the original base field. Every mountain is
            // evaluated against the same unmodified source field.
            // ---------------------------------------------------------

            MountainElevationWarper.Apply(
                baseField, warpedField, left, top, analysis, mountains,
                heightMap.MaximumElevation, cancellationToken);

            for (int localY = 0; localY < localHeight; localY++)
            {
                int y = top + localY;
                for (int localX = 0; localX < localWidth; localX++)
                    elevations[left + localX, y] = warpedField[localX, localY];
            }

            progressReporter?.Report(
                WorldGenerationPhase.HeightmapGeneration,
                $"Generating terrain elevations " +
                $"({landformIndex + 1} of {landforms.Count}).",
                landformIndex + 1,
                landforms.Count,
                landformIndex + 1,
                landforms.Count);
        }

        cancellationToken.ThrowIfCancellationRequested();

        progressReporter?.Report(
            WorldGenerationPhase.HeightmapGeneration,
            "Terrain elevation generation complete.",
            landforms.Count,
            landforms.Count,
            landforms.Count,
            landforms.Count);

        return new HeightMapGenerationResult(elevations, seed);
    }


    // =================================================================
    // Terrain envelope
    // =================================================================

    /// <summary>
    /// Produces the broad elevation envelope for a landform.
    ///
    /// The coastline begins at sea level. Elevation rises gradually
    /// toward the interior, but the envelope itself remains relatively
    /// low. Major elevations are supplied by explicit features.
    /// </summary>
    private static float EvaluateBaseElevation(
        float normalizedCoastDistance,
        LandformTerrainProfile profile)
    {
        float inland = Math.Clamp(
            normalizedCoastDistance,
            0f,
            1f);

        float envelope = MathF.Pow(
            inland,
            profile.CoastFalloffExponent);

        return profile.MaximumPeakElevation *
               profile.CoastalElevationFraction *
               envelope;
    }


    // =================================================================
    // Noise
    // =================================================================

    private static float EvaluateTerrainNoise(
        int x,
        int y,
        float normalizedCoastDistance,
        LandformTerrainProfile profile,
        HeightMapGenerationSettings settings,
        int seed,
        float largeFrequency,
        float mediumFrequency,
        float smallFrequency,
        float fineFrequency,
        float largeWeight,
        float mediumWeight,
        float smallWeight)
    {
        float large = ValueNoise(
            x * largeFrequency,
            y * largeFrequency,
            seed,
            0x1A2B3C);

        // Warp the medium and finer coordinates slightly with the broad
        // field. This avoids a visibly regular grid of similarly shaped
        // noise cells and produces more organic terrain regions.
        float warpX = large * 0.22f;
        float warpY = ValueNoise(
            x * largeFrequency,
            y * largeFrequency,
            seed,
            0x1A2B3D) * 0.22f;

        float medium = ValueNoise(
            x * mediumFrequency + warpX,
            y * mediumFrequency + warpY,
            seed,
            0x4D5E6F);

        float small = ValueNoise(
            x * smallFrequency + warpX * 1.8f,
            y * smallFrequency + warpY * 1.8f,
            seed,
            0x718293);

        float fine = ValueNoise(
            x * fineFrequency + warpX * 2.5f,
            y * fineFrequency + warpY * 2.5f,
            seed,
            0x8293A4);

        // A ridged component adds elongated crests and drainage structure
        // rather than relying exclusively on rounded value-noise hills.
        float ridgeSource = ValueNoise(
            x * mediumFrequency * 1.65f + warpX,
            y * mediumFrequency * 1.65f + warpY,
            seed,
            0x93A4B5);

        float ridged = (1f - MathF.Abs(ridgeSource)) * 2f - 1f;

        // Profile amplitudes are fractions of the landform's peak-elevation
        // scale, not raw elevation units. Scale them here; without this
        // multiplication the generated terrain noise is almost invisible.
        float elevationScale = profile.MaximumPeakElevation;

        float largeContribution =
            large * profile.LargeScaleNoiseAmplitude *
            elevationScale * largeWeight;

        float mediumContribution =
            medium * profile.MediumScaleNoiseAmplitude *
            elevationScale * mediumWeight * 1.60f;

        float smallContribution =
            small * profile.SmallScaleNoiseAmplitude *
            elevationScale * smallWeight * 1.70f;

        float fineContribution =
            fine * profile.SmallScaleNoiseAmplitude *
            elevationScale * 0.72f;

        float ridgeContribution =
            ridged * profile.MediumScaleNoiseAmplitude *
            elevationScale * 0.1f;

        //float ridgeContribution = 0f;

        float totalAmplitude = elevationScale * (
            profile.LargeScaleNoiseAmplitude * largeWeight +
            profile.MediumScaleNoiseAmplitude * mediumWeight * 1.42f +
            profile.SmallScaleNoiseAmplitude * smallWeight * 1.48f +
            profile.SmallScaleNoiseAmplitude * 0.56f +
            profile.MediumScaleNoiseAmplitude * 0.48f);

        float noise = (
            largeContribution +
            mediumContribution +
            smallContribution +
            fineContribution +
            ridgeContribution) * TerrainNoiseStrength;

        // Keep the configured average-elevation bias independent of the
        // variation-strength adjustment.
        noise += settings.ElevationBias * totalAmplitude;

        // Preserve a quiet coastline while allowing the interior to have
        // meaningful relief. The square-root ramp avoids a hard transition.
        float inlandFactor = MathF.Sqrt(
            Math.Clamp(normalizedCoastDistance, 0f, 1f));

        return noise * inlandFactor;
    }

    /// <summary>
    /// Smooth, deterministic value noise in the range [-1, 1].
    /// </summary>
    private static float ValueNoise(
        float x,
        float y,
        int seed,
        int salt)
    {
        int x0 = (int)MathF.Floor(x);
        int y0 = (int)MathF.Floor(y);

        int x1 = x0 + 1;
        int y1 = y0 + 1;

        float tx = Fade(x - x0);
        float ty = Fade(y - y0);

        float v00 = HashNoise(x0, y0, seed, salt);
        float v10 = HashNoise(x1, y0, seed, salt);
        float v01 = HashNoise(x0, y1, seed, salt);
        float v11 = HashNoise(x1, y1, seed, salt);

        float top = Lerp(v00, v10, tx);
        float bottom = Lerp(v01, v11, tx);

        return Lerp(top, bottom, ty);
    }

    private static float HashNoise(
        int x,
        int y,
        int seed,
        int salt)
    {
        unchecked
        {
            uint hash = (uint)seed;

            hash ^= (uint)x * 0x9E3779B9u;
            hash = RotateLeft(hash, 13);
            hash ^= (uint)y * 0x85EBCA6Bu;
            hash ^= (uint)salt * 0xC2B2AE35u;

            hash ^= hash >> 16;
            hash *= 0x7FEB352Du;
            hash ^= hash >> 15;
            hash *= 0x846CA68Bu;
            hash ^= hash >> 16;

            return (hash / (float)uint.MaxValue) * 2f - 1f;
        }
    }

    private static uint RotateLeft(uint value, int count) =>
        (value << count) | (value >> (32 - count));

    private static float Fade(float value) =>
        value * value * value *
        (value * (value * 6f - 15f) + 10f);

    private static float Lerp(float a, float b, float t) =>
        a + ((b - a) * t);

    // =================================================================
    // Seed handling
    // =================================================================

    /// <summary>
    /// Produces a stable, independent seed for each landform.
    /// </summary>
    private static int CombineSeed(int seed, int index)
    {
        unchecked
        {
            uint value = (uint)seed;

            value ^= (uint)(index + 1) * 0x9E3779B9u;

            value ^= value >> 16;
            value *= 0x7FEB352Du;
            value ^= value >> 15;
            value *= 0x846CA68Bu;
            value ^= value >> 16;

            return (int)value;
        }
    }

    // =================================================================
    // Validation
    // =================================================================

    private static void ValidateSettings(
        HeightMapGenerationSettings settings,
        MapHeightMap heightMap)
    {
        if (!float.IsFinite(heightMap.MinimumElevation) ||
            !float.IsFinite(heightMap.MaximumElevation) ||
            heightMap.MinimumElevation > 0f ||
            heightMap.MaximumElevation <= 0f ||
            heightMap.MinimumElevation >= heightMap.MaximumElevation)
        {
            throw new ArgumentException(
                "The heightmap elevation range is invalid.");
        }

        if (!IsPositiveFinite(settings.LargeScaleFeatureCount) ||
            !IsPositiveFinite(settings.MediumScaleFeatureCount) ||
            !IsPositiveFinite(settings.SmallScaleFeatureCount) ||
            !IsPositiveFinite(settings.FineScaleFeatureCount))
        {
            throw new ArgumentOutOfRangeException(
                nameof(settings),
                "Noise feature counts must be finite and greater than zero.");
        }

        if (!IsNonNegativeFinite(settings.LargeScaleWeight) ||
            !IsNonNegativeFinite(settings.MediumScaleWeight) ||
            !IsNonNegativeFinite(settings.SmallScaleWeight) ||
            settings.LargeScaleWeight +
            settings.MediumScaleWeight +
            settings.SmallScaleWeight <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(settings),
                "At least one finite, positive noise weight is required.");
        }

        if (!float.IsFinite(settings.ElevationBias) ||
            settings.ElevationBias < -1f ||
            settings.ElevationBias > 1f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(settings.ElevationBias),
                "Elevation bias must be between -1 and 1.");
        }
    }

    private static bool IsPositiveFinite(float value) =>
        float.IsFinite(value) && value > 0f;

    private static bool IsNonNegativeFinite(float value) =>
        float.IsFinite(value) && value >= 0f;

    // =================================================================
    // Compatibility generation helper
    // =================================================================

    /// <summary>
    /// Generates directly into the live heightmap.
    /// World generation should normally use GenerateStaged instead.
    /// </summary>
    public static int Generate(
        MapHeightMap heightMap,
        MapLayer landformLayer,
        HeightMapGenerationSettings settings,
        WorldGenerationProgressReporter? progressReporter = null,
        CancellationToken cancellationToken = default)
    {
        HeightMapGenerationResult result = GenerateStaged(
            heightMap,
            landformLayer,
            settings,
            progressReporter,
            cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        float[,] destination = heightMap.HeightMap
            ?? throw new InvalidOperationException(
                "The MapHeightMap must be initialized before terrain generation.");

        if (destination.GetLength(0) != result.Elevations.GetLength(0) ||
            destination.GetLength(1) != result.Elevations.GetLength(1))
        {
            throw new InvalidOperationException(
                "The generated heightmap dimensions do not match the target heightmap.");
        }

        Array.Copy(
            result.Elevations,
            destination,
            result.Elevations.Length);

        heightMap.InvalidateContours();

        return result.Seed;
    }
}

/// <summary>
/// Completed heightmap data ready to be committed to a MapHeightMap.
/// </summary>
public sealed class HeightMapGenerationResult
{
    public float[,] Elevations { get; }
    public int Seed { get; }

    public HeightMapGenerationResult(
        float[,] elevations,
        int seed)
    {
        Elevations = elevations
            ?? throw new ArgumentNullException(nameof(elevations));

        Seed = seed;
    }
}
