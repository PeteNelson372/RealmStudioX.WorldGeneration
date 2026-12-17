
namespace RealmStudioX.WorldGeneration.HeightMapGeneration;

using RealmStudioShapeRenderingLib;
using SkiaSharp;

/// <summary>
/// Generates deterministic explicit elevation features for an analyzed
/// landform, using its terrain profile and rasterized geometry.
/// </summary>
public static class ElevationFeatureGenerator
{
    /// <summary>
    /// Compatibility API for callers interested only in ordinary
    /// elevation features. GenerateDetailed retains the legacy auxiliary
    /// result property for API compatibility; the generator no longer
    /// creates mountain-belt geometry.
    /// </summary>
    public static IReadOnlyList<ElevationFeature> Generate(
        LandformTerrainAnalysisResult analysis,
        LandformTerrainProfile profile,
        int seed,
        CancellationToken cancellationToken = default)
    {
        return GenerateDetailed(
            analysis,
            profile,
            seed,
            cancellationToken).Features;
    }

    public static ElevationFeatureGenerationResult GenerateDetailed(
        LandformTerrainAnalysisResult analysis,
        LandformTerrainProfile profile,
        int seed,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(profile);

        cancellationToken.ThrowIfCancellationRequested();

        /*
        Random random = new(seed);
        List<ElevationFeature> features = [];
        List<MountainBeltSegment> mountainBeltSegments = [];

        int featureCount = profile.MaximumMajorFeatureCount >
                           profile.MinimumMajorFeatureCount
            ? random.Next(
                profile.MinimumMajorFeatureCount,
                profile.MaximumMajorFeatureCount + 1)
            : profile.MinimumMajorFeatureCount;

        int[] featureChoices = new int[featureCount];

        for (int i = 0; i < featureChoices.Length; i++)
            featureChoices[i] = random.Next(100);

        // Generate at most one mountain system for a landform. The path is
        // only a placement guide: the visible range is composed of individual
        // MountainFeature instances, including a spatially distributed
        // foothill population. No continuous MountainBeltSegment backbone
        // is generated.
        List<MountainFeature> rangeMountains = [];
        int rangeChoiceIndex = Array.FindIndex(
            featureChoices,
            choice => IsMountainRangeChoice(profile.TerrainType, choice));

        if (rangeChoiceIndex >= 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Coastal-only evaluation pass: isolate the coastal spine,
            // raised envelope, and principal summits.
            IReadOnlyList<SKPoint>? path =
                CreateCoastalMountainRange(analysis, random);

            if (path is not null)
            {
                MountainRangeEnvelopeFeature? envelope =
                    CreateMountainRangeEnvelope(analysis, profile, path, seed, random);

                if (envelope is not null)
                    features.Add(envelope);

                List<MountainFeature> majorRangePeaks =
                    CreateMajorPeaksAlongRange(
                        analysis,
                        profile,
                        path,
                        random);

                rangeMountains.AddRange(majorRangePeaks);

                // No separately generated foothill features in this pass.
                rangeMountains.AddRange(majorRangePeaks);
                features.AddRange(rangeMountains);
            }
        }

        // Place the remaining terrain features. Additional range-choice
        // values become ordinary broad highlands; they cannot create
        // additional range paths that collectively encircle a continent.
        for (int placementPhase = 0; placementPhase < 3; placementPhase++)
        {
            for (int i = 0; i < featureChoices.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (i == rangeChoiceIndex ||
                    GetFeaturePlacementPhase(profile, featureChoices[i]) != placementPhase)
                {
                    continue;
                }

                ElevationFeature? feature = CreateMajorFeature(
                    analysis,
                    profile,
                    featureChoices[i],
                    rangeMountains,
                    random);

                if (feature is not null)
                    features.Add(feature);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Depression generation is temporarily disabled. We will restore it
        // after basin placement, drainage context, and basin geometry have
        // been redesigned and validated.

        return new ElevationFeatureGenerationResult(
            features,
            mountainBeltSegments);
        */

        return new ElevationFeatureGenerationResult(
            Array.Empty<ElevationFeature>(),
            Array.Empty<MountainBeltSegment>());
    }

    private static MountainRangeEnvelopeFeature? CreateMountainRangeEnvelope(
        LandformTerrainAnalysisResult analysis,
        LandformTerrainProfile profile,
        IReadOnlyList<SKPoint> spine,
        int seed,
        Random random)
    {
        if (spine.Count < 2 || analysis.MaximumInteriorDistance <= 0f)
            return null;

        // The envelope extends on both sides of the placement spine. Its
        // width is deliberately independent of individual mountain sizes.
        float halfWidth = Math.Clamp(
            analysis.MaximumInteriorDistance * random.NextFloat(0.14f, 0.22f),
            32f,
            Math.Max(32f, analysis.MaximumInteriorDistance * 0.24f));

        float targetContribution = profile.MaximumPeakElevation *
                                   random.NextFloat(0.10f, 0.20f);

        float minX = spine.Min(p => p.X) - halfWidth;
        float minY = spine.Min(p => p.Y) - halfWidth;
        float maxX = spine.Max(p => p.X) + halfWidth;
        float maxY = spine.Max(p => p.Y) + halfWidth;

        return new MountainRangeEnvelopeFeature
        {
            Spine = spine.ToArray(),
            HalfWidth = halfWidth,
            MaximumElevation = targetContribution,
            NoiseSeed = unchecked(seed * 397 ^ random.Next()),
            Bounds = new SKRect(minX, minY, maxX, maxY)
        };
    }

    private static bool IsMountainRangeChoice(
        LandformTerrainType terrainType,
        int choice)
    {
        return terrainType switch
        {
            LandformTerrainType.Continent => choice < 45,
            _ => terrainType != LandformTerrainType.Island &&
                 terrainType != LandformTerrainType.ArchipelagoIsland &&
                 terrainType != LandformTerrainType.CoastalIsland &&
                 terrainType != LandformTerrainType.AtollIsland &&
                 terrainType != LandformTerrainType.NorthernIcecap &&
                 terrainType != LandformTerrainType.SouthernIcecap &&
                 choice >= 70 && choice < 90
        };
    }

