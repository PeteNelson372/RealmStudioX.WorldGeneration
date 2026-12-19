
namespace RealmStudioX.WorldGeneration.HeightMapGeneration;

using RealmStudioShapeRenderingLib;
using SkiaSharp;

/// <summary>
/// Applies mountain uplift and broad, noisy foothill uplift as deformations
/// of an existing elevation field.
/// </summary>
public static class MountainElevationWarper
{
    public static void Apply(
        float[,] baseElevation,
        float[,] destination,
        int originX,
        int originY,
        LandformTerrainAnalysisResult land,
        IReadOnlyList<MountainParameters> mountains,
        float maximumElevation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(baseElevation);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(land);
        ArgumentNullException.ThrowIfNull(mountains);

        if (baseElevation.GetLength(0) != destination.GetLength(0) ||
            baseElevation.GetLength(1) != destination.GetLength(1))
        {
            throw new ArgumentException(
                "Base and destination elevation fields must have identical dimensions.");
        }

        int width = baseElevation.GetLength(0);
        int height = baseElevation.GetLength(1);

        for (int y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            for (int x = 0; x < width; x++)
            {
                float original = baseElevation[x, y];

                if (!land.IsLand(originX + x, originY + y))
                {
                    destination[x, y] = 0f;
                    continue;
                }

                float worldX = originX + x;
                float worldY = originY + y;
                float uplift = 0f;

                foreach (MountainParameters mountain in mountains)
                {
                    uplift += EvaluateUplift(mountain, worldX, worldY);
                    uplift += EvaluateFoothillUplift(mountain, worldX, worldY);
                }

                destination[x, y] =
                    Math.Clamp(original + uplift, 0f, maximumElevation);
            }
        }
    }

    /// <summary>
    /// Evaluates the original mountain body. Its profile is intentionally
    /// unchanged so the foothill treatment does not alter summit geometry.
    /// </summary>
    private static float EvaluateUplift(
        MountainParameters mountain,
        float x,
        float y)
    {
        float dx = x - mountain.Center.X;
        float dy = y - mountain.Center.Y;

        float cos = MathF.Cos(mountain.RidgeDirectionRadians);
        float sin = MathF.Sin(mountain.RidgeDirectionRadians);

        float along = dx * cos + dy * sin;
        float across = -dx * sin + dy * cos;

        float nx = along / mountain.CoreRadiusAlongRidge;
        float ny = across / mountain.CoreRadiusAcrossRidge;

        float angle = MathF.Atan2(ny, nx);

        float irregularity = 1f + mountain.ShapeIrregularity * (
            MathF.Sin(angle * 3f + mountain.NoiseSeed * 0.001f) * 0.55f +
            MathF.Sin(angle * 5f + mountain.NoiseSeed * 0.0023f) * 0.30f +
            MathF.Sin(angle * 7f + mountain.NoiseSeed * 0.0031f) * 0.15f);

        // Coast-facing slopes are steeper; the inland side extends farther.
        float inlandX = MathF.Cos(mountain.InlandDirectionRadians);
        float inlandY = MathF.Sin(mountain.InlandDirectionRadians);

        float directionDot =
            (dx * inlandX + dy * inlandY) /
            Math.Max(1f, MathF.Sqrt(dx * dx + dy * dy));

        float asymmetry =
            1f + mountain.CoastSlopeAsymmetry * directionDot;

        float radius =
            MathF.Sqrt(nx * nx + ny * ny) /
            Math.Max(0.55f, irregularity * asymmetry);

        float outer = mountain.OuterRadiusMultiplier;

        if (radius >= outer)
            return 0f;

        // Preserve the existing transition from the mountain's upper
        // profile into its lower shoulder.
        const float transitionRadius = 1.05f;
        const float blendStartRadius = 0.78f;
        const float blendEndRadius = 1.32f;

        float upperProfile =
            EvaluateSummitProfile(mountain, radius);

        float upperAtTransition =
            EvaluateSummitProfile(mountain, transitionRadius);

        float shoulderAtTransition = MathF.Pow(
            1f - transitionRadius / outer,
            mountain.ShoulderExponent);

        float shoulder = MathF.Pow(
            Math.Max(0f, 1f - radius / outer),
            mountain.ShoulderExponent);

        float lowerProfile =
            shoulderAtTransition > 0.000001f
                ? shoulder * (upperAtTransition / shoulderAtTransition)
                : 0f;

        float blendT = Math.Clamp(
            (radius - blendStartRadius) /
            (blendEndRadius - blendStartRadius),
            0f,
            1f);

        float blend = blendT * blendT * (3f - 2f * blendT);

        float profile =
            upperProfile * (1f - blend) +
            lowerProfile * blend;

        return mountain.PeakUplift * Math.Clamp(profile, 0f, 1f);
    }

