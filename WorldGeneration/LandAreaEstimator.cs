
namespace RealmStudioX.WorldGeneration.WorldGeneration;

using RealmStudioX.WorldGeneration.LandformGeneration;
using SkiaSharp;

public static class LandAreaEstimator
{
    private const int DefaultSampleWidth = 512;

    public static float EstimateCoverage(
        SKRect mapBounds,
        IEnumerable<LandformGenerationResult> landforms,
        int sampleWidth = DefaultSampleWidth)
    {
        ArgumentNullException.ThrowIfNull(landforms);

        if (!float.IsFinite(mapBounds.Left) ||
            !float.IsFinite(mapBounds.Top) ||
            !float.IsFinite(mapBounds.Right) ||
            !float.IsFinite(mapBounds.Bottom) ||
            mapBounds.Width <= 0f ||
            mapBounds.Height <= 0f)
        {
            throw new ArgumentException(
                "Map bounds must have finite, positive dimensions.",
                nameof(mapBounds));
        }

        if (sampleWidth < 1)
            throw new ArgumentOutOfRangeException(nameof(sampleWidth));

        LandformGenerationResult[] items = [.. landforms];

        if (items.Length == 0)
            return 0f;

        int sampleHeight = Math.Max(
            1,
            (int)Math.Round(
                sampleWidth * mapBounds.Height / mapBounds.Width));

        float cellWidth = mapBounds.Width / sampleWidth;
        float cellHeight = mapBounds.Height / sampleHeight;

        int landSamples = 0;

        for (int y = 0; y < sampleHeight; y++)
        {
            float sampleY =
                mapBounds.Top + (y + 0.5f) * cellHeight;

            for (int x = 0; x < sampleWidth; x++)
            {
                float sampleX =
                    mapBounds.Left + (x + 0.5f) * cellWidth;

                foreach (LandformGenerationResult landform in items)
                {
                    if (landform.Geometry.Contains(sampleX, sampleY))
                    {
                        landSamples++;
                        break;
                    }
                }
            }
        }

        return landSamples /
            (float)(sampleWidth * sampleHeight);
    }
}