    private static int GetFeaturePlacementPhase(
        LandformTerrainProfile profile,
        int choice)
    {
        LandformTerrainType terrainType = profile.TerrainType;
        // 0: individual mountains; 1 and 2: broad terrain features.
        return terrainType switch
        {
            LandformTerrainType.Continent =>
                choice < 90 && choice >= 70 ? 0 : 2,

            LandformTerrainType.Island =>
                choice < 40 ? 0 : 2,

            LandformTerrainType.ArchipelagoIsland or
            LandformTerrainType.CoastalIsland =>
                profile.SizeFactor >= 0.35f
                    ? (choice < 35 ? 0 : 2)
                    : (choice < 20 ? 0 : 2),

            LandformTerrainType.AtollIsland or
            LandformTerrainType.NorthernIcecap or
            LandformTerrainType.SouthernIcecap => 2,

            _ =>
                choice < 35 ? 0 : 2
        };

    }

    private static ElevationFeature? CreateMajorFeature(
        LandformTerrainAnalysisResult analysis,
        LandformTerrainProfile profile,
        int choice,
        IReadOnlyList<MountainFeature> rangeMountains,
        Random random)
    {
        if (profile.MaximumPeakElevation <= 0f)
            return null;

        switch (profile.TerrainType)
        {
            case LandformTerrainType.Continent:
                if (choice < 70)
                    return CreateHighland(analysis, profile, random);

                if (choice < 90)
                    return CreateMountain(analysis, profile, rangeMountains, random);

                return CreateHighland(analysis, profile, random);

            case LandformTerrainType.Island:
                if (choice < 40)
                    return CreateMountain(analysis, profile, rangeMountains, random);

                if (choice < 75)
                    return CreateHighland(analysis, profile, random);

                return CreateHighland(analysis, profile, random);

            case LandformTerrainType.ArchipelagoIsland:
            case LandformTerrainType.CoastalIsland:
                if (profile.SizeFactor >= 0.35f)
                {
                    if (choice < 35)
                        return CreateMountain(analysis, profile, rangeMountains, random);

                    if (choice < 80)
                        return CreateHighland(analysis, profile, random);

                    return CreateHighland(analysis, profile, random);
                }

                if (choice < 20)
                    return CreateMountain(analysis, profile, rangeMountains, random);

                return CreateHighland(analysis, profile, random);

            case LandformTerrainType.AtollIsland:
                return CreateAtollHighland(analysis, profile, random);

            case LandformTerrainType.NorthernIcecap:
            case LandformTerrainType.SouthernIcecap:
                return CreateIcecapHighland(analysis, profile, random);

            default:
                if (choice < 35)
                    return CreateMountain(analysis, profile, rangeMountains, random);

                if (choice < 70)
                    return CreateHighland(analysis, profile, random);

                return CreateHighland(analysis, profile, random);
        }
    }

    private static MountainFeature? CreateMountain(
        LandformTerrainAnalysisResult analysis,
        LandformTerrainProfile profile,
        IReadOnlyList<MountainFeature> rangeMountains,
        Random random)
    {
        if (!TryFindMountainCenter(
                analysis,
                rangeMountains,
                random,
                out SKPoint center,
                out float clearance))
        {
            return null;
        }

        return CreateMountainAtCenter(
            analysis, profile, center, clearance, random);
    }

    /// <summary>
    /// The one construction path for every individual mountain. Standalone
    /// mountains and range summits receive the same dimensions, elevation
    /// distribution, profile parameters, and slope treatment.
    /// </summary>
    private static MountainFeature CreateMountainAtCenter(
        LandformTerrainAnalysisResult analysis,
        LandformTerrainProfile profile,
        SKPoint center,
        float clearance,
        Random random)
    {
        float radiusX = clearance * random.NextFloat(0.20f, 0.29f);
        float radiusY = clearance * random.NextFloat(0.20f, 0.29f);
        float peakElevation = profile.MaximumPeakElevation *
                              random.NextFloat(0.40f, 0.85f);

        float slopeDirection = random.NextFloat(0f, MathF.Tau);
        if (TryGetDistanceGradient(
                analysis,
                (int)MathF.Round(center.X),
                (int)MathF.Round(center.Y),
                out float gradientX,
                out float gradientY))
        {
            slopeDirection = MathF.Atan2(gradientY, gradientX);
        }

        return new MountainFeature
        {
            Center = center,
            RadiusX = radiusX,
            RadiusY = radiusY,
            PeakElevation = peakElevation,
            FalloffExponent = random.NextFloat(1.6f, 2.8f),
            ShapeIrregularity = random.NextFloat(0.08f, 0.22f),
            RotationRadians = random.NextFloat(0f, MathF.Tau),
            FoothillRadiusMultiplier = 2.45f,
            SlopeAsymmetry = random.NextFloat(0.08f, 0.16f),
            SlopeDirectionRadians = slopeDirection
        };
    }


    private static bool TryFindMountainCenter(
        LandformTerrainAnalysisResult analysis,
        IReadOnlyList<MountainFeature> rangeMountains,
        Random random,
        out SKPoint center,
        out float clearance)
    {
        SKRect bounds = analysis.RasterBounds;
        int left = (int)bounds.Left;
        int top = (int)bounds.Top;
        int right = (int)bounds.Right;
        int bottom = (int)bounds.Bottom;

        center = SKPoint.Empty;
        clearance = 0f;

        if (right <= left || bottom <= top)
            return false;

        for (int attempt = 0; attempt < 512; attempt++)
        {
            int x = random.Next(left, right);
            int y = random.Next(top, bottom);

            if (!analysis.IsLand(x, y))
                continue;

            float candidateClearance = analysis.GetDistanceToCoast(x, y);
            float minimumMountainClearance = Math.Max(
                18f,
                analysis.MaximumInteriorDistance * 0.055f);

            if (candidateClearance < minimumMountainClearance)
                continue;

            float candidateFoothillRadius =
                candidateClearance * 0.29f * 2.45f;

            bool tooCloseToRange = false;

            foreach (MountainFeature mountain in rangeMountains)
            {
                float dx = x - mountain.Center.X;
                float dy = y - mountain.Center.Y;
                float distance = MathF.Sqrt(dx * dx + dy * dy);

                float exclusionDistance =
                    Math.Max(mountain.RadiusX, mountain.RadiusY) *
                    mountain.FoothillRadiusMultiplier +
                    candidateFoothillRadius * 0.75f;

                if (distance < exclusionDistance)
                {
                    tooCloseToRange = true;
                    break;
                }
            }

            if (tooCloseToRange)
                continue;

            center = new SKPoint(x, y);
            clearance = candidateClearance;
            return true;
        }

        return false;
    }




