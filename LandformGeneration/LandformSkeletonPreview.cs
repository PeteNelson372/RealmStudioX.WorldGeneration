
namespace RealmStudioX.WorldGeneration.LandformGeneration;

using SkiaSharp;

/// <summary>
/// Renders a LandformSkeleton as a diagnostic bitmap,
/// using different colors for each branch generation.
/// </summary>
public static class LandformSkeletonPreview
{
    public static SKBitmap Render(
        LandformSkeleton skeleton,
        int width,
        int height)
    {
        ArgumentNullException.ThrowIfNull(skeleton);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        var bitmap = new SKBitmap(
            width,
            height,
            SKColorType.Bgra8888,
            SKAlphaType.Premul);

        using var canvas = new SKCanvas(bitmap);

        canvas.Clear(new SKColor(240, 240, 240));

        // -------------------------------------------------
        // Coordinate transformation
        // -------------------------------------------------

        const float padding = 30f;

        SKRect bounds = skeleton.Bounds;

        float scaleX = (width - padding * 2f) / bounds.Width;
        float scaleY = (height - padding * 2f) / bounds.Height;

        float scale = MathF.Min(scaleX, scaleY);

        float offsetX =
            (width - bounds.Width * scale) * 0.5f;

        float offsetY =
            (height - bounds.Height * scale) * 0.5f;

        SKPoint Transform(SKPoint point) =>
            new(
                offsetX + (point.X - bounds.Left) * scale,
                offsetY + (point.Y - bounds.Top) * scale);

        // -------------------------------------------------
        // Paints
        // -------------------------------------------------

        using var boundsPaint = new SKPaint
        {
            Color = SKColors.Gray,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1f,
            IsAntialias = true
        };

        using var primaryPaint = new SKPaint
        {
            Color = new SKColor(25, 65, 135),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2.5f,
            IsAntialias = true
        };

        using var secondaryPaint = new SKPaint
        {
            Color = new SKColor(45, 125, 190),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2f,
            IsAntialias = true
        };

        using var tertiaryPaint = new SKPaint
        {
            Color = new SKColor(225, 125, 45),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2f,
            IsAntialias = true
        };

        using var pointPaint = new SKPaint
        {
            Color = SKColors.DarkRed,
            Style = SKPaintStyle.Fill,
            IsAntialias = true
        };

        using var legendTextPaint = new SKPaint
        {
            Color = SKColors.Black,
            IsAntialias = true
        };

        using var legendFont = new SKFont
        {
            Size = 13f
        };

        // -------------------------------------------------
        // Bounds
        // -------------------------------------------------

        var previewBounds = new SKRect(
            offsetX,
            offsetY,
            offsetX + bounds.Width * scale,
            offsetY + bounds.Height * scale);

        canvas.DrawRect(previewBounds, boundsPaint);

        // -------------------------------------------------
        // Branches
        // -------------------------------------------------

        for (int branchIndex = 0;
             branchIndex < skeleton.Branches.Count;
             branchIndex++)
        {
            LandformSkeletonBranch branch =
                skeleton.Branches[branchIndex];

            SKPaint paint = GetBranchPaint(
                skeleton,
                branchIndex,
                primaryPaint,
                secondaryPaint,
                tertiaryPaint);

            // Draw the branch centerline as individual segments.
            for (int i = 1; i < branch.Points.Count; i++)
            {
                SKPoint previous =
                    Transform(branch.Points[i - 1].Position);

                SKPoint current =
                    Transform(branch.Points[i].Position);

                canvas.DrawLine(
                    previous,
                    current,
                    paint);
            }

            // Draw local width samples.
            foreach (LandformSkeletonPoint point in branch.Points)
            {
                SKPoint position = Transform(point.Position);

                float radius = point.HalfWidth * scale;

                if (radius > 0.5f)
                {
                    canvas.DrawCircle(
                        position,
                        radius,
                        paint);
                }

                canvas.DrawCircle(
                    position,
                    1.5f,
                    pointPaint);
            }
        }

        // -------------------------------------------------
        // Legend
        // -------------------------------------------------

        float legendX = 12f;
        float legendY = height - 48f;

        DrawLegendItem(
            canvas,
            legendX,
            legendY,
            primaryPaint,
            "Primary",
            legendFont,
            legendTextPaint);

        DrawLegendItem(
            canvas,
            legendX + 105f,
            legendY,
            secondaryPaint,
            "Secondary",
            legendFont,
            legendTextPaint);

        DrawLegendItem(
            canvas,
            legendX + 225f,
            legendY,
            tertiaryPaint,
            "Tertiary",
            legendFont,
            legendTextPaint);

        canvas.Flush();

        return bitmap;
    }

    // -----------------------------------------------------
    // Branch generation
    // -----------------------------------------------------

    private static int GetBranchGeneration(
        LandformSkeleton skeleton,
        int branchIndex)
    {
        int generation = 0;
        int currentIndex = branchIndex;

        while (currentIndex >= 0)
        {
            if (currentIndex >= skeleton.Branches.Count)
            {
                throw new InvalidOperationException(
                    "A skeleton branch references an invalid parent index.");
            }

            LandformSkeletonBranch branch =
                skeleton.Branches[currentIndex];

            if (branch.ParentBranchIndex < 0)
                return generation;

            generation++;

            currentIndex = branch.ParentBranchIndex;
        }

        return generation;
    }

    private static SKPaint GetBranchPaint(
        LandformSkeleton skeleton,
        int branchIndex,
        SKPaint primaryPaint,
        SKPaint secondaryPaint,
        SKPaint tertiaryPaint)
    {
        return GetBranchGeneration(skeleton, branchIndex) switch
        {
            0 => primaryPaint,
            1 => secondaryPaint,
            _ => tertiaryPaint
        };
    }

    // -----------------------------------------------------
    // Legend
    // -----------------------------------------------------

    private static void DrawLegendItem(
        SKCanvas canvas,
        float x,
        float y,
        SKPaint paint,
        string label,
        SKFont font,
        SKPaint textPaint)
    {
        canvas.DrawLine(
            x,
            y,
            x + 22f,
            y,
            paint);

        canvas.DrawText(
            label,
            x + 29f,
            y + 4f,
            SKTextAlign.Left,
            font,
            textPaint);
    }
}
