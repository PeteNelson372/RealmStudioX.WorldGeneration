
namespace RealmStudioX.WorldGeneration.LandformGeneration;

using RealmStudioX.WorldGeneration.LandformGeneration.IslandGeneration;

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
            source.GenerationBounds.Width,
            source.GenerationBounds.Height);

        float largeAmplitude = minimumDimension * LargeAmplitude;
        float mediumAmplitude = minimumDimension * MediumAmplitude;
        float fineAmplitude = minimumDimension * FineAmplitude;
        float bandWidth = minimumDimension * CoastlineBandWidth;

        // Use a separate deterministic random sequence for the
        // noise generator. This does not affect skeleton generation.
        int noiseSeed = unchecked(source.Seed ^ (int)0x5EED1234);

        var random =
            new IslandGeometryGenerator.DeterministicRandom(noiseSeed);

        var noise = new IslandGeometryGenerator.SimplexNoise(random);

        // Independent offsets prevent the three scales from
        // producing correlated patterns.
        float largeOffsetX = random.NextFloat(-1000f, 1000f);
        float largeOffsetY = random.NextFloat(-1000f, 1000f);

        float mediumOffsetX = random.NextFloat(-1000f, 1000f);
        float mediumOffsetY = random.NextFloat(-1000f, 1000f);

        float fineOffsetX = random.NextFloat(-1000f, 1000f);
        float fineOffsetY = random.NextFloat(-1000f, 1000f);

        float[,] values = new float[source.Height, source.Width];

        float left = source.GenerationBounds.Left;
        float top = source.GenerationBounds.Top;

        for (int y = 0; y < source.Height; y++)
        {
            for (int x = 0; x < source.Width; x++)
            {
                float originalValue = source.GetValue(x, y);

                // Only distort values within the coastline band.
                float distanceFromCoast = MathF.Abs(originalValue);

                float influence = 1f -
                    Math.Clamp(distanceFromCoast / bandWidth, 0f, 1f);

                // Smooth the transition at the edge of the band.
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

                // Normalize coordinates so noise frequency remains
                // consistent for differently sized generation areas.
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

                float displacement =
                    largeNoise * largeAmplitude +
                    mediumNoise * mediumAmplitude +
                    fineNoise * fineAmplitude;

                values[y, x] = originalValue +
                    displacement * influence;
            }
        }

        return new LandformScalarField(
            values,
            source.GenerationBounds,
            source.Seed);
    }
}