    private static IReadOnlyList<SKPoint>? CreateMountainRangePath(
        LandformTerrainAnalysisResult analysis,
        LandformTerrainType terrainType,
        Random random)
    {
        // Coastal-only evaluation pass.
        for (int attempt = 0; attempt < 32; attempt++)
        {
            IReadOnlyList<SKPoint>? path =
                CreateCoastalMountainRange(analysis, random);

            if (path is not null)
                return path;
        }

        return null;
    }

    private static List<SKPoint>? CreateCoastalMountainRange(
        LandformTerrainAnalysisResult analysis,
        Random random)
    {
        if (!analysis.HasCoastline ||
            analysis.MaximumInteriorDistance < 20f ||
            analysis.CoastlineLength <= 0f)
        {
            return null;
        }

        float maximumDistance = analysis.MaximumInteriorDistance;

        // A "coastal" range follows a coastline-distance contour, but it
        // need not sit close to the shore. It may occupy almost the full
        // coast-to-interior distance, including the landform's central
        // topographic spine. Central placements are deliberately common.
        bool targetCentralSpine = random.NextSingle() < 0.45f;

        float targetOffsetFraction = targetCentralSpine
            ? random.NextFloat(0.62f, 0.96f)
            : random.NextFloat(0.14f, 0.64f);

        float offsetToleranceFraction = targetCentralSpine
            ? 0.10f
            : 0.12f;

        float minimumOffset = maximumDistance *
            Math.Max(0.08f, targetOffsetFraction - offsetToleranceFraction);
        float maximumOffset = maximumDistance *
            Math.Min(0.98f, targetOffsetFraction + offsetToleranceFraction);

        // Find a starting point in the desired coastal-interior band.
        // The actual distance at this point becomes the nominal offset.
        SKPoint start = SKPoint.Empty;
        float nominalOffset = 0f;
        bool foundStart = false;

        SKRect bounds = analysis.RasterBounds;

        int left = (int)bounds.Left;
        int top = (int)bounds.Top;
        int right = (int)bounds.Right;
        int bottom = (int)bounds.Bottom;

        for (int attempt = 0; attempt < 1024; attempt++)
        {
            int x = random.Next(left, right);
            int y = random.Next(top, bottom);

            if (!analysis.IsLand(x, y))
                continue;

            float distance = analysis.GetDistanceToCoast(x, y);

            if (distance < minimumOffset ||
                distance > maximumOffset)
            {
                continue;
            }

            if (!TryGetDistanceGradient(
                    analysis,
                    x,
                    y,
                    out _, out _))
            {
                continue;
            }

            start = new SKPoint(x, y);
            nominalOffset = distance;
            foundStart = true;
            break;
        }

        if (!foundStart)
            return null;

        // Keep the contour variation within the selected coast-to-interior
        // band. This allows a central spine without letting the path wander
        // unpredictably between unrelated coast-distance contours.
        float availableVariation = Math.Min(
            nominalOffset - minimumOffset,
            maximumOffset - nominalOffset);

        if (availableVariation <= 0f)
            return null;

        float offsetVariation = availableVariation *
                                random.NextFloat(0.45f, 0.90f);

        float width = Math.Min(
            nominalOffset * random.NextFloat(0.28f, 0.40f),
            maximumDistance * 0.12f);

        float widthVariation = random.NextFloat(0.12f, 0.28f);

        // Bound the range by the landform's overall dimensions as well
        // as coastline length. A coastline percentage alone permits a
        // long contour to wrap around most of a continent, especially
        // when more than one range is requested.
        float maximumLandformAxis = Math.Max(
            bounds.Width,
            bounds.Height);

        float maximumRangeLength = Math.Min(
            analysis.CoastlineLength * random.NextFloat(0.12f, 0.18f),
            maximumLandformAxis * random.NextFloat(0.34f, 0.46f));

        float maximumLengthPerDirection = maximumRangeLength * 0.5f;

        // Width controls the cross-section independently of total length.
        float stepLength = Math.Max(2f, width * 0.65f);

        // The step count is only a safety limit. The accumulated-distance
        // budget below, rather than this count, determines range length.
        int stepsPerDirection = Math.Max(
            8,
            (int)MathF.Ceiling(maximumLengthPerDirection / stepLength) + 2);

        if (!TryGetDistanceGradient(
                analysis,
                (int)MathF.Round(start.X),
                (int)MathF.Round(start.Y),
                out float gradientX,
                out float gradientY))
        {
            return null;
        }

        // The contour tangent is perpendicular to the distance-field
        // gradient. Choose a randomized initial direction.
        float tangentX = -gradientY;
        float tangentY = gradientX;

        if (random.Next(2) == 0)
        {
            tangentX = -tangentX;
            tangentY = -tangentY;
        }

        List<SKPoint> backward = TraceCoastalRangeDirection(
            analysis,
            start,
            tangentX,
            tangentY,
            -1,
            stepsPerDirection,
            stepLength,
            nominalOffset,
            offsetVariation,
            maximumLengthPerDirection);

        List<SKPoint> forward = TraceCoastalRangeDirection(
            analysis,
            start,
            tangentX,
            tangentY,
            1,
            stepsPerDirection,
            stepLength,
            nominalOffset,
            offsetVariation,
            maximumLengthPerDirection);

        if (backward.Count < 8 || forward.Count < 8)
            return null;

        // The backward trace is stored from the starting point outward.
        // Reverse it, then append the forward trace without duplicating
        // the shared starting point.
        backward.Reverse();
        backward.AddRange(forward.Skip(1));

        // Defensively enforce both length and endpoint separation.
        // A path whose endpoints nearly meet is probably following a
        // closed contour around a peninsula or the whole continent.
        float actualRangeLength = CalculatePolylineLength(backward);
        float absoluteMaximumLength = Math.Min(
            analysis.CoastlineLength * 0.18f,
            maximumLandformAxis * 0.48f);

        float endpointDx = backward[^1].X - backward[0].X;
        float endpointDy = backward[^1].Y - backward[0].Y;
        float endpointDistance = MathF.Sqrt(
            endpointDx * endpointDx + endpointDy * endpointDy);

        if (actualRangeLength > absoluteMaximumLength ||
            endpointDistance < actualRangeLength * 0.30f)
        {
            return null;
        }

        if (!ValidateRangeFootprint(
                analysis,
                backward,
                width * (1f + widthVariation)))
        {
            return null;
        }

        return backward;
    }

