
namespace RealmStudioX.WorldGeneration.LandformGeneration.IcecapGeneration;

using SkiaSharp;

public enum IcecapHemisphere
{
    Northern,
    Southern
}

/// <summary>
/// Generates a single continuous polar icecap.
///
/// The icecap follows the pole-facing edge of its generation
/// area and has an irregular coastline facing the equator.
/// </summary>
public static class IcecapGeometryGenerator
{
    private const int CoastlineSampleCount = 96;

    private const float BaseDepthFraction = 0.58f;

    private const float LargeVariation = 0.13f;
    private const float MediumVariation = 0.065f;
    private const float FineVariation = 0.025f;

    private const float MinimumDepthFraction = 0.22f;
    private const float MaximumDepthFraction = 0.88f;

    // Fraction of coastline length used to taper the depth
    // smoothly to zero at the east and west edges.
    private const float EdgeFadeFraction = 0.08f;

    /// <summary>
    /// Generates an icecap inside the supplied selection bounds.
    /// </summary>
    public static LandformGenerationResult Generate(
        SKRect selectionBounds,
        LandformGenerationOptions options,
        IcecapHemisphere hemisphere)
    {
        ArgumentNullException.ThrowIfNull(options);

        ValidateBounds(selectionBounds);
        ValidateHemisphere(hemisphere);

        int seed = options.Seed ?? Random.Shared.Next();
        var random = new Random(seed);

        SKPath geometry = CreateGeometry(
            selectionBounds,
            hemisphere,
            random);

        return new LandformGenerationResult(
            geometry,
            geometry.Bounds,
            seed,
            CoastlineSampleCount + 2);
    }

    /// <summary>
    /// Generates an icecap inside a rotated generation area
    /// and transforms its geometry into map coordinates.
    /// </summary>
    public static LandformGenerationResult Generate(
        LandformGenerationArea area,
        LandformGenerationOptions options,
        IcecapHemisphere hemisphere)
    {
        ArgumentNullException.ThrowIfNull(options);

        ValidateHemisphere(hemisphere);

        using LandformGenerationResult localResult =
            Generate(
                area.LocalBounds,
                options,
                hemisphere);

        SKPath transformedGeometry =
            LandformGenerationGeometry.TransformToMapCoordinates(
                localResult.Geometry,
                area);

        return new LandformGenerationResult(
            transformedGeometry,
            transformedGeometry.Bounds,
            localResult.Seed,
            localResult.PointCount);
    }

    private static SKPath CreateGeometry(
        SKRect bounds,
        IcecapHemisphere hemisphere,
        Random random)
    {
        // Independent deterministic phases ensure that each
        // generation produces a repeatable coastline.
        float largePhase = random.NextSingle() * MathF.Tau;
        float mediumPhase = random.NextSingle() * MathF.Tau;
        float finePhase = random.NextSingle() * MathF.Tau;

        using var builder = new SKPathBuilder
        {
            FillType = SKPathFillType.EvenOdd
        };

        float poleEdgeY =
            hemisphere == IcecapHemisphere.Northern
                ? bounds.Top
                : bounds.Bottom;

        // Start along the pole-facing edge.
        builder.MoveTo(bounds.Left, poleEdgeY);
        builder.LineTo(bounds.Right, poleEdgeY);

        // Trace the irregular coastline from right to left.
        for (int i = CoastlineSampleCount; i >= 0; i--)
        {
            float t = i / (float)CoastlineSampleCount;

            float x = float.Lerp(
                bounds.Left,
                bounds.Right,
                t);

            float depth = GetCoastlineDepth(
                t,
                bounds.Height,
                largePhase,
                mediumPhase,
                finePhase);

            float y =
                hemisphere == IcecapHemisphere.Northern
                    ? bounds.Top + depth
                    : bounds.Bottom - depth;

            builder.LineTo(x, y);
        }

        builder.Close();

        return builder.Snapshot();
    }

    private static float GetCoastlineDepth(
        float t,
        float areaHeight,
        float largePhase,
        float mediumPhase,
        float finePhase)
    {
        float large =
            MathF.Sin(t * MathF.Tau * 1.7f + largePhase);

        float medium =
            MathF.Sin(t * MathF.Tau * 4.2f + mediumPhase);

        float fine =
            MathF.Sin(t * MathF.Tau * 9.0f + finePhase);

        float secondary =
            MathF.Sin(t * MathF.Tau * 2.6f + finePhase * 0.73f);

        float variation =
            large * LargeVariation +
            medium * MediumVariation +
            fine * FineVariation +
            secondary * (LargeVariation * 0.35f);

        float depthFraction = Math.Clamp(
            BaseDepthFraction + variation,
            MinimumDepthFraction,
            MaximumDepthFraction);

        // Smoothly taper the coastline to the pole-facing edge
        // at both ends. This prevents vertical east/west edges.
        float edgeDistance = Math.Min(t, 1f - t);

        float edgeFade = Math.Clamp(
            edgeDistance / EdgeFadeFraction,
            0f,
            1f);

        // Smoothstep interpolation.
        edgeFade = edgeFade * edgeFade *
            (3f - 2f * edgeFade);

        return areaHeight * depthFraction * edgeFade;
    }

    private static void ValidateBounds(SKRect bounds)
    {
        if (!float.IsFinite(bounds.Left) ||
            !float.IsFinite(bounds.Top) ||
            !float.IsFinite(bounds.Right) ||
            !float.IsFinite(bounds.Bottom) ||
            bounds.Width <= 0f ||
            bounds.Height <= 0f)
        {
            throw new ArgumentException(
                "Generation bounds must be finite and have positive dimensions.",
                nameof(bounds));
        }
    }

    private static void ValidateHemisphere(
        IcecapHemisphere hemisphere)
    {
        if (hemisphere is not IcecapHemisphere.Northern
            and not IcecapHemisphere.Southern)
        {
            throw new ArgumentOutOfRangeException(
                nameof(hemisphere));
        }
    }
}
