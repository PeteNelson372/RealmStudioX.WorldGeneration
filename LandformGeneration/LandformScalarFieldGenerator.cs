
namespace RealmStudioX.WorldGeneration.LandformGeneration;

using SkiaSharp;

/// <summary>
/// Converts a LandformSkeleton into a continuous scalar field.
/// </summary>
public sealed class LandformScalarFieldGenerator
{
    private const int MaximumGridDimension = 512;

    private const float SmoothUnionFactor = 0.01f;

    // The maximum combined noise displacement is approximately
    // 8.8% of the geometry's minimum dimension.
    // 20% provides additional room for that displacement.
    private const float CoastlinePaddingFraction = 0.20f;

    public LandformScalarField Generate(
        LandformSkeleton skeleton)
    {
        ArgumentNullException.ThrowIfNull(skeleton);

        if (skeleton.Branches.Count == 0)
        {
            throw new InvalidOperationException(
                "The skeleton contains no branches.");
        }

        // Calculate the actual skeleton envelope, including widths.
        float left = float.PositiveInfinity;
        float top = float.PositiveInfinity;
        float right = float.NegativeInfinity;
        float bottom = float.NegativeInfinity;

        foreach (LandformSkeletonBranch branch in skeleton.Branches)
        {
            foreach (LandformSkeletonPoint point in branch.Points)
            {
                SKPoint position = point.Position;
                float halfWidth = point.HalfWidth;

                if (!float.IsFinite(position.X) ||
                    !float.IsFinite(position.Y) ||
                    !float.IsFinite(halfWidth) ||
                    halfWidth < 0f)
                {
                    throw new InvalidOperationException(
                        "The skeleton contains invalid geometry.");
                }

                left = Math.Min(left, position.X - halfWidth);
                top = Math.Min(top, position.Y - halfWidth);
                right = Math.Max(right, position.X + halfWidth);
                bottom = Math.Max(bottom, position.Y + halfWidth);
            }
        }

        if (!float.IsFinite(left) ||
            !float.IsFinite(top) ||
            !float.IsFinite(right) ||
            !float.IsFinite(bottom) ||
            right <= left ||
            bottom <= top)
        {
            throw new InvalidOperationException(
                "The skeleton has invalid or empty geometry bounds.");
        }

        SKRect geometryBounds = new(
            left,
            top,
            right,
            bottom);

        float minimumDimension = Math.Min(
            geometryBounds.Width,
            geometryBounds.Height);

        // Add sufficient water around the complete geometry.
        float padding = Math.Max(
            minimumDimension * CoastlinePaddingFraction,
            1f);

        SKRect generationBounds = new(
            geometryBounds.Left - padding,
            geometryBounds.Top - padding,
            geometryBounds.Right + padding,
            geometryBounds.Bottom + padding);

        int width;
        int height;

        CalculateGridDimensions(
            generationBounds,
            out width,
            out height);

        var values = new float[height, width];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
                values[y, x] = float.NegativeInfinity;
        }

        float cellWidth =
            generationBounds.Width / (width - 1f);

        float cellHeight =
            generationBounds.Height / (height - 1f);

        float smoothness =
            minimumDimension * SmoothUnionFactor;

        foreach (LandformSkeletonBranch branch in skeleton.Branches)
        {
            IReadOnlyList<LandformSkeletonPoint> points =
                branch.Points;

            for (int i = 0; i < points.Count - 1; i++)
            {
                RasterizeSegment(
                    points[i],
                    points[i + 1],
                    generationBounds,
                    values,
                    width,
                    height,
                    cellWidth,
                    cellHeight,
                    smoothness);
            }
        }

        // Uninfluenced positions are water.
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (float.IsNegativeInfinity(values[y, x]))
                    values[y, x] = -minimumDimension;
            }
        }

        return new LandformScalarField(
            values,
            geometryBounds,
            generationBounds,
            skeleton.Seed);
    }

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

        float expansion = maximumWidth + smoothness * 2f;

        float left = Math.Min(a.X, b.X) - expansion;
        float right = Math.Max(a.X, b.X) + expansion;
        float top = Math.Min(a.Y, b.Y) - expansion;
        float bottom = Math.Max(a.Y, b.Y) + expansion;

        // Do not silently truncate skeleton geometry.
        if (left < bounds.Left ||
            right > bounds.Right ||
            top < bounds.Top ||
            bottom > bounds.Bottom)
        {
            throw new InvalidOperationException(
                "The scalar field does not contain the complete skeleton segment.");
        }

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
}