    private static float MeasureLandDistanceAlongDirection(
        LandformTerrainAnalysisResult analysis,
        SKPoint origin,
        float directionX,
        float directionY,
        float maximumDistance)
    {
        float length = MathF.Sqrt(
            directionX * directionX +
            directionY * directionY);

        if (length <= 0.001f || maximumDistance <= 0f)
            return 0f;

        directionX /= length;
        directionY /= length;

        // Sample at a resolution fine enough to detect narrow coastal
        // inlets, while avoiding a per-pixel scan for large maps.
        float step = Math.Clamp(maximumDistance / 256f, 2f, 5f);
        float lastLandDistance = 0f;

        for (float distance = step;
             distance <= maximumDistance;
             distance += step)
        {
            int x = (int)MathF.Round(origin.X + directionX * distance);
            int y = (int)MathF.Round(origin.Y + directionY * distance);

            if (!analysis.IsLand(x, y))
                break;

            lastLandDistance = distance;
        }

        return lastLandDistance;
    }

    private static List<MountainFeature> CreateMajorPeaksAlongRange(
        LandformTerrainAnalysisResult analysis,
        LandformTerrainProfile profile,
        IReadOnlyList<SKPoint> path,
        Random random)
    {
        List<MountainFeature> mountains = [];

        if (path.Count < 2 || profile.MaximumPeakElevation <= 0f)
            return mountains;

        float totalLength = CalculatePolylineLength(path);
        if (totalLength <= 0f)
            return mountains;

        // Estimate typical coast clearance along the path so peak spacing
        // scales with the size of the mountain system.
        float typicalClearance = 0f;
        int clearanceCount = 0;

        for (int i = 0; i < path.Count; i += Math.Max(1, path.Count / 8))
        {
            int x = (int)MathF.Round(path[i].X);
            int y = (int)MathF.Round(path[i].Y);

            if (analysis.IsLand(x, y))
            {
                typicalClearance += analysis.GetDistanceToCoast(x, y);
                clearanceCount++;
            }
        }

        if (clearanceCount == 0)
            return mountains;

        typicalClearance /= clearanceCount;

        // Major summits are deliberately sparse. Their broad foothills
        // already occupy substantial space, so center spacing must be
        // generous enough that the peaks read as separate mountains rather
        // than a crowded row. The exact positions are randomized rather
        // than laid out on a regular grid.
        // Prefer fewer, clearly separated principal summits over a crowded
        // sequence. A short spine receives one summit rather than forcing
        // multiple peaks into insufficient space.
        float desiredPeakSpacing = Math.Max(1600f, typicalClearance * 12.0f);
        int desiredPeakCount = Math.Clamp(
            (int)MathF.Floor(totalLength / desiredPeakSpacing),
            1,
            3);

        float minimumPeakSpacing = desiredPeakSpacing * 1.10f;
        List<float> peakDistances = [];

        // Try randomized positions with a minimum separation. The number
        // of attempts is bounded; a short range may simply receive fewer
        // peaks rather than forcing them too close together.
        for (int attempt = 0;
             attempt < 256 && peakDistances.Count < desiredPeakCount;
             attempt++)
        {
            float candidate = random.NextFloat(
                totalLength * 0.10f,
                totalLength * 0.90f);

            bool tooClose = peakDistances.Any(
                existing => MathF.Abs(existing - candidate) <
                            minimumPeakSpacing);

            if (!tooClose)
                peakDistances.Add(candidate);
        }

        peakDistances.Sort();

        foreach (float distanceAlong in peakDistances)
        {
            if (!TryInterpolatePolyline(
                    path,
                    distanceAlong,
                    out SKPoint center,
                    out _))
            {
                continue;
            }

            int x = (int)MathF.Round(center.X);
            int y = (int)MathF.Round(center.Y);

            if (!analysis.IsLand(x, y))
                continue;

            float clearance = analysis.GetDistanceToCoast(x, y);

            if (!TryGetDistanceGradient(
                    analysis,
                    x,
                    y,
                    out float gradientX,
                    out float gradientY))
            {
                continue;
            }

            float minimumClearance = Math.Max(
                24f,
                analysis.MaximumInteriorDistance * 0.075f);

            if (clearance < minimumClearance)
                continue;

            // Range summits use exactly the same constructor as standalone
            // mountains: no range-specific shape or elevation parameters.
            mountains.Add(CreateMountainAtCenter(
                analysis,
                profile,
                center,
                clearance,
                random));
        }

        return mountains;
    }