    /// <summary>
    /// Evaluates the type-specific summit and upper-slope profile.
    /// All profiles have a rounded summit and are normalized to 1 there.
    /// </summary>
    private static float EvaluateSummitProfile(
        MountainParameters mountain,
        float radius)
    {
        switch (mountain.Type)
        {
            case MountainType.FaultBlock:
                {
                    // A broad crest with a relatively abrupt descent.
                    // Coast/inland asymmetry is already applied to the radius,
                    // producing a steeper scarp on the coast-facing side.
                    return 1f - SmoothStep(
                        0f,
                        1.35f,
                        radius);
                }

            case MountainType.Stratovolcano:
                {
                    return EvaluateRoundedConeProfile(
                        radius,
                        mountain,
                        coneRadius: 1.65f,
                        baseSummitCapRadius: 0.38f);
                }

            case MountainType.CinderCone:
                {
                    return EvaluateRoundedConeProfile(
                        radius,
                        mountain,
                        coneRadius: 1.45f,
                        baseSummitCapRadius: 0.30f);
                }

            case MountainType.ShieldVolcano:
                {
                    // Very broad, gently sloping volcanic construction.
                    // The gradual profile should make this visibly wider and
                    // lower-looking than the cone types.
                    return 1f - SmoothStep(
                        0f,
                        2.0f,
                        radius);
                }

            case MountainType.Dome:
            default:
                {
                    // A continuously curved dome. Squared radial distance
                    // gives the summit a zero slope without a flat plateau.
                    const float domeRadius = 1.65f;
                    const float domeExponent = 1.25f;

                    float normalizedRadius = radius / domeRadius;

                    return MathF.Pow(
                        Math.Max(
                            0f,
                            1f - normalizedRadius * normalizedRadius),
                        domeExponent);
                }
        }
    }

    /// <summary>
    /// Evaluates a cone with a rounded summit and continuously descending
    /// flanks. SummitSharpness controls summit concentration, while
    /// SummitFalloff controls the steepness of the flanks.
    /// </summary>
    private static float EvaluateRoundedConeProfile(
        float radius,
        MountainParameters mountain,
        float coneRadius,
        float baseSummitCapRadius)
    {
        if (radius >= coneRadius)
            return 0f;

        // Lower sharpness produces a broader, more rounded summit.
        // Higher sharpness produces a more concentrated summit.
        float sharpness = Math.Clamp(
            mountain.SummitSharpness,
            0.75f,
            3.0f);

        // Lower falloff produces gentler flanks.
        // Higher falloff produces steeper flanks.
        float falloff = Math.Clamp(
            mountain.SummitFalloff,
            0.05f,
            1.0f);

        float summitCapRadius = Math.Clamp(
            baseSummitCapRadius -
            (sharpness - 1.0f) * 0.10f -
            (falloff - 0.30f) * 0.12f,
            0.16f,
            0.45f);

        // The flank exponent controls how quickly elevation falls
        // as the radius approaches the cone's outer boundary.
        float flankExponent = Math.Clamp(
            0.65f +
            sharpness * 0.25f +
            falloff * 0.80f,
            0.80f,
            1.80f);

        float remainingRadius = coneRadius - summitCapRadius;

        // Calculate the summit-cap height so that its slope matches
        // the descending flank at the cap boundary.
        float capHeight =
            (2f * remainingRadius) /
            (2f * remainingRadius +
             flankExponent * summitCapRadius);

        if (radius <= summitCapRadius)
        {
            float capPosition = radius / summitCapRadius;

            // Zero slope at the summit, transitioning smoothly into
            // the descending flank.
            return 1f -
                (1f - capHeight) *
                capPosition * capPosition;
        }

        float flankPosition =
            (coneRadius - radius) / remainingRadius;

        return capHeight * MathF.Pow(
            Math.Max(0f, flankPosition),
            flankExponent);
    }


