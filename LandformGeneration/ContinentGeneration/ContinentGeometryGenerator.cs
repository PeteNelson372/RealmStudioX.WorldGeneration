
namespace RealmStudioX.WorldGeneration.LandformGeneration.ContinentGeneration;

using RealmStudioShapeRenderingLib;
using RealmStudioX.WorldGeneration.LandformGeneration.IslandGeneration;
using RealmStudioX.WorldGeneration.WorldGeneration;
using SkiaSharp;
using System.Threading;

/// <summary>
/// Generates a continent and its surrounding coastal islands.
/// This class has no dependencies on the map model or WPF.
/// </summary>
public static class ContinentGeometryGenerator
{
    private const float StandardGenerationMinimumDimension = 1000f;
    private const int MaximumAttempts = 20;

    private const int MinimumCoastalIslandCount = 0;
    private const int MaximumCoastalIslandCount = 6;

    // Raster validation resolution: pixels per map-coordinate unit.
    private const float OverlapRasterScale = 2f;

    private static readonly SKRect ContinentReferenceBounds = new(0f, 0f, 1000f, 1000f);

    /// <summary>
    /// Generates a continent and its surrounding coastal islands.
    /// Preserves the original API for existing callers.
    /// </summary>
    public static LandformGroupGenerationResult Generate(
        SKRect selectionBounds,
        LandformGenerationOptions options)
    {
        return Generate(
            selectionBounds,
            options,
            progressReporter: null,
            cancellationToken: CancellationToken.None);
    }