    /// <summary>
    /// Distributes secondary mountains and hills throughout irregular
    /// foreland zones on both sides of a mountain-range spine.
    ///
    /// This is a spatial population, not a set of rows: candidates are
    /// sampled at random positions along the spine and at random distances
    /// across each available flank. Sampling is biased toward the range,
    /// and acceptance probability decreases with distance from the spine.
    /// </summary>
    private static List<MountainFeature> CreateMountainRangeFoothills(
        LandformTerrainAnalysisResult analysis,
        IReadOnlyList<SKPoint> path,
        IReadOnlyList<MountainFeature> majorPeaks,
        Random random)
    {
        List<MountainFeature> foothills = [];

        if (path.Count < 2 || majorPeaks.Count == 0)
            return foothills;

        float totalLength = CalculatePolylineLength(path);
        if (totalLength <= 0f)
            return foothills;

        if (majorPeaks.All(mountain => mountain.PeakElevation <= 0f))
            return foothills;

        // Estimate the scale of the range from coast clearance samples.
        List<float> clearances = [];
        int sampleCount = Math.Min(17, Math.Max(3, path.Count));

        for (int i = 0; i < sampleCount; i++)
        {
            float distanceAlong = totalLength * i / (sampleCount - 1f);

            if (!TryInterpolatePolyline(
                    path,
                    distanceAlong,
                    out SKPoint sample,
                    out _))
            {
                continue;
            }

            int x = (int)MathF.Round(sample.X);
            int y = (int)MathF.Round(sample.Y);

            if (analysis.IsLand(x, y))
                clearances.Add(analysis.GetDistanceToCoast(x, y));
        }

        if (clearances.Count == 0)
            return foothills;

        clearances.Sort();
        float typicalClearance = clearances[clearances.Count / 2];

        // The outer edge is limited by actual contiguous land in each
        // direction. This prevents a foreland from crossing a narrow
        // peninsula or extending through the sea to another coastline.
        float maximumProbeDistance = Math.Max(
            typicalClearance * 3.2f,
            analysis.MaximumInteriorDistance * 1.25f);

        float baseSpacing = Math.Max(110f, typicalClearance * 0.48f);
        int targetPerFlank = Math.Clamp(
            (int)MathF.Round(totalLength / baseSpacing * 2.0f),
            7,
            48);

        // Use independent sampling streams for the two flanks. If one side
        // is coastal and has little room, the other side can still develop
        // a broad and varied foothill region.
        for (int flank = 0; flank < 2; flank++)
        {
            bool inlandFlank = flank == 0;
            int accepted = 0;
            int attempts = targetPerFlank * 24;

            for (int attempt = 0;
                 attempt < attempts && accepted < targetPerFlank;
                 attempt++)
            {
                float distanceAlong = random.NextFloat(
                    totalLength * 0.035f,
                    totalLength * 0.965f);

                if (!TryInterpolatePolyline(
                        path,
                        distanceAlong,
                        out SKPoint spinePoint,
                        out SKPoint tangent))
                {
                    continue;
                }

                int spineX = (int)MathF.Round(spinePoint.X);
                int spineY = (int)MathF.Round(spinePoint.Y);

                if (!analysis.IsLand(spineX, spineY) ||
                    !TryGetDistanceGradient(
                        analysis,
                        spineX,
                        spineY,
                        out float gradientX,
                        out float gradientY))
                {
                    continue;
                }

                // Construct a stable normal from the local path tangent,
                // then use the coast-distance gradient to orient it inland.
                float normalX = -tangent.Y;
                float normalY = tangent.X;

                if (normalX * gradientX + normalY * gradientY < 0f)
                {
                    normalX = -normalX;
                    normalY = -normalY;
                }

                float sideX = inlandFlank ? normalX : -normalX;
                float sideY = inlandFlank ? normalY : -normalY;

                float availableLand = MeasureLandDistanceAlongDirection(
                    analysis,
                    spinePoint,
                    sideX,
                    sideY,
                    maximumProbeDistance);

                if (availableLand < typicalClearance * 0.38f)
                    continue;

                // Let the foreland occupy most, but not all, of the
                // available flank. A cap relative to range scale keeps
                // secondary terrain from becoming a coast-to-coast system.
                float zoneReach = Math.Min(
                    availableLand * 0.82f,
                    typicalClearance * 2.55f);

                MountainFeature nearestMajorPeak = majorPeaks
                    .MinBy(peak =>
                    {
                        float dx = spinePoint.X - peak.Center.X;
                        float dy = spinePoint.Y - peak.Center.Y;
                        return dx * dx + dy * dy;
                    })!;

                float dxToMajor = spinePoint.X - nearestMajorPeak.Center.X;
                float dyToMajor = spinePoint.Y - nearestMajorPeak.Center.Y;
                float distanceToMajor = MathF.Sqrt(
                    dxToMajor * dxToMajor + dyToMajor * dyToMajor);

                float nearestMajorSupport = distanceToMajor -
                    Math.Max(
                        nearestMajorPeak.RadiusX,
                        nearestMajorPeak.RadiusY) *
                    nearestMajorPeak.FoothillRadiusMultiplier;

                float localReferencePeakElevation =
                    nearestMajorPeak.PeakElevation;

                float minimumOffset = Math.Max(
                    typicalClearance * 0.22f,
                    Math.Max(0f, -nearestMajorSupport) * 0.15f);

                if (zoneReach <= minimumOffset + 20f)
                    continue;

                // Power distribution intentionally favors positions near
                // the range, but still places features throughout the
                // outer foreland. This is not a row or a regular station.
                float radialSample = MathF.Pow(
                    random.NextSingle(),
                    random.NextFloat(1.25f, 1.75f));

                float offset = minimumOffset +
                    (zoneReach - minimumOffset) * radialSample;

                SKPoint center = new(
                    spinePoint.X + sideX * offset,
                    spinePoint.Y + sideY * offset);

                int x = (int)MathF.Round(center.X);
                int y = (int)MathF.Round(center.Y);

                if (!analysis.IsLand(x, y))
                    continue;

                float localClearance = analysis.GetDistanceToCoast(x, y);
                if (localClearance < Math.Max(
                        20f,
                        analysis.MaximumInteriorDistance * 0.035f))
                {
                    continue;
                }

                float normalizedDistance = Math.Clamp(
                    offset / Math.Max(1f, zoneReach),
                    0f,
                    1f);

                // Candidate density declines with distance. The outer
                // foreland is not empty, but has more open terrain between
                // its smaller hills.
                float acceptanceProbability =
                    0.98f - normalizedDistance * 0.48f;

                if (random.NextSingle() > acceptanceProbability)
                    continue;

                // Nearby features are more mountain-like. Farther out,
                // they become lower, rounder hills with wider shoulders.
                float heightFraction =
                    0.50f - 0.45f *
                    MathF.Pow(normalizedDistance, 0.88f);

                heightFraction *= random.NextFloat(0.88f, 1.10f);
                heightFraction = Math.Clamp(heightFraction, 0.05f, 0.50f);

                float radiusScale = 0.145f -
                    0.065f * normalizedDistance;

                radiusScale *= random.NextFloat(0.72f, 1.28f);

                float radiusX = Math.Min(
                    localClearance * radiusScale,
                    typicalClearance * (0.19f - 0.065f * normalizedDistance));

                float radiusY = radiusX *
                    random.NextFloat(0.68f, 1.38f);

                if (radiusX < 8f || radiusY < 8f)
                    continue;

                float foothillMultiplier = 2.45f +
                    normalizedDistance * 0.85f;

                // Check the complete outer support, not merely the center.
                // A few perimeter samples may fall outside at a jagged
                // coastline, but most of the support must be on land.
                if (!IsMountainSupportMostlyLand(
                        analysis,
                        center,
                        radiusX,
                        radiusY,
                        foothillMultiplier))
                {
                    continue;
                }

                // Do not place another summit directly on a principal
                // mountain's upper body. Overlap of the broad foothill
                // skirts is desirable and creates a connected landscape.
                bool overlapsMajorBody = majorPeaks.Any(peak =>
                {
                    float dx = center.X - peak.Center.X;
                    float dy = center.Y - peak.Center.Y;
                    float distance = MathF.Sqrt(dx * dx + dy * dy);
                    float majorBodyRadius =
                        Math.Max(peak.RadiusX, peak.RadiusY) * 0.78f;

                    return distance <
                           majorBodyRadius + Math.Max(radiusX, radiusY) * 0.45f;
                });

                if (overlapsMajorBody)
                    continue;

                // Soft Poisson-style spacing prevents accidental clusters
                // of identical-sized cones without imposing a grid. The
                // broad foothill skirts may still overlap and merge.
                bool tooCloseToFoothill = foothills.Any(existing =>
                {
                    float dx = center.X - existing.Center.X;
                    float dy = center.Y - existing.Center.Y;
                    float distanceSquared = dx * dx + dy * dy;

                    float minimumSeparation =
                        (Math.Max(existing.RadiusX, existing.RadiusY) +
                         Math.Max(radiusX, radiusY)) * 0.62f;

                    return distanceSquared <
                           minimumSeparation * minimumSeparation;
                });

                if (tooCloseToFoothill)
                    continue;

                if (!TryGetDistanceGradient(
                        analysis,
                        x,
                        y,
                        out float localGradientX,
                        out float localGradientY))
                {
                    localGradientX = gradientX;
                    localGradientY = gradientY;
                }

                float innerMountainWeight =
                    1f - SmoothStep(0.28f, 0.72f, normalizedDistance);

                float falloffExponent =
                    1.35f + innerMountainWeight * 2.25f +
                    random.NextFloat(-0.30f, 0.35f);

                foothills.Add(new MountainFeature
                {
                    Center = center,
                    RadiusX = radiusX,
                    RadiusY = radiusY,
                    PeakElevation = localReferencePeakElevation * heightFraction,
                    FalloffExponent = Math.Clamp(falloffExponent, 1.05f, 4.0f),
                    ShapeIrregularity = random.NextFloat(0.12f, 0.34f),
                    RotationRadians = random.NextFloat(0f, MathF.Tau),
                    FoothillRadiusMultiplier = foothillMultiplier,
                    FoothillIrregularity = random.NextFloat(0.12f, 0.30f),
                    SlopeAsymmetry = random.NextFloat(0.04f, 0.18f),
                    SlopeDirectionRadians = MathF.Atan2(
                        localGradientY,
                        localGradientX)
                });

                accepted++;
            }
        }

        return foothills;
    }

