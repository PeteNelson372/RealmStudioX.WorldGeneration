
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
            // Stage 3: Generate explicit elevation features.
            // ---------------------------------------------------------

            ElevationFeatureGenerationResult featureGeneration =
                ElevationFeatureGenerator.GenerateDetailed(
                    analysis,
                    profile,
                    CombineSeed(seed, landformIndex),
                    cancellationToken);

            IReadOnlyList<ElevationFeature> features =
                featureGeneration.Features;

            // MountainBeltSegments is retained in the result type for
            // compatibility, but range terrain is now entirely composed
            // of individual MountainFeature instances.
            cancellationToken.ThrowIfCancellationRequested();

            SKRect bounds = analysis.RasterBounds;

            int left = Math.Max(0, (int)bounds.Left);
            int top = Math.Max(0, (int)bounds.Top);
            int right = Math.Min(width - 1, (int)bounds.Right - 1);
            int bottom = Math.Min(height - 1, (int)bounds.Bottom - 1);

            System.Diagnostics.Debug.WriteLine(
                $"Landform {landformIndex + 1}/{landforms.Count}: " +
                $"Type={profile.TerrainType}, " +
                $"Area={analysis.FilledArea:N0}, " +
                $"SizeFactor={profile.SizeFactor:F3}, " +
                $"MaximumInteriorDistance={analysis.MaximumInteriorDistance:F1}, " +
                $"MaximumPeak={profile.MaximumPeakElevation:F0}, " +
                $"GeneratedFeatures={features.Count}");

            foreach (ElevationFeature feature in features)
            {
                cancellationToken.ThrowIfCancellationRequested();

                System.Diagnostics.Debug.WriteLine(
                    $"  Elevation feature: {feature.GetType().Name}");
            }

            // ---------------------------------------------------------
            // Stage 4: Construct the elevation field.
            // ---------------------------------------------------------

            for (int y = top; y <= bottom; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                for (int x = left; x <= right; x++)
                {
                    if (!analysis.IsLand(x, y))
                        continue;

                    float coastDistance =
                        analysis.GetDistanceToCoast(x, y);

                    float normalizedCoastDistance =
                        analysis.GetNormalizedCoastDistance(x, y);

                    // Keep the immediate coastline at sea level.
                    if (analysis.HasCoastline &&
                        coastDistance <= CoastlineTolerance)
                    {
                        elevations[x, y] = 0f;
                        continue;
                    }

                    // -------------------------------------------------
                    // A. Broad terrain elevation envelope.
                    // -------------------------------------------------

                    float baseElevation =
                        EvaluateBaseElevation(
                            normalizedCoastDistance,
                            profile);

                    // -------------------------------------------------
                    // B. Add natural terrain variation to the underlying
                    // landform before placing explicit features. This makes
                    // mountains, plateaus, and highlands rise out of terrain
                    // that already has its own hills and valleys.
                    // -------------------------------------------------

                    float terrainNoise =
                        EvaluateTerrainNoise(
                            x,
                            y,
                            normalizedCoastDistance,
                            profile,
                            settings,
                            seed,
                            largeFrequency,
                            mediumFrequency,
                            smallFrequency,
                            fineFrequency,
                            largeWeight,
                            mediumWeight,
                            smallWeight);

                    baseElevation += terrainNoise;

                    // -------------------------------------------------
                    // C. Explicit elevation features.
                    // -------------------------------------------------

                    EvaluateElevationFeatures(
                        features,
                        x,
                        y,
                        out float featureElevation,
                        out float depressionElevation,
                        out float directionalTerrainRelief);

                    // -------------------------------------------------
                    // D. Combine and constrain the elevation.
                    // -------------------------------------------------

                    float elevation =
                        baseElevation +
                        featureElevation +
                        depressionElevation +
                        directionalTerrainRelief;

                    // Depression features are temporarily disabled. Keep all
                    // land elevations at or above sea level while retaining
                    // signed valley relief that cuts into surrounding terrain.
                    elevation = Math.Clamp(
                        elevation,
                        0f,
                        heightMap.MaximumElevation);

                    elevations[x, y] = elevation;
                }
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
    // Explicit elevation feature evaluation
    // =================================================================

    /// <summary>
    /// Evaluates every generated feature at one world coordinate.
    ///
    /// Positive features are combined using their maximum contribution
    /// rather than simply added together. This prevents overlapping
    /// mountain systems from producing unrealistically high elevations.
    ///
    /// Depression contributions are accumulated separately.
    /// </summary>
    private static void EvaluateElevationFeatures(
        IReadOnlyList<ElevationFeature> features,
        int x,
        int y,
        out float positiveElevation,
        out float depressionElevation,
        out float directionalTerrainRelief)
    {
        float otherPositiveElevation = 0f;
        float mountainEnvelopeElevation = 0f;
        float mountainPeakElevation = 0f;
        float individualMountainRelief = 0f;
        float maximumMountainPeak = 0f;
        depressionElevation = 0f;

        for (int i = 0; i < features.Count; i++)
        {
            ElevationFeature feature = features[i];

            // DepressionFeature generation/evaluation is intentionally
            // disabled while basin placement and shaping are being revised.
            if (feature is DepressionFeature)
                continue;

            if (feature is MountainRangeEnvelopeFeature envelope)
            {
                mountainEnvelopeElevation = Math.Max(
                    mountainEnvelopeElevation,
                    EvaluateMountainRangeEnvelope(envelope, x, y));
                continue;
            }

            if (feature is MountainFeature mountain)
            {
                mountainPeakElevation = Math.Max(
                    mountainPeakElevation,
                    EvaluateMountain(mountain, x, y, i));
                individualMountainRelief +=
                    EvaluateIndividualMountainTerrainRelief(
                        mountain,
                        x,
                        y,
                        i);
                maximumMountainPeak = Math.Max(
                    maximumMountainPeak,
                    mountain.PeakElevation);
                continue;
            }

            otherPositiveElevation = Math.Max(
                otherPositiveElevation,
                EvaluatePositiveFeature(feature, x, y, i));
        }

        // Mountain ranges are made from individual mountains and hills.
        // There is no continuous raised belt or separate foreland field:
        // each feature contributes through the same mountain evaluator.
        positiveElevation = mountainEnvelopeElevation + Math.Max(
            otherPositiveElevation,
            mountainPeakElevation);

        float mountainReliefLimit = maximumMountainPeak * 0.075f;
        individualMountainRelief = Math.Clamp(
            individualMountainRelief,
            -mountainReliefLimit,
            mountainReliefLimit);

        directionalTerrainRelief = individualMountainRelief;
    }

    private static float EvaluateMountainRangeEnvelope(
        MountainRangeEnvelopeFeature envelope,
        float x,
        float y)
    {
        if (envelope.Spine.Count < 2 || envelope.HalfWidth <= 0f ||
            !envelope.Bounds.Contains(x, y))
            return 0f;

        float distance = DistanceToPolyline(
            new SKPoint(x, y), envelope.Spine);
        float normalized = distance / envelope.HalfWidth;
        if (normalized >= 1f)
            return 0f;

        // Smoothstep falloff has zero contribution at the exact outer edge.
        float t = 1f - normalized;
        float falloff = t * t * (3f - 2f * t);

        // Keep the envelope perfectly smooth for this evaluation pass.
        // Noise is intentionally disabled until the spine and principal
        // mountain shapes have been approved.
        return envelope.MaximumElevation * falloff;
    }

    private static float DistanceToPolyline(
        SKPoint point, IReadOnlyList<SKPoint> polyline)
    {
        float closestSquared = float.MaxValue;
        for (int i = 0; i < polyline.Count - 1; i++)
        {
            SKPoint a = polyline[i];
            SKPoint b = polyline[i + 1];
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            float lengthSquared = dx * dx + dy * dy;
            float t = lengthSquared > 0f
                ? Math.Clamp(((point.X - a.X) * dx + (point.Y - a.Y) * dy) / lengthSquared, 0f, 1f)
                : 0f;
            float ox = point.X - (a.X + dx * t);
            float oy = point.Y - (a.Y + dy * t);
            closestSquared = Math.Min(closestSquared, ox * ox + oy * oy);
        }
        return MathF.Sqrt(closestSquared);
    }

    private static float EvaluatePositiveFeature(
        ElevationFeature feature,
        float x,
        float y,
        int featureIndex)
    {
        switch (feature)
        {
            case MountainFeature mountain:
                return EvaluateMountain(
                    mountain,
                    x,
                    y,
                    featureIndex);

            case PlateauFeature plateau:
                return EvaluatePlateau(
                    plateau,
                    x,
                    y,
                    featureIndex);

            case HighlandFeature highland:
                // This also handles IcecapHighlandFeature and
                // AtollHighlandFeature, which derive from HighlandFeature.
                return EvaluateHighland(
                    highland,
                    x,
                    y,
                    featureIndex);

            default:
                return 0f;
        }
    }

    // -------------------------------------------------------------
    // Mountain belt
    // -------------------------------------------------------------

    private static float EvaluateIndividualMountainTerrainRelief(
        MountainFeature mountain,
        float x,
        float y,
        int featureIndex)
    {
        if (mountain.RadiusX <= 0f || mountain.RadiusY <= 0f ||
            mountain.PeakElevation <= 0f)
        {
            return 0f;
        }

        float dx = x - mountain.Center.X;
        float dy = y - mountain.Center.Y;
        float cos = MathF.Cos(mountain.RotationRadians);
        float sin = MathF.Sin(mountain.RotationRadians);
        float localX = dx * cos + dy * sin;
        float localY = -dx * sin + dy * cos;
        float nx = localX / mountain.RadiusX;
        float ny = localY / mountain.RadiusY;
        float radial = MathF.Sqrt(nx * nx + ny * ny) /
            Math.Max(1f, mountain.FoothillRadiusMultiplier);

        if (radial < 0.22f || radial >= 1.05f)
            return 0f;

        float angle = MathF.Atan2(ny, nx);
        int lobeCount = 5 + (int)(Math.Abs(mountain.PeakElevation * 1000f) % 4f);
        float warp = ValueNoise(
            x * 0.004f,
            y * 0.004f,
            featureIndex * 7919 + 0x31A7,
            0xC93E5B) * 0.8f;
        // Polar-domain warped noise produces irregular mountain spurs.
        // The previous angular sine functions created evenly spaced,
        // flower-like ridges around the mountain foothills.
        float angularCoordinate =
            angle * lobeCount / MathF.Tau;

        float radialCoordinate = radial * 4.2f;

        float spurNoise = ValueNoise(
            angularCoordinate + warp * 0.65f,
            radialCoordinate + warp * 0.28f,
            featureIndex * 7919 + 0x31A7,
            0xD17C4B);

        float secondarySpurNoise = ValueNoise(
            angularCoordinate * 1.73f - warp * 0.42f,
            radialCoordinate * 1.38f + warp,
            featureIndex * 7919 + 0x31A7,
            0xE28D5C);

        float innerFade = SmoothStep(0.22f, 0.48f, radial);
        float outerFade = 1f - SmoothStep(0.78f, 1.05f, radial);
        float amplitude = mountain.PeakElevation * 0.065f;
        float spurPattern = spurNoise * 0.72f +
                            secondarySpurNoise * 0.28f;

        return spurPattern * amplitude * innerFade * outerFade;
    }

    private static float SmoothStep(float edge0, float edge1, float value)
    {
        float t = Math.Clamp((value - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>
    /// A rounded dome profile for the mountain-belt backbone. The
    /// exponential curve has no flat central shelf and reaches zero
    /// smoothly at the outer foothill boundary.
    /// </summary>
    private static float EvaluateMountain(
        MountainFeature mountain,
        float x,
        float y,
        int featureIndex)
    {
        if (mountain.RadiusX <= 0f ||
            mountain.RadiusY <= 0f ||
            mountain.PeakElevation <= 0f)
        {
            return 0f;
        }

        // RadiusX/RadiusY describe the central mountain body. The
        // foothills extend well beyond that body, creating a broad
        // transition into the surrounding terrain.
        float foothillRadiusMultiplier =
            Math.Max(1f, mountain.FoothillRadiusMultiplier);

        float coreRadius = GetIrregularEllipseRadius(
            x,
            y,
            mountain.Center,
            mountain.RadiusX,
            mountain.RadiusY,
            mountain.RotationRadians,
            mountain.ShapeIrregularity,
            featureIndex);

        // Apply a gentle directional asymmetry. The preferred direction
        // is deterministic for this feature, so a fixed seed produces
        // the same mountain shape.
        float dx = x - mountain.Center.X;
        float dy = y - mountain.Center.Y;

        float cos = MathF.Cos(mountain.RotationRadians);
        float sin = MathF.Sin(mountain.RotationRadians);

        float localX = dx * cos + dy * sin;
        float localY = -dx * sin + dy * cos;

        float angle = MathF.Atan2(
            localY / mountain.RadiusY,
            localX / mountain.RadiusX);

        // SlopeDirectionRadians is a world-space direction. The angle
        // above is in the mountain's rotated local coordinate system.
        float preferredDirection =
            mountain.SlopeDirectionRadians - mountain.RotationRadians;

        float asymmetry = Math.Clamp(
            mountain.SlopeAsymmetry,
            0f,
            0.45f);

        float directionalScale =
            1f + asymmetry * MathF.Cos(angle - preferredDirection);

        float normalizedRadius =
            coreRadius /
            (foothillRadiusMultiplier * directionalScale);

        if (normalizedRadius >= 1f)
            return 0f;

        float elevationFraction =
            EvaluateMountainElevationProfile(normalizedRadius);

        // Retain the existing feature parameter as a modest control over
        // overall profile curvature. The default value of 2 leaves the
        // authored profile unchanged.
        float exponent = Math.Clamp(
            mountain.FalloffExponent / 2f,
            0.75f,
            1.80f);

        elevationFraction = MathF.Pow(
            Math.Clamp(elevationFraction, 0f, 1f),
            exponent);

        return mountain.PeakElevation * elevationFraction;
    }

    /// <summary>
    /// Evaluates the mountain's elevation profile from summit (0) to
    /// the outer foothill boundary (1). The profile deliberately has
    /// a broad, gentle lower slope and increasingly steep upper slopes.
    /// </summary>
    private static float EvaluateMountainElevationProfile(float radius)
    {
        ReadOnlySpan<(float Radius, float Elevation)> profile =
        [
            (0.00f, 1.00f),
            (0.10f, 0.98f),
            (0.25f, 0.91f),
            (0.42f, 0.78f),
            (0.58f, 0.58f),
            (0.73f, 0.35f),
            (0.87f, 0.13f),
            (1.00f, 0.00f)
        ];

        if (radius <= profile[0].Radius)
            return profile[0].Elevation;

        for (int i = 1; i < profile.Length; i++)
        {
            (float previousRadius, float previousElevation) =
                profile[i - 1];

            (float currentRadius, float currentElevation) =
                profile[i];

            if (radius > currentRadius)
                continue;

            float interval = currentRadius - previousRadius;
            float t = (radius - previousRadius) / interval;

            float currentSlope =
                (currentElevation - previousElevation) / interval;

            float previousSlope = i > 1
                ? (previousElevation - profile[i - 2].Elevation) /
                  (previousRadius - profile[i - 2].Radius)
                : currentSlope;

            float nextSlope = i < profile.Length - 1
                ? (profile[i + 1].Elevation - currentElevation) /
                  (profile[i + 1].Radius - currentRadius)
                : currentSlope;

            float startTangent = i == 1
                ? currentSlope
                : MonotoneTangent(previousSlope, currentSlope);

            float endTangent = i == profile.Length - 1
                ? currentSlope
                : MonotoneTangent(currentSlope, nextSlope);

            // Monotone cubic Hermite interpolation keeps the profile
            // smooth without introducing flat shelves at every control
            // point or overshooting between elevation samples.
            float t2 = t * t;
            float t3 = t2 * t;

            float h00 = 2f * t3 - 3f * t2 + 1f;
            float h10 = t3 - 2f * t2 + t;
            float h01 = -2f * t3 + 3f * t2;
            float h11 = t3 - t2;

            return
                h00 * previousElevation +
                h10 * interval * startTangent +
                h01 * currentElevation +
                h11 * interval * endTangent;
        }

        return 0f;
    }

    private static float MonotoneTangent(float firstSlope, float secondSlope)
    {
        if (firstSlope == 0f ||
            secondSlope == 0f ||
            MathF.Sign(firstSlope) != MathF.Sign(secondSlope))
        {
            return 0f;
        }

        // Harmonic mean prevents overshoot for monotonic profile data.
        return 2f * firstSlope * secondSlope /
               (firstSlope + secondSlope);
    }

    // -------------------------------------------------------------
    // Highland
    // -------------------------------------------------------------

    private static float EvaluateHighland(
        HighlandFeature highland,
        float x,
        float y,
        int featureIndex)
    {
        float radius = GetIrregularEllipseRadius(
            x,
            y,
            highland.Center,
            highland.RadiusX,
            highland.RadiusY,
            highland.RotationRadians,
            highland.ShapeIrregularity,
            featureIndex);

        if (radius >= 1f)
            return 0f;

        float shape = MathF.Pow(
            1f - radius,
            highland.EdgeFalloffExponent);

        return highland.Elevation * shape;
    }

    // -------------------------------------------------------------
    // Plateau
    // -------------------------------------------------------------

    private static float EvaluatePlateau(
        PlateauFeature plateau,
        float x,
        float y,
        int featureIndex)
    {
        float radius = GetIrregularEllipseRadius(
            x,
            y,
            plateau.Center,
            plateau.RadiusX,
            plateau.RadiusY,
            plateau.RotationRadians,
            plateau.ShapeIrregularity,
            featureIndex);

        if (radius >= 1f)
            return 0f;

        float flatness = Math.Clamp(
            plateau.TopFlatness,
            0f,
            0.99f);

        float shape;

        if (radius <= flatness)
        {
            // A relatively level interior with a slight natural variation.
            float interior = flatness > 0f
                ? radius / flatness
                : 0f;

            shape = 1f - 0.04f * interior;
        }
        else
        {
            float edgePosition =
                (radius - flatness) / (1f - flatness);

            edgePosition = Math.Clamp(
                edgePosition,
                0f,
                1f);

            shape = MathF.Pow(
                1f - edgePosition,
                plateau.EdgeSteepness);
        }

        return plateau.Elevation * shape;
    }

    // -------------------------------------------------------------
    // Depression
    // -------------------------------------------------------------

    private static void EvaluateDepression(
        DepressionFeature depression,
        float x,
        float y,
        out float positiveElevation,
        out float negativeElevation)
    {
        positiveElevation = 0f;
        negativeElevation = 0f;

        if (depression.BasinRadiusX <= 0f ||
            depression.BasinRadiusY <= 0f)
        {
            return;
        }

        float radius = GetIrregularEllipseRadius(
            x,
            y,
            depression.Center,
            depression.BasinRadiusX,
            depression.BasinRadiusY,
            depression.RotationRadians,
            depression.BasinIrregularity,
            0);

        // Basin contribution.
        if (radius < 1f)
        {
            float floorFlatness = Math.Clamp(
                depression.BasinFloorFlatness,
                0f,
                0.95f);

            float basinShape;

            if (radius <= floorFlatness)
            {
                basinShape = 1f;
            }
            else
            {
                float edgePosition =
                    (radius - floorFlatness) /
                    (1f - floorFlatness);

                basinShape = MathF.Pow(
                    1f - edgePosition,
                    depression.BasinFalloffExponent);
            }

            negativeElevation =
                -depression.BasinDepth * basinShape;
        }

        // Optional elevated rim.
        if (depression.HasElevatedRim &&
            depression.RimHeight > 0f &&
            depression.RimWidth > 0f)
        {
            float rimOuterRadius =
                1f + depression.RimWidth;

            float rimRadius = GetIrregularEllipseRadius(
                x,
                y,
                depression.Center,
                depression.BasinRadiusX,
                depression.BasinRadiusY,
                depression.RotationRadians,
                depression.RimIrregularity,
                1);

            if (rimRadius >= 1f &&
                rimRadius <= rimOuterRadius)
            {
                float rimPosition =
                    (rimRadius - 1f) /
                    depression.RimWidth;

                float rimShape = MathF.Sin(
                    rimPosition * MathF.PI);

                positiveElevation = Math.Max(
                    positiveElevation,
                    depression.RimHeight * rimShape);
            }
        }

        // Optional central uplift.
        if (depression.HasCentralPeak &&
            depression.CentralPeakHeight > 0f &&
            depression.CentralPeakRadius > 0f)
        {
            float dx = x - depression.Center.X;
            float dy = y - depression.Center.Y;

            float cos = MathF.Cos(depression.RotationRadians);
            float sin = MathF.Sin(depression.RotationRadians);

            float localX = dx * cos + dy * sin;
            float localY = -dx * sin + dy * cos;

            float centralRadius = MathF.Sqrt(
                Square(localX / depression.CentralPeakRadius) +
                Square(localY / depression.CentralPeakRadius));

            if (centralRadius < 1f)
            {
                float peakShape = MathF.Pow(
                    1f - centralRadius,
                    depression.CentralPeakFalloffExponent);

                positiveElevation = Math.Max(
                    positiveElevation,
                    depression.CentralPeakHeight * peakShape);
            }
        }
    }

    // =================================================================
    // Geometry helpers
    // =================================================================

    /// <summary>
    /// Returns the normalized radius of a rotated, irregular ellipse.
    /// A result of 1 lies on its boundary.
    /// </summary>
    private static float GetIrregularEllipseRadius(
        float x,
        float y,
        SKPoint center,
        float radiusX,
        float radiusY,
        float rotation,
        float irregularity,
        int featureIndex)
    {
        if (radiusX <= 0f || radiusY <= 0f)
            return float.MaxValue;

        float dx = x - center.X;
        float dy = y - center.Y;

        float cos = MathF.Cos(rotation);
        float sin = MathF.Sin(rotation);

        float localX = dx * cos + dy * sin;
        float localY = -dx * sin + dy * cos;

        float normalizedX = localX / radiusX;
        float normalizedY = localY / radiusY;

        float radius = MathF.Sqrt(
            normalizedX * normalizedX +
            normalizedY * normalizedY);

        if (irregularity <= 0f || radius <= 0f)
            return radius;

        float angle = MathF.Atan2(
            normalizedY,
            normalizedX);

        float shapeFactor = GetShapeFactor(
            angle,
            irregularity,
            featureIndex);

        return radius / shapeFactor;
    }

    private static float GetShapeFactor(
        float angle,
        float irregularity,
        int featureIndex)
    {
        float phase = featureIndex * 1.713f;

        float variation =
            0.50f * MathF.Sin(angle * 3f + phase) +
            0.30f * MathF.Sin(angle * 5f - phase * 0.7f) +
            0.20f * MathF.Sin(angle * 7f + phase * 1.3f);

        return Math.Max(
            0.1f,
            1f + irregularity * variation);
    }



    private static float Square(float value) =>
        value * value;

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
            elevationScale * mediumWeight * 1.42f;

        float smallContribution =
            small * profile.SmallScaleNoiseAmplitude *
            elevationScale * smallWeight * 1.48f;

        float fineContribution =
            fine * profile.SmallScaleNoiseAmplitude *
            elevationScale * 0.56f;

        float ridgeContribution =
            ridged * profile.MediumScaleNoiseAmplitude *
            elevationScale * 0.48f;

        float totalAmplitude = elevationScale * (
            profile.LargeScaleNoiseAmplitude * largeWeight +
            profile.MediumScaleNoiseAmplitude * mediumWeight * 1.42f +
            profile.SmallScaleNoiseAmplitude * smallWeight * 1.48f +
            profile.SmallScaleNoiseAmplitude * 0.56f +
            profile.MediumScaleNoiseAmplitude * 0.48f);

        float noise =
            largeContribution +
            mediumContribution +
            smallContribution +
            fineContribution +
            ridgeContribution;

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
