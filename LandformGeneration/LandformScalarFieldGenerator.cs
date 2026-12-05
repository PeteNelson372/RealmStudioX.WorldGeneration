
namespace RealmStudioX.WorldGeneration.LandformGeneration;

using SkiaSharp;

/// <summary>
/// Converts a LandformSkeleton into a continuous scalar field.
/// </summary>
public sealed class LandformScalarFieldGenerator
{
    private const int MaximumGridDimension = 512;

    private const float SmoothUnionFactor = 0.01f;

    public LandformScalarField Generate(
        LandformSkeleton skeleton)
    {
        ArgumentNullException.ThrowIfNull(skeleton);

        SKRect bounds = skeleton.Bounds;

        ValidateBounds(bounds);

        int width;
        int height;

        CalculateGridDimensions(
            bounds,
            out width,
            out height);

        var values = new float[height, width];

        // Initialize every grid position as water.
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
                values[y, x] = float.NegativeInfinity;
        }

        float cellWidth = bounds.Width / (width - 1);
        float cellHeight = bounds.Height / (height - 1);

        float smoothness = Math.Min(
            bounds.Width,
            bounds.Height) * SmoothUnionFactor;

        foreach (LandformSkeletonBranch branch in skeleton.Branches)
        {
            IReadOnlyList<LandformSkeletonPoint> points =
                branch.Points;

            for (int i = 0; i < points.Count - 1; i++)
            {
                RasterizeSegment(
                    points[i],
                    points[i + 1],
                    bounds,
                    values,
                    width,
                    height,
                    cellWidth,
                    cellHeight,
                    smoothness);
            }
        }

        // Positions not influenced by any branch remain water.
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (float.IsNegativeInfinity(values[y, x]))
                    values[y, x] = -Math.Min(
                        bounds.Width,
                        bounds.Height);
            }
        }

        return new LandformScalarField(
            values,
            bounds,
            skeleton.Seed);
    }

    // -----------------------------------------------------
    // Segment rasterization
    // -----------------------------------------------------

    private static void RasterizeSegment(
        LandformSkeletonPoint first,
        LandformSkeletonPoint second,
        SKRect bounds,
        float[,] values,
        int width,
        int height,
        float cellWidth,
        float cellHeight,
        float smoothness)
    {
        SKPoint a = first.Position;
        SKPoint b = second.Position;

        float dx = b.X - a.X;
        float dy = b.Y - a.Y;

        float lengthSquared = dx * dx + dy * dy;

        float maximumWidth = Math.Max(
            first.HalfWidth,
            second.HalfWidth);

        // Include the smoothing region in the rasterization bounds.
        float expansion = maximumWidth + smoothness * 2f;

        float left = Math.Min(a.X, b.X) - expansion;
        float right = Math.Max(a.X, b.X) + expansion;
        float top = Math.Min(a.Y, b.Y) - expansion;
        float bottom = Math.Max(a.Y, b.Y) + expansion;

        int minX = Math.Clamp(
            (int)MathF.Floor((left - bounds.Left) / cellWidth),
            0,
            width - 1);

        int maxX = Math.Clamp(
            (int)MathF.Ceiling((right - bounds.Left) / cellWidth),
            0,
            width - 1);

        int minY = Math.Clamp(
            (int)MathF.Floor((top - bounds.Top) / cellHeight),
            0,
            height - 1);

        int maxY = Math.Clamp(
            (int)MathF.Ceiling((bottom - bounds.Top) / cellHeight),
            0,
            height - 1);

        for (int y = minY; y <= maxY; y++)
        {
            float worldY = bounds.Top + y * cellHeight;

            for (int x = minX; x <= maxX; x++)
            {
                float worldX = bounds.Left + x * cellWidth;

                float t = 0f;

                if (lengthSquared > 0.000001f)
                {
                    t = (
                        (worldX - a.X) * dx +
                        (worldY - a.Y) * dy
                    ) / lengthSquared;

                    t = Math.Clamp(t, 0f, 1f);
                }

                float closestX = a.X + t * dx;
                float closestY = a.Y + t * dy;

                float distanceX = worldX - closestX;
                float distanceY = worldY - closestY;

                float distance = MathF.Sqrt(
                    distanceX * distanceX +
                    distanceY * distanceY);

                float halfWidth = float.Lerp(
                    first.HalfWidth,
                    second.HalfWidth,
                    t);

                float influence = halfWidth - distance;

                values[y, x] = SmoothMaximum(
                    values[y, x],
                    influence,
                    smoothness);
            }
        }
    }

    // -----------------------------------------------------
    // Smooth union
    // -----------------------------------------------------

    private static float SmoothMaximum(
        float a,
        float b,
        float smoothness)
    {
        if (float.IsNegativeInfinity(a))
            return b;

        if (smoothness <= 0f)
            return Math.Max(a, b);

        float difference = MathF.Abs(a - b);

        float blend = Math.Max(
            smoothness - difference,
            0f);

        return Math.Max(a, b) +
            blend * blend /
            (4f * smoothness);
    }

    // -----------------------------------------------------
    // Grid dimensions
    // -----------------------------------------------------

    private static void CalculateGridDimensions(
        SKRect bounds,
        out int width,
        out int height)
    {
        float scale = MaximumGridDimension /
            Math.Max(bounds.Width, bounds.Height);

        width = Math.Max(
            2,
            (int)MathF.Round(bounds.Width * scale));

        height = Math.Max(
            2,
            (int)MathF.Round(bounds.Height * scale));
    }

    // -----------------------------------------------------
    // Validation
    // -----------------------------------------------------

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
}
