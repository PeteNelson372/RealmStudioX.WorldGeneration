
namespace RealmStudioX.WorldGeneration.HeightMapGeneration;

using RealmStudioShapeRenderingLib;
using SkiaSharp;

/// <summary>
/// Finds prominent high points in an existing terrain field and builds
/// mountain descriptions.
/// </summary>
public static class MountainParametersGenerator
{
    // Used only to estimate how many mountains a landform can accommodate.
    // It does not determine the dimensions of individual mountains.
    private const float MountainToContinentAreaRatio = 0.00003f;

    private const float AreaPerMountainFootprint = 4.5f;
    private const int MaximumMountainCount = 18;

    public static IReadOnlyList<MountainParameters> Generate(
        float[,] baseElevation,
        int originX,
        int originY,
        LandformTerrainAnalysisResult land,
        LandformTerrainProfile profile,
        int seed,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(baseElevation);
        ArgumentNullException.ThrowIfNull(land);
        ArgumentNullException.ThrowIfNull(profile);

        int width = baseElevation.GetLength(0);
        int height = baseElevation.GetLength(1);

        if (width == 0 || height == 0)
            return Array.Empty<MountainParameters>();

        float clearance = land.MaximumInteriorDistance;

        if (clearance < 24f || profile.MaximumPeakElevation <= 0f)
            return Array.Empty<MountainParameters>();

        // This estimate is for the count budget only. Actual mountain
        // footprints are calculated individually from type, height and slope.
        float anticipatedFootprintArea =
            land.FilledArea * MountainToContinentAreaRatio;

        if (anticipatedFootprintArea <= 0f)
            return Array.Empty<MountainParameters>();

        int maximumCount = Math.Clamp(
            (int)MathF.Floor(
                land.FilledArea /
                (anticipatedFootprintArea * AreaPerMountainFootprint)),
            0,
            MaximumMountainCount);

        if (maximumCount == 0)
            return Array.Empty<MountainParameters>();

        Random random = new(seed);

        int targetCount = random.Next(maximumCount + 1);

        if (targetCount == 0)
            return Array.Empty<MountainParameters>();

        int searchRadius = Math.Clamp(
            (int)(clearance * 0.12f),
            5,
            24);

        List<Candidate> candidates = new();

        int stride = Math.Max(4, searchRadius / 2);

        float candidateMergeDistance = Math.Max(
            3f,
            searchRadius * 0.75f);

        float candidateMergeDistanceSquared =
            candidateMergeDistance * candidateMergeDistance;

        for (int y = searchRadius; y < height - searchRadius; y += stride)
        {
            cancellationToken.ThrowIfCancellationRequested();

            for (int x = searchRadius; x < width - searchRadius; x += stride)
            {
                int wx = originX + x;
                int wy = originY + y;

                if (!land.IsLand(wx, wy) ||
                    land.GetDistanceToCoast(wx, wy) <
                    Math.Max(18f, clearance * 0.16f))
                {
                    continue;
                }

                int bestX = x;
                int bestY = y;
                float best = baseElevation[x, y];

                for (int yy = Math.Max(1, y - stride);
                     yy <= Math.Min(height - 2, y + stride);
                     yy++)
                {
                    for (int xx = Math.Max(1, x - stride);
                         xx <= Math.Min(width - 2, x + stride);
                         xx++)
                    {
                        if (baseElevation[xx, yy] > best &&
                            land.IsLand(originX + xx, originY + yy))
                        {
                            best = baseElevation[xx, yy];
                            bestX = xx;
                            bestY = yy;
                        }
                    }
                }

                bool localMaximum = true;

                for (int yy = Math.Max(1, bestY - searchRadius);
                     yy <= Math.Min(height - 2, bestY + searchRadius) &&
                     localMaximum;
                     yy += Math.Max(2, searchRadius / 3))
                {
                    for (int xx = Math.Max(1, bestX - searchRadius);
                         xx <= Math.Min(width - 2, bestX + searchRadius);
                         xx += Math.Max(2, searchRadius / 3))
                    {
                        if (baseElevation[xx, yy] >
                            best + profile.MaximumPeakElevation * 0.002f)
                        {
                            localMaximum = false;
                            break;
                        }
                    }
                }

                if (!localMaximum)
                    continue;

                float coast = land.GetDistanceToCoast(
                    originX + bestX,
                    originY + bestY);

                float score =
                    best +
                    Math.Min(coast / clearance, 1f) *
                    profile.MaximumPeakElevation * 0.025f;

                if (!candidates.Any(c =>
                    DistanceSquared(c.X, c.Y, bestX, bestY) <
                    candidateMergeDistanceSquared))
                {
                    candidates.Add(new Candidate(bestX, bestY, score));
                }
            }
        }

        candidates.Sort((a, b) => b.Score.CompareTo(a.Score));

        List<MountainParameters> result = new();

        foreach (Candidate candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (result.Count >= targetCount)
                break;

            int wx = candidate.X + originX;
            int wy = candidate.Y + originY;

            float localClearance = land.GetDistanceToCoast(wx, wy);

            if (localClearance < 18f)
                continue;

            float xxSum = 0f;
            float yySum = 0f;
            float xySum = 0f;

            int sampleRadius = Math.Clamp(searchRadius / 2, 3, 12);

            for (int oy = -sampleRadius; oy <= sampleRadius; oy += 2)
            {
                for (int ox = -sampleRadius; ox <= sampleRadius; ox += 2)
                {
                    int sx = Math.Clamp(candidate.X + ox, 1, width - 2);
                    int sy = Math.Clamp(candidate.Y + oy, 1, height - 2);

                    float gx =
                        (baseElevation[sx + 1, sy] -
                         baseElevation[sx - 1, sy]) * 0.5f;

                    float gy =
                        (baseElevation[sx, sy + 1] -
                         baseElevation[sx, sy - 1]) * 0.5f;

                    xxSum += gx * gx;
                    yySum += gy * gy;
                    xySum += gx * gy;
                }
            }

            float gradientAngle =
                0.5f * MathF.Atan2(
                    2f * xySum,
                    xxSum - yySum);

            float ridgeAngle = gradientAngle + MathF.PI * 0.5f;

            float inlandAngle =
                EstimateInlandDirection(land, wx, wy);

            MountainParameters parameters = CreateParameters(
                random,
                wx,
                wy,
                ridgeAngle,
                inlandAngle,
                land.FilledArea,
                localClearance,
                profile.MaximumPeakElevation);

            parameters.Validate();

            // Compare the actual elliptical outer footprints.
            // A small additional margin prevents them from touching or overlapping.
            if (result.Any(existing =>
                FootprintsOverlap(existing, parameters)))
            {
                continue;
            }

            result.Add(parameters);
        }

        return result;
    }