    private static bool IsMountainSupportMostlyLand(
        LandformTerrainAnalysisResult analysis,
        SKPoint center,
        float radiusX,
        float radiusY,
        float foothillMultiplier)
    {
        const int sampleCount = 20;
        int landSamples = 0;

        float rotation = 0f;
        float supportX = radiusX * foothillMultiplier;
        float supportY = radiusY * foothillMultiplier;

        for (int i = 0; i < sampleCount; i++)
        {
            float angle = MathF.Tau * i / sampleCount;
            float x = center.X + MathF.Cos(angle) * supportX;
            float y = center.Y + MathF.Sin(angle) * supportY;

            if (analysis.IsLand(
                    (int)MathF.Round(x),
                    (int)MathF.Round(y)))
            {
                landSamples++;
            }
        }

        // Permit a little coastline irregularity, but reject features whose
        // support would be substantially truncated by the sea.
        return landSamples >= 16;
    }

    private static float SmoothStep(float edge0, float edge1, float value)
    {
        if (edge1 <= edge0)
            return value >= edge1 ? 1f : 0f;

        float t = Math.Clamp((value - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static bool TryInterpolatePolyline(
        IReadOnlyList<SKPoint> points,
        float distance,
        out SKPoint position,
        out SKPoint tangent)
    {
        position = SKPoint.Empty;
        tangent = SKPoint.Empty;

        if (points.Count < 2 || distance < 0f)
            return false;

        float accumulatedDistance = 0f;

        for (int i = 0; i < points.Count - 1; i++)
        {
            SKPoint a = points[i];
            SKPoint b = points[i + 1];
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            float segmentLength = MathF.Sqrt(dx * dx + dy * dy);

            if (segmentLength <= 0.001f)
                continue;

            if (accumulatedDistance + segmentLength >= distance)
            {
                float t = Math.Clamp(
                    (distance - accumulatedDistance) / segmentLength,
                    0f,
                    1f);

                position = new SKPoint(
                    a.X + dx * t,
                    a.Y + dy * t);

                tangent = new SKPoint(
                    dx / segmentLength,
                    dy / segmentLength);

                return true;
            }

            accumulatedDistance += segmentLength;
        }

        return false;
    }

    private static List<SKPoint> TraceCoastalRangeDirection(
        LandformTerrainAnalysisResult analysis,
        SKPoint start,
        float initialTangentX,
        float initialTangentY,
        int direction,
        int stepCount,
        float stepLength,
        float nominalOffset,
        float offsetVariation,
        float maximumLength)
    {
        List<SKPoint> points = new(stepCount + 1)
    {
        start
    };

        SKPoint current = start;
        float tracedLength = 0f;

        float tangentX = initialTangentX * direction;
        float tangentY = initialTangentY * direction;

        for (int step = 1; step <= stepCount; step++)
        {
            float t = direction * step / (float)stepCount;

            float targetOffset =
                nominalOffset +
                offsetVariation * GetCoastalOffsetVariation(t);

            if (!TryGetDistanceGradient(
                    analysis,
                    (int)MathF.Round(current.X),
                    (int)MathF.Round(current.Y),
                    out float gradientX,
                    out float gradientY))
            {
                break;
            }

            // Recalculate the local contour tangent. Keep its direction
            // consistent with the previous step to avoid sudden reversals.
            float nextTangentX = -gradientY;
            float nextTangentY = gradientX;

            if (nextTangentX * tangentX +
                nextTangentY * tangentY < 0f)
            {
                nextTangentX = -nextTangentX;
                nextTangentY = -nextTangentY;
            }

            SKPoint candidate = new(
                current.X + nextTangentX * stepLength,
                current.Y + nextTangentY * stepLength);

            // Correct the candidate toward the desired distance contour.
            // This is what allows the inland offset to vary without
            // abandoning the coastline-following path.
            bool corrected = false;

            for (int correction = 0; correction < 4; correction++)
            {
                int x = (int)MathF.Round(candidate.X);
                int y = (int)MathF.Round(candidate.Y);

                if (!analysis.IsLand(x, y))
                    break;

                float actualOffset = analysis.GetDistanceToCoast(x, y);
                float error = targetOffset - actualOffset;

                if (MathF.Abs(error) <= 1.5f)
                {
                    corrected = true;
                    break;
                }

                if (!TryGetDistanceGradient(
                        analysis,
                        x,
                        y,
                        out gradientX,
                        out gradientY))
                {
                    break;
                }

                candidate.X += gradientX * error;
                candidate.Y += gradientY * error;
            }

            int candidateX = (int)MathF.Round(candidate.X);
            int candidateY = (int)MathF.Round(candidate.Y);

            if (!corrected ||
                !analysis.IsLand(candidateX, candidateY))
            {
                break;
            }

            float finalDistance = analysis.GetDistanceToCoast(
                candidateX,
                candidateY);

            if (MathF.Abs(finalDistance - targetOffset) > 3f)
                break;

            float segmentX = candidate.X - current.X;
            float segmentY = candidate.Y - current.Y;
            float segmentLength = MathF.Sqrt(
                segmentX * segmentX + segmentY * segmentY);

            // Stop before the next segment would exceed this direction's
            // share of the overall coastal-range length budget.
            if (tracedLength + segmentLength > maximumLength)
                break;

            points.Add(candidate);
            tracedLength += segmentLength;
            current = candidate;

            tangentX = nextTangentX;
            tangentY = nextTangentY;
        }

        return points;
    }

    private static float CalculatePolylineLength(
        IReadOnlyList<SKPoint> points)
    {
        float length = 0f;

        for (int i = 1; i < points.Count; i++)
        {
            float dx = points[i].X - points[i - 1].X;
            float dy = points[i].Y - points[i - 1].Y;

            length += MathF.Sqrt(dx * dx + dy * dy);
        }

        return length;
    }

    private static float GetCoastalOffsetVariation(float t)
    {
        // Two broad, smooth waves. Both are zero at the starting
        // location, so the two independently traced halves join
        // without an offset discontinuity.
        return
            0.70f * MathF.Sin(MathF.PI * t) +
            0.30f * MathF.Sin(2f * MathF.PI * t);
    }

    private static bool TryGetDistanceGradient(
        LandformTerrainAnalysisResult analysis,
        int x,
        int y,
        out float gradientX,
        out float gradientY)
    {
        gradientX =
            analysis.GetDistanceToCoast(x + 1, y) -
            analysis.GetDistanceToCoast(x - 1, y);

        gradientY =
            analysis.GetDistanceToCoast(x, y + 1) -
            analysis.GetDistanceToCoast(x, y - 1);

        float lengthSquared =
            gradientX * gradientX +
            gradientY * gradientY;

        if (lengthSquared < 0.0001f)
        {
            gradientX = 0f;
            gradientY = 0f;
            return false;
        }

        float inverseLength = 1f / MathF.Sqrt(lengthSquared);

        gradientX *= inverseLength;
        gradientY *= inverseLength;

        return true;
    }

    private static List<SKPoint>? CreateInteriorMountainRange(
        LandformTerrainAnalysisResult analysis,
        Random random)
    {
        for (int attempt = 0; attempt < 32; attempt++)
        {
            if (!TryFindCenter(
                    analysis,
                    random,
                    16f,
                    out SKPoint center,
                    out float clearance))
            {
                return null;
            }

            float width = clearance * random.NextFloat(0.10f, 0.16f);

            float halfLength = Math.Min(
                clearance * random.NextFloat(1.8f, 2.8f),
                width * random.NextFloat(8f, 12f));

            float angle = random.NextFloat(0f, MathF.Tau);

            float directionX = MathF.Cos(angle);
            float directionY = MathF.Sin(angle);

            float perpendicularX = -directionY;
            float perpendicularY = directionX;

            float bend = width * random.NextFloat(0.35f, 0.85f);

            List<SKPoint> centerline = new(13);

            for (int i = 0; i < 13; i++)
            {
                float t = -1f + (2f * i / 12f);

                float lateralOffset =
                    MathF.Sin(t * MathF.PI) * bend;

                centerline.Add(new SKPoint(
                    center.X +
                    directionX * halfLength * t +
                    perpendicularX * lateralOffset,
                    center.Y +
                    directionY * halfLength * t +
                    perpendicularY * lateralOffset));
            }

            float widthVariation = random.NextFloat(0.12f, 0.28f);

            if (!ValidateRangeFootprint(
                    analysis,
                    centerline,
                    width * (1f + widthVariation)))
            {
                continue;
            }

            return centerline;
        }

        return null;
    }

    private static bool ValidateRangeFootprint(
        LandformTerrainAnalysisResult analysis,
        IReadOnlyList<SKPoint> centerline,
        float halfWidth)
    {
        const int samplesPerSegment = 8;
        const int crossSectionSamples = 8;

        for (int segment = 0; segment < centerline.Count - 1; segment++)
        {
            SKPoint a = centerline[segment];
            SKPoint b = centerline[segment + 1];

            float dx = b.X - a.X;
            float dy = b.Y - a.Y;

            float segmentLength = MathF.Sqrt(dx * dx + dy * dy);

            if (segmentLength < 0.001f)
                continue;

            float perpendicularX = -dy / segmentLength;
            float perpendicularY = dx / segmentLength;

            for (int sample = 0; sample <= samplesPerSegment; sample++)
            {
                float t = sample / (float)samplesPerSegment;

                float centerX = a.X + dx * t;
                float centerY = a.Y + dy * t;

                // Test the entire cross-section, including both edges.
                for (int cross = 0; cross <= crossSectionSamples; cross++)
                {
                    float across = -1f +
                        2f * cross / crossSectionSamples;

                    int x = (int)MathF.Round(
                        centerX + perpendicularX * halfWidth * across);

                    int y = (int)MathF.Round(
                        centerY + perpendicularY * halfWidth * across);

                    if (!analysis.IsLand(x, y))
                        return false;
                }
            }
        }

        return true;
    }


    private static HighlandFeature? CreateHighland(
        LandformTerrainAnalysisResult analysis,
        LandformTerrainProfile profile,
        Random random)
    {
        if (!TryFindCenter(
                analysis,
                random,
                8f,
                out SKPoint center,
                out float clearance))
        {
            return null;
        }

        return new HighlandFeature
        {
            Center = center,
            RadiusX = clearance * random.NextFloat(0.55f, 0.72f),
            RadiusY = clearance * random.NextFloat(0.55f, 0.72f),
            Elevation = profile.MaximumPeakElevation *
                        random.NextFloat(0.30f, 0.55f),
            EdgeFalloffExponent = random.NextFloat(1.2f, 1.8f),
            ShapeIrregularity = random.NextFloat(0.12f, 0.25f),
            RotationRadians = random.NextFloat(0f, MathF.Tau)
        };
    }

    private static IcecapHighlandFeature? CreateIcecapHighland(
        LandformTerrainAnalysisResult analysis,
        LandformTerrainProfile profile,
        Random random)
    {
        if (!TryFindCenter(
                analysis,
                random,
                8f,
                out SKPoint center,
                out float clearance))
        {
            return null;
        }

        return new IcecapHighlandFeature
        {
            Center = center,
            RadiusX = clearance * random.NextFloat(0.55f, 0.75f),
            RadiusY = clearance * random.NextFloat(0.55f, 0.75f),
            Elevation = profile.MaximumPeakElevation *
                        random.NextFloat(0.30f, 0.60f),
            EdgeFalloffExponent = random.NextFloat(1.2f, 1.7f),
            ShapeIrregularity = random.NextFloat(0.08f, 0.18f),
            RotationRadians = random.NextFloat(0f, MathF.Tau)
        };
    }

    private static AtollHighlandFeature? CreateAtollHighland(
        LandformTerrainAnalysisResult analysis,
        LandformTerrainProfile profile,
        Random random)
    {
        if (!TryFindCenter(
                analysis,
                random,
                8f,
                out SKPoint center,
                out float clearance))
        {
            return null;
        }

        return new AtollHighlandFeature
        {
            Center = center,
            RadiusX = clearance * random.NextFloat(0.60f, 0.78f),
            RadiusY = clearance * random.NextFloat(0.60f, 0.78f),
            Elevation = profile.MaximumPeakElevation *
                        random.NextFloat(0.35f, 0.65f),
            EdgeFalloffExponent = random.NextFloat(1.1f, 1.5f),
            ShapeIrregularity = random.NextFloat(0.05f, 0.14f),
            RotationRadians = random.NextFloat(0f, MathF.Tau)
        };
    }

    private static DepressionFeature? CreateDepression(
        LandformTerrainAnalysisResult analysis,
        LandformTerrainProfile profile,
        Random random)
    {
        if (profile.MaximumDepressionDepth <= 0f ||
            analysis.MaximumInteriorDistance < 10f ||
            profile.SizeFactor < 0.12f)
        {
            return null;
        }

        if (!TryFindCenter(
                analysis,
                random,
                10f,
                out SKPoint center,
                out float clearance))
        {
            return null;
        }

        float nominalRadius = Math.Min(
            analysis.MaximumInteriorDistance *
                random.NextFloat(0.12f, 0.20f),
            clearance * 0.40f);

        if (nominalRadius < 4f)
            return null;

        float basinDepth =
            profile.MaximumDepressionDepth *
            random.NextFloat(0.25f, 0.90f);

        bool hasRim =
            profile.MaximumPeakElevation > 0f &&
            random.NextSingle() < 0.55f;

        bool hasCentralPeak =
            profile.MaximumPeakElevation > 0f &&
            random.NextSingle() < 0.30f;

        float centralPeakHeight = 0f;

        if (hasCentralPeak)
        {
            // The peak rises above the surrounding terrain, rather
            // than merely rising partway up the basin.
            centralPeakHeight =
                basinDepth +
                profile.MaximumPeakElevation *
                random.NextFloat(0.10f, 0.30f);
        }

        return new DepressionFeature
        {
            Center = center,
            BasinRadiusX =
                nominalRadius * random.NextFloat(0.85f, 1.10f),
            BasinRadiusY =
                nominalRadius * random.NextFloat(0.85f, 1.10f),
            BasinDepth = basinDepth,
            BasinFloorFlatness = random.NextFloat(0.15f, 0.45f),
            BasinFalloffExponent = random.NextFloat(1.7f, 2.5f),
            BasinIrregularity = random.NextFloat(0.08f, 0.20f),

            HasElevatedRim = hasRim,
            RimHeight = hasRim
                ? profile.MaximumPeakElevation *
                  random.NextFloat(0.05f, 0.15f)
                : 0f,
            RimWidth = random.NextFloat(0.15f, 0.30f),
            RimIrregularity = random.NextFloat(0.10f, 0.25f),

            HasCentralPeak = hasCentralPeak,
            CentralPeakHeight = centralPeakHeight,
            CentralPeakRadius = hasCentralPeak
                ? nominalRadius * random.NextFloat(0.15f, 0.30f)
                : 0f,
            CentralPeakFalloffExponent = random.NextFloat(1.7f, 2.5f),

            RotationRadians = random.NextFloat(0f, MathF.Tau)
        };
    }

    private static bool TryFindCenter(
        LandformTerrainAnalysisResult analysis,
        Random random,
        float minimumClearance,
        out SKPoint center,
        out float clearance)
    {
        SKRect bounds = analysis.RasterBounds;

        int left = (int)bounds.Left;
        int top = (int)bounds.Top;
        int right = (int)bounds.Right;
        int bottom = (int)bounds.Bottom;

        center = SKPoint.Empty;
        clearance = 0f;

        if (right <= left || bottom <= top)
            return false;

        for (int attempt = 0; attempt < 256; attempt++)
        {
            int x = random.Next(left, right);
            int y = random.Next(top, bottom);

            if (!analysis.IsLand(x, y))
                continue;

            float distance = analysis.GetDistanceToCoast(x, y);

            if (distance < minimumClearance)
                continue;

            center = new SKPoint(x, y);
            clearance = distance;
            return true;
        }

        return false;
    }

    private static float NextFloat(
        this Random random,
        float minimum,
        float maximum)
    {
        return minimum + random.NextSingle() * (maximum - minimum);
    }
}
