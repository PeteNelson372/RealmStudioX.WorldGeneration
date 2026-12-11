
namespace RealmStudioX.WorldGeneration.LandformGeneration;

using RealmStudioX.WorldGeneration.LandformGeneration.IslandGeneration;
using SkiaSharp;

public sealed class LandformCoastlineDistorter
{
    // Spatial frequencies, measured relative to the smaller
    // dimension of the generation bounds.
    private const float LargeFrequency = 2.5f;
    private const float MediumFrequency = 8.0f;
    private const float FineFrequency = 24.0f;

    // Noise amplitudes, relative to the smaller bounds dimension.
    private const float LargeAmplitude = 0.055f;
    private const float MediumAmplitude = 0.025f;
    private const float FineAmplitude = 0.008f;

    // Noise influence fades to zero at this distance from sea level.
    private const float CoastlineBandWidth = 0.16f;

    public LandformScalarField Distort(LandformScalarField source)
    {
        ArgumentNullException.ThrowIfNull(source);

        float minimumDimension = Math.Min(
            source.GeometryBounds.Width,
            source.GeometryBounds.Height);

        float largeAmplitude = minimumDimension * LargeAmplitude;
        float mediumAmplitude = minimumDimension * MediumAmplitude;
        float fineAmplitude = minimumDimension * FineAmplitude;
        float bandWidth = minimumDimension * CoastlineBandWidth;

        CreateNoise(
            source.Seed,
            out var noise,
            out float largeOffsetX,
            out float largeOffsetY,
            out float mediumOffsetX,
            out float mediumOffsetY,
            out float fineOffsetX,
            out float fineOffsetY);

        float[,] values = new float[source.Height, source.Width];

        float left = source.GenerationBounds.Left;
        float top = source.GenerationBounds.Top;

        for (int y = 0; y < source.Height; y++)
        {
            for (int x = 0; x < source.Width; x++)
            {
                float originalValue = source.GetValue(x, y);

                float distanceFromCoast = MathF.Abs(originalValue);

                float influence = 1f -
                    Math.Clamp(distanceFromCoast / bandWidth, 0f, 1f);

                influence = influence * influence *
                    (3f - 2f * influence);

                if (influence <= 0f)
                {
                    values[y, x] = originalValue;
                    continue;
                }

                float worldX = left +
                    x * source.GenerationBounds.Width /
                    (source.Width - 1f);

                float worldY = top +
                    y * source.GenerationBounds.Height /
                    (source.Height - 1f);

                float displacement = GetDisplacement(
                    noise,
                    worldX,
                    worldY,
                    minimumDimension,
                    largeAmplitude,
                    mediumAmplitude,
                    fineAmplitude,
                    largeOffsetX,
                    largeOffsetY,
                    mediumOffsetX,
                    mediumOffsetY,
                    fineOffsetX,
                    fineOffsetY);

                values[y, x] = originalValue +
                    displacement * influence;
            }
        }

        return new LandformScalarField(
            values,
            source.GeometryBounds,
            source.GenerationBounds,
            source.Seed);
    }

    public static SKBitmap CreateChangeMask(
        LandformScalarField before,
        LandformScalarField after)
    {
        if (before.Width != after.Width ||
            before.Height != after.Height)
        {
            throw new ArgumentException(
                "Scalar fields must have identical dimensions.");
        }

        var bitmap = new SKBitmap(
            new SKImageInfo(
                before.Width,
                before.Height,
                SKColorType.Rgba8888,
                SKAlphaType.Opaque));

        for (int y = 0; y < before.Height; y++)
        {
            for (int x = 0; x < before.Width; x++)
            {
                bool wasLand =
                    before.GetValue(x, y) >= LandformScalarField.SeaLevel;

                bool isLand =
                    after.GetValue(x, y) >= LandformScalarField.SeaLevel;

                SKColor color = (wasLand, isLand) switch
                {
                    (true, true) => SKColors.White,
                    (false, false) => SKColors.Black,
                    (true, false) => SKColors.Red,
                    (false, true) => SKColors.Lime,
                };

                bitmap.SetPixel(x, y, color);
            }
        }

        return bitmap;
    }