    private static MountainParameters CreateParameters(
        Random random,
        int x,
        int y,
        float ridgeAngle,
        float inlandAngle,
        float landformArea,
        float localClearance,
        float maximumPeakElevation)
    {
        MountainType type = SelectMountainType(random);

        float alongRatio;
        float acrossRatio;
        float footprintScale;

        float peakMinimum;
        float peakMaximum;
        float summitSharpnessMinimum;
        float summitSharpnessMaximum;
        float summitFalloffMinimum;
        float summitFalloffMaximum;
        float shoulderExponentMinimum;
        float shoulderExponentMaximum;
        float irregularityMinimum;
        float irregularityMaximum;
        float coastAsymmetryMinimum;
        float coastAsymmetryMaximum;

        // The slope factor describes the relative steepness of the mountain:
        // a larger value produces a steeper mountain with a smaller footprint
        // for the same elevation. It is applied consistently when dimensions
        // are constrained by available space.
        float slopeFactor;

        switch (type)
        {
            case MountainType.FaultBlock:
                alongRatio = NextRange(random, 1.65f, 2.15f);
                acrossRatio = NextRange(random, 0.65f, 0.90f);
                slopeFactor = NextRange(random, 0.75f, 1.05f);

                peakMinimum = 0.200f;
                peakMaximum = 0.650f;
                summitSharpnessMinimum = 1.35f;
                summitSharpnessMaximum = 2.10f;
                summitFalloffMinimum = 0.35f;
                summitFalloffMaximum = 0.70f;
                shoulderExponentMinimum = 1.10f;
                shoulderExponentMaximum = 1.45f;
                irregularityMinimum = 0.12f;
                irregularityMaximum = 0.24f;
                coastAsymmetryMinimum = 0.35f;
                coastAsymmetryMaximum = 0.55f;
                footprintScale = 0.75f;
                break;

            case MountainType.Stratovolcano:
                alongRatio = NextRange(random, 1.05f, 1.40f);
                acrossRatio = NextRange(random, 0.95f, 1.20f);
                slopeFactor = NextRange(random, 1.25f, 1.55f);

                peakMinimum = 0.300f;
                peakMaximum = 0.750f;
                summitSharpnessMinimum = 1.10f;
                summitSharpnessMaximum = 2.50f;
                summitFalloffMinimum = 0.40f;
                summitFalloffMaximum = 0.95f;
                shoulderExponentMinimum = 1.05f;
                shoulderExponentMaximum = 1.35f;
                irregularityMinimum = 0.12f;
                irregularityMaximum = 0.25f;
                coastAsymmetryMinimum = 0.15f;
                coastAsymmetryMaximum = 0.35f;
                footprintScale = 0.75f;
                break;

            case MountainType.CinderCone:
                alongRatio = NextRange(random, 0.95f, 1.20f);
                acrossRatio = NextRange(random, 0.95f, 1.20f);
                slopeFactor = NextRange(random, 1.55f, 1.90f);

                peakMinimum = 0.200f;
                peakMaximum = 0.500f;
                summitSharpnessMinimum = 1.40f;
                summitSharpnessMaximum = 2.00f;
                summitFalloffMinimum = 0.35f;
                summitFalloffMaximum = 0.65f;
                shoulderExponentMinimum = 1.05f;
                shoulderExponentMaximum = 1.35f;
                irregularityMinimum = 0.05f;
                irregularityMaximum = 0.16f;
                coastAsymmetryMinimum = 0.05f;
                coastAsymmetryMaximum = 0.20f;
                footprintScale = 0.75f;
                break;

            case MountainType.ShieldVolcano:
                alongRatio = NextRange(random, 1.15f, 1.65f);
                acrossRatio = NextRange(random, 1.05f, 1.45f);
                slopeFactor = NextRange(random, 0.35f, 0.60f);

                peakMinimum = 0.350f;
                peakMaximum = 0.700f;
                summitSharpnessMinimum = 1.0f;
                summitSharpnessMaximum = 1.40f;
                summitFalloffMinimum = 0.20f;
                summitFalloffMaximum = 0.45f;
                shoulderExponentMinimum = 1.35f;
                shoulderExponentMaximum = 1.80f;
                irregularityMinimum = 0.08f;
                irregularityMaximum = 0.20f;
                coastAsymmetryMinimum = 0.05f;
                coastAsymmetryMaximum = 0.20f;
                footprintScale = 0.75f;
                break;

            case MountainType.Dome:
            default:
                alongRatio = NextRange(random, 0.95f, 1.35f);
                acrossRatio = NextRange(random, 0.85f, 1.20f);
                slopeFactor = NextRange(random, 0.75f, 1.10f);

                peakMinimum = 0.250f;
                peakMaximum = 0.500f;
                summitSharpnessMinimum = 1.0f;
                summitSharpnessMaximum = 1.40f;
                summitFalloffMinimum = 0.25f;
                summitFalloffMaximum = 0.55f;
                shoulderExponentMinimum = 1.15f;
                shoulderExponentMaximum = 1.55f;
                irregularityMinimum = 0.08f;
                irregularityMaximum = 0.22f;
                coastAsymmetryMinimum = 0.10f;
                coastAsymmetryMaximum = 0.30f;
                footprintScale = 0.75f;
                break;
        }

        float outerRadiusMultiplier = NextRange(random, 2.8f, 3.8f);

        // Choose the mountain's intended height first.
        float requestedPeakUplift =
            maximumPeakElevation *
            NextRange(random, peakMinimum, peakMaximum);

        // Convert the type-specific slope into a horizontal run.
        //
        // The characteristic landform scale provides the map-space scale.
        // requestedPeakUplift / maximumPeakElevation is dimensionless,
        // so the resulting radius is expressed in map pixels.
        float landformScale = MathF.Sqrt(landformArea);

        float normalizedHeight =
            requestedPeakUplift / maximumPeakElevation;

        float desiredCoreRadius =
            landformScale * normalizedHeight / slopeFactor;

        // Convert the desired core radius to the outer footprint radius.
        // The outer multiplier is part of the actual footprint and must be
        // included when checking available space.
        float desiredOuterRadius =
            desiredCoreRadius * outerRadiusMultiplier;

        // The mountain's major axis is the limiting dimension for clearance.
        // Keep a margin so the outer footprint does not run into the coast.
        float maximumOuterRadius = localClearance * 0.70f;

        float fitScale = desiredOuterRadius > maximumOuterRadius
            ? maximumOuterRadius / desiredOuterRadius
            : 1f;

        // Scale the footprint and elevation together. This preserves the
        // selected mountain's slope rather than making a smaller footprint
        // with the original height.
        float coreScale = desiredCoreRadius * fitScale;

        // Modestly reduce the mountain's horizontal footprint.
        coreScale *= footprintScale;

        float finalPeakUplift = requestedPeakUplift * fitScale;

        return new MountainParameters
        {
            Type = type,

            Center = new SKPoint(x, y),
            RidgeDirectionRadians = ridgeAngle,

            CoreRadiusAlongRidge = coreScale * alongRatio,
            CoreRadiusAcrossRidge = coreScale * acrossRatio,
            OuterRadiusMultiplier = outerRadiusMultiplier,

            PeakUplift = finalPeakUplift,

            SummitSharpness = NextRange(
                random,
                summitSharpnessMinimum,
                summitSharpnessMaximum),

            SummitFalloff = NextRange(
                random,
                summitFalloffMinimum,
                summitFalloffMaximum),

            ShoulderExponent = NextRange(
                random,
                shoulderExponentMinimum,
                shoulderExponentMaximum),

            ShapeIrregularity = NextRange(
                random,
                irregularityMinimum,
                irregularityMaximum),

            CoastSlopeAsymmetry = NextRange(
                random,
                coastAsymmetryMinimum,
                coastAsymmetryMaximum),

            InlandDirectionRadians = inlandAngle,
            NoiseSeed = random.Next()
        };
    }