    /// <summary>
    /// Generates a continent and its surrounding coastal islands,
    /// reporting progress and observing cancellation between
    /// the individual generation operations.
    /// </summary>
    public static LandformGroupGenerationResult Generate(
        SKRect selectionBounds,
        LandformGenerationOptions options,
        WorldGenerationProgressReporter? progressReporter,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        ValidateBounds(selectionBounds);

        int seed = options.Seed ?? Random.Shared.Next();
        var random = new Random(seed);

        progressReporter?.Report(
            WorldGenerationPhase.LandformGeneration,
            "Preparing continent generation...",
            0,
            1);

        // Generate independently of the allocation dimensions,
        // preserving the allocation's aspect ratio.
        SKRect generationBounds = CreateGenerationBounds(selectionBounds);

        cancellationToken.ThrowIfCancellationRequested();

        LandformGenerationResult mainland = GenerateMainland(
            generationBounds,
            selectionBounds,
            random,
            progressReporter,
            cancellationToken);

        var results = new List<LandformGenerationResult>
        {
            mainland
        };

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            int islandCount = random.Next(
                MinimumCoastalIslandCount,
                MaximumCoastalIslandCount + 1);

            progressReporter?.Report(
                WorldGenerationPhase.LandformGeneration,
                $"Generating {islandCount} coastal island(s)...",
                0,
                Math.Max(1, islandCount));

            GenerateCoastalIslands(
                mainland,
                selectionBounds,
                islandCount,
                random,
                results,
                progressReporter,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            progressReporter?.Report(
                WorldGenerationPhase.LandformGeneration,
                "Validating coastal islands...",
                0,
                1);

            // Remove coastal islands that overlap the mainland.
            RemoveIntersectingCoastalIslands(
                results,
                mainland,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            progressReporter?.Report(
                WorldGenerationPhase.LandformGeneration,
                "Continent generation completed.",
                1,
                1);

            return new LandformGroupGenerationResult(
                results,
                seed);
        }
        catch
        {
            foreach (LandformGenerationResult result in results)
                result.Dispose();

            throw;
        }
    }

    // -------------------------------------------------
    // Final coastal island validation
    // -------------------------------------------------

    private static void RemoveIntersectingCoastalIslands(
        List<LandformGenerationResult> results,
        LandformGenerationResult mainland,
        CancellationToken cancellationToken)
    {
        // Index zero is the mainland. Only validate coastal islands.
        for (int i = results.Count - 1; i >= 1; i--)
        {
            cancellationToken.ThrowIfCancellationRequested();

            LandformGenerationResult island = results[i];

            if (!GeometriesIntersectRasterized(
                    island.Geometry,
                    mainland.Geometry,
                    cancellationToken))
            {
                continue;
            }

            island.Dispose();
            results.RemoveAt(i);
        }
    }

    /// <summary>
    /// Determines whether two filled paths overlap by rasterizing
    /// them into separate masks using the same coordinate system.
    /// </summary>
    private static bool GeometriesIntersectRasterized(
        SKPath first,
        SKPath second,
        CancellationToken cancellationToken)
    {
        SKRect firstBounds = first.Bounds;
        SKRect secondBounds = second.Bounds;

        SKRect overlapBounds = SKRect.Intersect(
            firstBounds,
            secondBounds);

        if (overlapBounds.Width <= 0f ||
            overlapBounds.Height <= 0f)
        {
            return false;
        }

        // Align the raster bounds to the pixel grid.
        float left =
            MathF.Floor(overlapBounds.Left * OverlapRasterScale) /
            OverlapRasterScale;

        float top =
            MathF.Floor(overlapBounds.Top * OverlapRasterScale) /
            OverlapRasterScale;

        float right =
            MathF.Ceiling(overlapBounds.Right * OverlapRasterScale) /
            OverlapRasterScale;

        float bottom =
            MathF.Ceiling(overlapBounds.Bottom * OverlapRasterScale) /
            OverlapRasterScale;

        int width = Math.Max(
            1,
            (int)MathF.Ceiling(
                (right - left) * OverlapRasterScale));

        int height = Math.Max(
            1,
            (int)MathF.Ceiling(
                (bottom - top) * OverlapRasterScale));

        var imageInfo = new SKImageInfo(
            width,
            height,
            SKColorType.Bgra8888,
            SKAlphaType.Premul);

        using var firstMask = new SKBitmap(imageInfo);
        using var secondMask = new SKBitmap(imageInfo);

        using var paint = new SKPaint
        {
            Color = SKColors.White,
            Style = SKPaintStyle.Fill,
            IsAntialias = true
        };

        cancellationToken.ThrowIfCancellationRequested();

        RasterizePath(
            first,
            firstMask,
            left,
            top,
            paint);

        cancellationToken.ThrowIfCancellationRequested();

        RasterizePath(
            second,
            secondMask,
            left,
            top,
            paint);

        cancellationToken.ThrowIfCancellationRequested();

        // Any pixel covered by both paths represents an overlap.
        for (int y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            for (int x = 0; x < width; x++)
            {
                if (firstMask.GetPixel(x, y).Alpha > 0 &&
                    secondMask.GetPixel(x, y).Alpha > 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void RasterizePath(
        SKPath path,
        SKBitmap bitmap,
        float left,
        float top,
        SKPaint paint)
    {
        using var canvas = new SKCanvas(bitmap);

        canvas.Clear(SKColors.Transparent);

        canvas.Scale(
            OverlapRasterScale,
            OverlapRasterScale);

        canvas.Translate(-left, -top);

        canvas.DrawPath(path, paint);

        canvas.Flush();
    }

    // -------------------------------------------------
    // Generation bounds
    // -------------------------------------------------

    private static SKRect CreateGenerationBounds(SKRect targetBounds)
    {
        ValidateBounds(targetBounds);

        float aspectRatio = targetBounds.Width / targetBounds.Height;

        float width;
        float height;

        if (aspectRatio >= 1f)
        {
            height = StandardGenerationMinimumDimension;
            width = height * aspectRatio;
        }
        else
        {
            width = StandardGenerationMinimumDimension;
            height = width / aspectRatio;
        }

        return new SKRect(
            0f,
            0f,
            width,
            height);
    }

    // -------------------------------------------------
    // Mainland generation
    // -------------------------------------------------

    private const float GenerationBoundaryMarginFraction = 0.02f;

    private static LandformGenerationResult GenerateMainland(
        SKRect generationBounds,
        SKRect targetBounds,
        Random random,
        WorldGenerationProgressReporter? progressReporter,
        CancellationToken cancellationToken)
    {
        var skeletonGenerator = new ContinentSkeletonGenerator();
        var fieldGenerator = new LandformScalarFieldGenerator();
        var coastlineDistorter = new LandformCoastlineDistorter();
        var contourExtractor = new LandformContourExtractor();

        float boundaryMargin =
            Math.Min(generationBounds.Width, generationBounds.Height) *
            GenerationBoundaryMarginFraction;

        for (int attempt = 1; attempt <= MaximumAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            progressReporter?.Report(
                WorldGenerationPhase.LandformGeneration,
                $"Generating continent mainland (attempt {attempt} of {MaximumAttempts})...",
                attempt - 1,
                MaximumAttempts);

            var attemptOptions = new LandformGenerationOptions
            {
                Seed = random.Next()
            };

            LandformSkeleton skeleton =
                skeletonGenerator.Generate(
                    ContinentReferenceBounds,
                    attemptOptions);

            cancellationToken.ThrowIfCancellationRequested();

            progressReporter?.Report(
                WorldGenerationPhase.LandformGeneration,
                $"Building continent scalar field (attempt {attempt} of {MaximumAttempts})...",
                attempt - 1,
                MaximumAttempts);

            LandformScalarField landField =
                fieldGenerator.Generate(skeleton);

            cancellationToken.ThrowIfCancellationRequested();

            progressReporter?.Report(
                WorldGenerationPhase.LandformGeneration,
                $"Distorting continent coastline (attempt {attempt} of {MaximumAttempts})...",
                attempt - 1,
                MaximumAttempts);

            LandformScalarField distortedField =
                coastlineDistorter.Distort(landField);

            cancellationToken.ThrowIfCancellationRequested();

            progressReporter?.Report(
                WorldGenerationPhase.LandformGeneration,
                $"Extracting continent coastline (attempt {attempt} of {MaximumAttempts})...",
                attempt - 1,
                MaximumAttempts);

            LandformGenerationResult extracted;

            try
            {
                extracted = contourExtractor.Extract(distortedField);
            }
            catch (InvalidOperationException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();

            using (extracted)
            {
                SKRect generatedBounds = extracted.Geometry.Bounds;

                // Reject geometry that reaches the generation rectangle.
                // Never clip it; simply generate another continent.
                if (generatedBounds.Left <= generationBounds.Left + boundaryMargin ||
                    generatedBounds.Top <= generationBounds.Top + boundaryMargin ||
                    generatedBounds.Right >= generationBounds.Right - boundaryMargin ||
                    generatedBounds.Bottom >= generationBounds.Bottom - boundaryMargin)
                {
                    continue;
                }

                cancellationToken.ThrowIfCancellationRequested();

                SKPath fittedGeometry = FitGeometryToBounds(
                    extracted.Geometry,
                    targetBounds);

                return new LandformGenerationResult(
                    fittedGeometry,
                    fittedGeometry.Bounds,
                    extracted.Seed,
                    extracted.PointCount);
            }
        }

        throw new InvalidOperationException(
            $"Unable to generate a complete continent after {MaximumAttempts} attempts.");
    }

    private static void SaveMask(
    LandformScalarField field,
    string fileName)
    {
        using SKBitmap mask = field.CreateLandMaskBitmap();
        using SKImage image = SKImage.FromBitmap(mask);
        using SKData data = image.Encode(
            SKEncodedImageFormat.Png,
            100);

        string path = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.Desktop),
            fileName);

        using FileStream stream = File.Create(path);
        data.SaveTo(stream);
    }

    /// <summary>
    /// Affinely scales and translates a copy of the generated geometry
    /// so that its bounds fill the target rectangle.
    ///
    /// Independent horizontal and vertical scale factors are used.
    /// This deliberately permits aspect-ratio adjustment.
    /// The source geometry is not modified.
    /// </summary>
    private static SKPath FitGeometryToBounds(
        SKPath geometry,
        SKRect targetBounds)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ValidateBounds(targetBounds);

        SKRect sourceBounds = geometry.Bounds;

        if (!float.IsFinite(sourceBounds.Left) ||
            !float.IsFinite(sourceBounds.Top) ||
            !float.IsFinite(sourceBounds.Right) ||
            !float.IsFinite(sourceBounds.Bottom) ||
            sourceBounds.Width <= 0f ||
            sourceBounds.Height <= 0f)
        {
            throw new InvalidOperationException(
                "Cannot fit geometry with empty or invalid bounds.");
        }

        float scaleX = targetBounds.Width / sourceBounds.Width;
        float scaleY = targetBounds.Height / sourceBounds.Height;

        if (!float.IsFinite(scaleX) ||
            !float.IsFinite(scaleY) ||
            scaleX <= 0f ||
            scaleY <= 0f)
        {
            throw new InvalidOperationException(
                "Cannot fit geometry using invalid scale factors.");
        }

        var fittedGeometry = new SKPath(geometry);

        try
        {
            // Apply the affine scale transformation to the actual path.
            fittedGeometry.Transform(
                SKMatrix.CreateScale(scaleX, scaleY));

            // Align the transformed path's bounds with the target.
            SKRect scaledBounds = fittedGeometry.Bounds;

            fittedGeometry.Offset(
                targetBounds.Left - scaledBounds.Left,
                targetBounds.Top - scaledBounds.Top);

            return fittedGeometry;
        }
        catch
        {
            fittedGeometry.Dispose();
            throw;
        }
    }

    // -------------------------------------------------
    // Coastal island generation
    // -------------------------------------------------

    private static void GenerateCoastalIslands(
        LandformGenerationResult mainland,
        SKRect allocationBounds,
        int islandCount,
        Random random,
        List<LandformGenerationResult> results,
        WorldGenerationProgressReporter? progressReporter,
        CancellationToken cancellationToken)
    {
        if (islandCount == 0)
            return;

        SKRect mainlandBounds = mainland.Geometry.Bounds;

        float centerX = mainlandBounds.MidX;
        float centerY = mainlandBounds.MidY;

        float radiusX = mainlandBounds.Width * 0.5f;
        float radiusY = mainlandBounds.Height * 0.5f;

        float minimumDimension = Math.Min(
            allocationBounds.Width,
            allocationBounds.Height);

        for (int i = 0; i < islandCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            progressReporter?.Report(
                WorldGenerationPhase.LandformGeneration,
                $"Generating coastal island {i + 1} of {islandCount}...",
                i,
                islandCount);

            // Randomize the position around the mainland.
            float angle = random.NextSingle() * MathF.Tau;

            // Islands vary in size independently.
            float sizeFactor = RandomRange(
                random,
                0.65f,
                1.15f);

            float islandWidth = minimumDimension *
                RandomRange(random, 0.075f, 0.14f) *
                sizeFactor;

            float islandHeight = minimumDimension *
                RandomRange(random, 0.065f, 0.12f) *
                sizeFactor;

            float directionX = MathF.Cos(angle);
            float directionY = MathF.Sin(angle);

            // Position the island near the mainland's bounding
            // ellipse. A small randomized offset allows it to
            // overlap the mainland or sit just offshore.
            float outwardOffset = RandomRange(
                random,
                0.01f,
                0.30f) * Math.Max(islandWidth, islandHeight);

            float islandCenterX =
                centerX +
                directionX * (radiusX + outwardOffset);

            float islandCenterY =
                centerY +
                directionY * (radiusY + outwardOffset);

            // Keep the complete island selection rectangle
            // inside the allocation bounds.
            float halfWidth = islandWidth * 0.5f;
            float halfHeight = islandHeight * 0.5f;

            islandCenterX = Math.Clamp(
                islandCenterX,
                allocationBounds.Left + halfWidth,
                allocationBounds.Right - halfWidth);

            islandCenterY = Math.Clamp(
                islandCenterY,
                allocationBounds.Top + halfHeight,
                allocationBounds.Bottom - halfHeight);

            SKRect islandBounds = new(
                islandCenterX - halfWidth,
                islandCenterY - halfHeight,
                islandCenterX + halfWidth,
                islandCenterY + halfHeight);

            var islandOptions = new LandformGenerationOptions
            {
                Seed = random.Next()
            };

            try
            {
                LandformGenerationResult island =
                    IslandGeometryGenerator.Generate(
                        islandBounds,
                        islandOptions);

                results.Add(island);
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch (InvalidOperationException)
            {
                // A coastal island is optional. If its geometry
                // cannot be generated in the available space,
                // retain the rest of the continent group.
            }
        }
    }

    // -------------------------------------------------
    // Utilities
    // -------------------------------------------------

    private static float RandomRange(
        Random random,
        float minimum,
        float maximum)
    {
        return minimum +
            random.NextSingle() * (maximum - minimum);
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
}