    /// <summary>
    /// Distorts coastline points using the same multi-scale noise
    /// used by the scalar-field distortion algorithm.
    ///
    /// Displacement is applied vertically. This is intended for
    /// coastlines whose irregularity should vary along the X axis,
    /// such as the equator-facing edge of a polar icecap.
    /// </summary>
    public IReadOnlyList<SKPoint> DistortCoastline(
        IReadOnlyList<SKPoint> coastline,
        int seed,
        float minimumDimension)
    {
        ArgumentNullException.ThrowIfNull(coastline);

        if (coastline.Count == 0)
            return [];

        if (!float.IsFinite(minimumDimension) ||
            minimumDimension <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(minimumDimension));
        }

        float largeAmplitude = minimumDimension * LargeAmplitude;
        float mediumAmplitude = minimumDimension * MediumAmplitude;
        float fineAmplitude = minimumDimension * FineAmplitude;

        CreateNoise(
            seed,
            out var noise,
            out float largeOffsetX,
            out float largeOffsetY,
            out float mediumOffsetX,
            out float mediumOffsetY,
            out float fineOffsetX,
            out float fineOffsetY);

        var distorted = new SKPoint[coastline.Count];

        for (int i = 0; i < coastline.Count; i++)
        {
            SKPoint point = coastline[i];

            float displacement = GetDisplacement(
                noise,
                point.X,
                point.Y,
                minimumDimension,
                largeAmplitude,
                mediumAmplitude,
                fineAmplitude,
                largeOffsetX,
                largeOffsetY,
                mediumOffsetX,
                mediumOffsetY,
                fineOffsetX,
                fineOffsetY);

            distorted[i] = new SKPoint(
                point.X,
                point.Y + displacement);
        }

        return distorted;
    }

    private static void CreateNoise(
        int seed,
        out IslandGeometryGenerator.SimplexNoise noise,
        out float largeOffsetX,
        out float largeOffsetY,
        out float mediumOffsetX,
        out float mediumOffsetY,
        out float fineOffsetX,
        out float fineOffsetY)
    {
        // Use a separate deterministic random sequence for the
        // noise generator. This does not affect skeleton generation.
        int noiseSeed = unchecked(seed ^ (int)0x5EED1234);

        var random =
            new IslandGeometryGenerator.DeterministicRandom(noiseSeed);

        noise = new IslandGeometryGenerator.SimplexNoise(random);

        largeOffsetX = random.NextFloat(-1000f, 1000f);
        largeOffsetY = random.NextFloat(-1000f, 1000f);

        mediumOffsetX = random.NextFloat(-1000f, 1000f);
        mediumOffsetY = random.NextFloat(-1000f, 1000f);

        fineOffsetX = random.NextFloat(-1000f, 1000f);
        fineOffsetY = random.NextFloat(-1000f, 1000f);
    }

    private static float GetDisplacement(
        IslandGeometryGenerator.SimplexNoise noise,
        float worldX,
        float worldY,
        float minimumDimension,
        float largeAmplitude,
        float mediumAmplitude,
        float fineAmplitude,
        float largeOffsetX,
        float largeOffsetY,
        float mediumOffsetX,
        float mediumOffsetY,
        float fineOffsetX,
        float fineOffsetY)
    {
        float nx = worldX / minimumDimension;
        float ny = worldY / minimumDimension;

        float largeNoise = noise.Sample(
            nx * LargeFrequency + largeOffsetX,
            ny * LargeFrequency + largeOffsetY);

        float mediumNoise = noise.Sample(
            nx * MediumFrequency + mediumOffsetX,
            ny * MediumFrequency + mediumOffsetY);

        float fineNoise = noise.Sample(
            nx * FineFrequency + fineOffsetX,
            ny * FineFrequency + fineOffsetY);

        return
            largeNoise * largeAmplitude +
            mediumNoise * mediumAmplitude +
            fineNoise * fineAmplitude;
    }
}