    private static MountainType SelectMountainType(Random random)
    {
        int choice = random.Next(100);

        return choice switch
        {
            < 15 => MountainType.FaultBlock,
            < 40 => MountainType.Stratovolcano,
            < 50 => MountainType.CinderCone,
            < 70 => MountainType.ShieldVolcano,
            _ => MountainType.Dome
        };
    }

    private static bool FootprintsOverlap(
        MountainParameters a,
        MountainParameters b)
    {
        float dx = b.Center.X - a.Center.X;
        float dy = b.Center.Y - a.Center.Y;

        float distanceSquared = dx * dx + dy * dy;

        if (distanceSquared <= 0.0001f)
            return true;

        float distance = MathF.Sqrt(distanceSquared);

        float radiusA = GetOuterRadiusToward(a, dx, dy);
        float radiusB = GetOuterRadiusToward(b, -dx, -dy);

        const float separationMargin = 0.125f;

        return distance <
            (radiusA + radiusB) * separationMargin;
    }

    private static float GetOuterRadiusToward(
    MountainParameters mountain,
    float directionX,
    float directionY)
    {
        float distance = MathF.Sqrt(
            directionX * directionX +
            directionY * directionY);

        float ux = directionX / distance;
        float uy = directionY / distance;

        float cos = MathF.Cos(mountain.RidgeDirectionRadians);
        float sin = MathF.Sin(mountain.RidgeDirectionRadians);

        float localX = ux * cos + uy * sin;
        float localY = -ux * sin + uy * cos;

        float along = mountain.CoreRadiusAlongRidge;
        float across = mountain.CoreRadiusAcrossRidge;

        float denominator =
            (localX * localX) / (along * along) +
            (localY * localY) / (across * across);

        if (denominator <= 0f)
            return 0f;

        float ellipseRadius = 1f / MathF.Sqrt(denominator);

        return ellipseRadius;
    }

    private static float EstimateInlandDirection(
        LandformTerrainAnalysisResult land,
        int x,
        int y)
    {
        const int d = 3;

        float gx =
            land.GetDistanceToCoast(x + d, y) -
            land.GetDistanceToCoast(x - d, y);

        float gy =
            land.GetDistanceToCoast(x, y + d) -
            land.GetDistanceToCoast(x, y - d);

        return MathF.Abs(gx) + MathF.Abs(gy) > 0.001f
            ? MathF.Atan2(gy, gx)
            : 0f;
    }

    private static float NextRange(
        Random random,
        float min,
        float max)
    {
        return min + random.NextSingle() * (max - min);
    }

    private static float DistanceSquared(
        float ax,
        float ay,
        float bx,
        float by)
    {
        float dx = ax - bx;
        float dy = ay - by;

        return dx * dx + dy * dy;
    }

    private readonly record struct Candidate(
        int X,
        int Y,
        float Score);
}