    /// <summary>
    /// Adds a broad uplifted region surrounding the mountain body.
    /// Its maximum occurs just outside the mountain's existing footprint.
    /// </summary>
    private static float EvaluateFoothillUplift(
        MountainParameters mountain,
        float x,
        float y)
    {
        float dx = x - mountain.Center.X;
        float dy = y - mountain.Center.Y;

        // Give the foothill region an independent orientation.
        float orientation = Hash01(mountain.NoiseSeed, 401) * MathF.PI;

        float cos = MathF.Cos(orientation);
        float sin = MathF.Sin(orientation);

        float along = dx * cos + dy * sin;
        float across = -dx * sin + dy * cos;

        // Randomize the overall dimensions independently.
        float extent = Lerp(
            3.0f,
            5.0f,
            Hash01(mountain.NoiseSeed, 402));

        float aspectRatio = Lerp(
            0.65f,
            1.45f,
            Hash01(mountain.NoiseSeed, 403));

        float radiusAlong =
            mountain.CoreRadiusAlongRidge *
            mountain.OuterRadiusMultiplier *
            extent;

        float radiusAcross =
            mountain.CoreRadiusAcrossRidge *
            mountain.OuterRadiusMultiplier *
            extent *
            aspectRatio;

        float nx = along / radiusAlong;
        float ny = across / radiusAcross;

        float radius = MathF.Sqrt(nx * nx + ny * ny);

        if (radius >= 1f)
            return 0f;

        // Broad, smoothly fading uplift. Unlike the previous annular
        // envelope, this is already contributing beneath the mountain.
        float remaining = 1f - radius;
        float envelope = remaining * remaining * (3f - 2f * remaining);

        // Use several scales of noise to create rolling terrain.
        float broadNoise = ValueNoise(
            nx * 2.2f,
            ny * 2.2f,
            mountain.NoiseSeed,
            411);

        float mediumNoise = ValueNoise(
            nx * 5.0f,
            ny * 5.0f,
            mountain.NoiseSeed,
            412);

        float fineNoise = ValueNoise(
            nx * 10.0f,
            ny * 10.0f,
            mountain.NoiseSeed,
            413);

        float noise =
            broadNoise * 0.55f +
            mediumNoise * 0.30f +
            fineNoise * 0.15f;

        // Modulate the uplift, rather than adding independent elevation.
        // The envelope ensures the noise contribution vanishes at the edge.
        float modulation = Math.Clamp(
            1f + noise * 0.9f,
            0.25f,
            1.75f);

        float upliftFraction = Lerp(
            0.05f,
            0.10f,
            Hash01(mountain.NoiseSeed, 414));

        return mountain.PeakUplift *
               upliftFraction *
               envelope *
               modulation;
    }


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

        float tx = x - x0;
        float ty = y - y0;

        tx = tx * tx * (3f - 2f * tx);
        ty = ty * ty * (3f - 2f * ty);

        float v00 = HashSigned(seed, salt, x0, y0);
        float v10 = HashSigned(seed, salt, x1, y0);
        float v01 = HashSigned(seed, salt, x0, y1);
        float v11 = HashSigned(seed, salt, x1, y1);

        float top = Lerp(v00, v10, tx);
        float bottom = Lerp(v01, v11, tx);

        return Lerp(top, bottom, ty);
    }

    private static float HashSigned(
        int seed,
        int salt,
        int x,
        int y)
    {
        uint value = unchecked(
            (uint)seed ^
            (uint)salt ^
            ((uint)x * 0x9E3779B9u) ^
            ((uint)y * 0x85EBCA6Bu));

        value ^= value >> 16;
        value *= 0x7FEB352Du;
        value ^= value >> 15;
        value *= 0x846CA68Bu;
        value ^= value >> 16;

        return (value / (float)uint.MaxValue) * 2f - 1f;
    }

    private static float Hash01(int seed, int salt)
    {
        return (HashSigned(seed, salt, 0, 0) + 1f) * 0.5f;
    }

    private static float SmoothStep(
        float edge0,
        float edge1,
        float value)
    {
        float t = Math.Clamp(
            (value - edge0) / (edge1 - edge0),
            0f,
            1f);

        return t * t * (3f - 2f * t);
    }

    private static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * t;
    }
}
