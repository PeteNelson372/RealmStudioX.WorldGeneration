
namespace RealmStudioX.WorldGeneration.HeightMapGeneration;

using SkiaSharp;

/// <summary>
/// Evaluates the elevation contribution of an individual mountain,
/// including its broad foothill region and progressively steeper slopes.
///
/// The returned value is an elevation contribution above the underlying
/// terrain, not an absolute world elevation.
/// </summary>
public static class MountainElevationEvaluator
{
    private static readonly (float Radius, float Elevation)[] Profile =
    [
        (0.00f, 1.00f),
        (0.10f, 0.98f),
        (0.25f, 0.90f),
        (0.42f, 0.76f),
        (0.58f, 0.55f),
        (0.73f, 0.32f),
        (0.87f, 0.12f),
        (1.00f, 0.00f)
    ];

    /// <summary>
    /// Returns the mountain's elevation contribution at a world position.
    /// </summary>
    public static float Evaluate(
        float worldX,
        float worldY,
        MountainFeature mountain,
        int seed)
    {
        ArgumentNullException.ThrowIfNull(mountain);

        if (mountain.RadiusX <= 0f ||
            mountain.RadiusY <= 0f ||
            mountain.PeakElevation <= 0f)
        {
            return 0f;
        }

        float dx = worldX - mountain.Center.X;
        float dy = worldY - mountain.Center.Y;

        float cos = MathF.Cos(mountain.RotationRadians);
        float sin = MathF.Sin(mountain.RotationRadians);

        float localX = dx * cos + dy * sin;
        float localY = -dx * sin + dy * cos;

        // Normalize against the main mountain footprint.
        float nx = localX / mountain.RadiusX;
        float ny = localY / mountain.RadiusY;

        float radius = MathF.Sqrt(nx * nx + ny * ny);

        if (radius >= mountain.FoothillRadiusMultiplier)
            return 0f;

        float angle = MathF.Atan2(ny, nx);

        // Introduce gentle directional asymmetry. This changes the
        // extent of the slopes without changing the summit elevation.
        float direction =
            angle - mountain.SlopeDirectionRadians;

        float asymmetry = Math.Clamp(
            mountain.SlopeAsymmetry,
            0f,
            0.45f);

        float directionalScale =
            1f + asymmetry * MathF.Cos(direction);

        radius /= directionalScale;

        // Deterministic angular irregularity. Multiple frequencies
        // prevent the mountain from having a perfectly elliptical outline.
        float irregularity = Math.Clamp(
            mountain.FoothillIrregularity,
            0f,
            0.5f);

        float phase = GetPhase(seed);

        float angularVariation =
            MathF.Sin(angle * 3f + phase) * 0.45f +
            MathF.Sin(angle * 5f - phase * 1.7f) * 0.30f +
            MathF.Sin(angle * 9f + phase * 2.3f) * 0.25f;

        radius *= 1f + angularVariation * irregularity;

        float normalizedRadius =
            radius / mountain.FoothillRadiusMultiplier;

        normalizedRadius = Math.Clamp(
            normalizedRadius,
            0f,
            1f);

        float elevationFraction =
            EvaluateProfile(normalizedRadius);

        return mountain.PeakElevation * elevationFraction;
    }

    private static float EvaluateProfile(float radius)
    {
        if (radius <= Profile[0].Radius)
            return Profile[0].Elevation;

        for (int i = 1; i < Profile.Length; i++)
        {
            var previous = Profile[i - 1];
            var current = Profile[i];

            if (radius > current.Radius)
                continue;

            float t =
                (radius - previous.Radius) /
                (current.Radius - previous.Radius);

            // Smooth interpolation between profile control points.
            t = t * t * (3f - 2f * t);

            return previous.Elevation +
                   (current.Elevation - previous.Elevation) * t;
        }

        return 0f;
    }

    private static float GetPhase(int seed)
    {
        unchecked
        {
            uint value = (uint)seed;

            value ^= value >> 16;
            value *= 0x7FEB352Du;
            value ^= value >> 15;
            value *= 0x846CA68Bu;
            value ^= value >> 16;

            return value / (float)uint.MaxValue * MathF.Tau;
        }
    }
}
