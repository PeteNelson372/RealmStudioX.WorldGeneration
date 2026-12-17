
namespace RealmStudioX.WorldGeneration.LandformGeneration.IcecapGeneration;

using RealmStudioX.WorldGeneration.LandformGeneration.IslandGeneration;
using SkiaSharp;

public enum IcecapHemisphere
{
    Northern,
    Southern
}

/// <summary>
/// Generates a polar icecap and optional offshore islands.
///
/// The pole-facing boundary follows the corresponding map edge.
/// The equator-facing coastline is distorted using multi-scale
/// coastline noise.
/// </summary>
public static class IcecapGeometryGenerator
{
    private const int CoastlineSampleCount = 128;

    // Main icecap proportions.
    private const float BaseDepthFraction = 0.35f;
    private const float MinimumDepthFraction = 0.20f;
    private const float MaximumDepthFraction = 0.50f;

    // Smooth transition to the pole boundary at both ends.
    private const float EdgeFadeFraction = 0.08f;

    // Offshore island generation.
    private const int MinimumCoastalIslandCount = 0;
    private const int MaximumCoastalIslandCount = 5;
    private const int MaximumIslandPlacementAttempts = 12;

    private const float MinimumIslandSizeFraction = 0.30f;
    private const float MaximumIslandSizeFraction = 0.48f;

    private const float MinimumIslandGapFraction = 0.025f;
    private const float MaximumIslandGapFraction = 0.075f;

    // Raster validation resolution: pixels per map-coordinate unit.
    private const float OverlapRasterScale = 2f;

    /// <summary>
    /// Generates an icecap and optional coastal islands inside
    /// the supplied selection bounds.
    /// </summary>
    public static LandformGroupGenerationResult Generate(
        SKRect selectionBounds,
        LandformGenerationOptions options,
        IcecapHemisphere hemisphere)
    {
        ArgumentNullException.ThrowIfNull(options);

        ValidateBounds(selectionBounds);
        ValidateHemisphere(hemisphere);

        int seed = options.Seed ?? Random.Shared.Next();

        // Keep the mainland geometry independent of island generation.
        int mainlandSeed = unchecked(seed ^ (int)0x2D7A4C19);

        IcecapGeometryData geometryData = CreateGeometry(
            selectionBounds,
            hemisphere,
            mainlandSeed);

        var results = new List<LandformGenerationResult>();

        try
        {
            var mainland = new LandformGenerationResult(
                geometryData.Geometry,
                geometryData.Geometry.Bounds,
                mainlandSeed,
                CoastlineSampleCount + 2);

            results.Add(mainland);

            GenerateCoastalIslands(
                mainland,
                geometryData.Coastline,
                selectionBounds,
                hemisphere,
                seed,
                results);

            return new LandformGroupGenerationResult(
                results,
                seed)
            {
                Bounds = selectionBounds
            };
        }
        catch
        {
            foreach (LandformGenerationResult result in results)
                result.Dispose();

            // The geometry is owned by the mainland result once
            // that result has been successfully added.
            if (results.Count == 0)
                geometryData.Geometry.Dispose();

            throw;
        }
    }

    /// <summary>
    /// Generates an icecap in a rotated generation area and
    /// transforms the complete group into map coordinates.
    /// </summary>
    public static LandformGroupGenerationResult Generate(
        LandformGenerationArea area,
        LandformGenerationOptions options,
        IcecapHemisphere hemisphere)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateHemisphere(hemisphere);

        using LandformGroupGenerationResult localGroup =
            Generate(
                area.LocalBounds,
                options,
                hemisphere);

        var transformedResults =
            new List<LandformGenerationResult>(
                localGroup.Landforms.Count);

        try
        {
            foreach (LandformGenerationResult result
                     in localGroup.Landforms)
            {
                SKPath transformedGeometry =
                    LandformGenerationGeometry.TransformToMapCoordinates(
                        result.Geometry,
                        area);

                transformedResults.Add(
                    new LandformGenerationResult(
                        transformedGeometry,
                        transformedGeometry.Bounds,
                        result.Seed,
                        result.PointCount));
            }

            return new LandformGroupGenerationResult(
                transformedResults,
                localGroup.Seed)
            {
                Bounds = area.GetMapBounds()
            };
        }
        catch
        {
            foreach (LandformGenerationResult result
                     in transformedResults)
            {
                result.Dispose();
            }

            throw;
        }
    }

    // =========================================================
    // Main icecap geometry
    // =========================================================

    private sealed class IcecapGeometryData
    {
        public SKPath Geometry { get; }

        /// <summary>
        /// Coastline points ordered from left to right.
        /// Y contains positive depth measured from the pole edge.
        /// </summary>
        public IReadOnlyList<SKPoint> Coastline { get; }

        public IcecapGeometryData(
            SKPath geometry,
            IReadOnlyList<SKPoint> coastline)
        {
            Geometry = geometry;
            Coastline = coastline;
        }
    }

    private static IcecapGeometryData CreateGeometry(
        SKRect bounds,
        IcecapHemisphere hemisphere,
        int seed)
    {
        var random = new Random(seed);

        float largePhase =
            random.NextSingle() * MathF.Tau;

        float mediumPhase =
            random.NextSingle() * MathF.Tau;

        float finePhase =
            random.NextSingle() * MathF.Tau;

        var baseCoastline =
            new SKPoint[CoastlineSampleCount + 1];

        // Generate the smooth underlying coastline.
        for (int i = 0; i <= CoastlineSampleCount; i++)
        {
            float t = i / (float)CoastlineSampleCount;

            float x = float.Lerp(
                bounds.Left,
                bounds.Right,
                t);

            float depth = GetBaseCoastlineDepth(
                t,
                bounds.Height,
                largePhase,
                mediumPhase,
                finePhase);

            baseCoastline[i] = new SKPoint(x, depth);
        }

        // Distort only the equator-facing coastline.
        //
        // The coastline is expressed as X/depth rather than
        // absolute map coordinates. This makes the distortion
        // identical for northern and southern icecaps.
        var distorter = new LandformCoastlineDistorter();

        IReadOnlyList<SKPoint> distorted =
            distorter.DistortCoastline(
                baseCoastline,
                seed,
                bounds.Height);

        var finalCoastline =
            new SKPoint[distorted.Count];

        for (int i = 0; i < distorted.Count; i++)
        {
            float t = i / (float)(distorted.Count - 1);

            float edgeDistance = Math.Min(t, 1f - t);

            float edgeFade = SmoothStep(
                0f,
                EdgeFadeFraction,
                edgeDistance);

            // Fade distortion at both endpoints so the coastline
            // meets the straight pole-facing boundary cleanly.
            float depth = float.Lerp(
                baseCoastline[i].Y,
                distorted[i].Y,
                edgeFade);

            // Keep the coastline within the allocated rectangle.
            depth = Math.Clamp(
                depth,
                bounds.Height * MinimumDepthFraction * edgeFade,
                bounds.Height * MaximumDepthFraction);

            finalCoastline[i] = new SKPoint(
                distorted[i].X,
                depth);
        }

        using var builder = new SKPathBuilder
        {
            FillType = SKPathFillType.EvenOdd
        };

        float poleEdgeY =
            hemisphere == IcecapHemisphere.Northern
                ? bounds.Top
                : bounds.Bottom;

        // Straight pole-facing edge.
        builder.MoveTo(bounds.Left, poleEdgeY);
        builder.LineTo(bounds.Right, poleEdgeY);

        // Trace the coastline from right to left.
        for (int i = finalCoastline.Length - 1; i >= 0; i--)
        {
            SKPoint point = finalCoastline[i];

            float y =
                hemisphere == IcecapHemisphere.Northern
                    ? bounds.Top + point.Y
                    : bounds.Bottom - point.Y;

            builder.LineTo(point.X, y);
        }

        builder.Close();

        return new IcecapGeometryData(
            builder.Snapshot(),
            finalCoastline);
    }

    private static float GetBaseCoastlineDepth(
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
            large * 0.13f +
            medium * 0.065f +
            fine * 0.025f +
            secondary * 0.0455f;

        float depthFraction = Math.Clamp(
            BaseDepthFraction + variation,
            MinimumDepthFraction,
            MaximumDepthFraction);

        float edgeDistance = Math.Min(t, 1f - t);

        float edgeFade = SmoothStep(
            0f,
            EdgeFadeFraction,
            edgeDistance);

        return areaHeight * depthFraction * edgeFade;
    }

    // =========================================================
    // Coastal island generation
    // =========================================================

    private static void GenerateCoastalIslands(
        LandformGenerationResult mainland,
        IReadOnlyList<SKPoint> coastline,
        SKRect allocationBounds,
        IcecapHemisphere hemisphere,
        int seed,
        List<LandformGenerationResult> results)
    {
        float minimumDimension = Math.Min(
            allocationBounds.Width,
            allocationBounds.Height);

        // Island generation is optional. Small allocations may
        // not have sufficient room for useful offshore islands.
        if (minimumDimension < 220f)
            return;

        var random = new Random(
            unchecked(seed ^ (int)0x4A17C35D));

        int islandCount = random.Next(
            MinimumCoastalIslandCount,
            MaximumCoastalIslandCount + 1);

        if (islandCount == 0)
            return;

        var acceptedIslands =
            new List<LandformGenerationResult>();

        for (int i = 0; i < islandCount; i++)
        {
            for (int attempt = 0;
                 attempt < MaximumIslandPlacementAttempts;
                 attempt++)
            {
                // Avoid the tapered ends of the icecap.
                float t = RandomRange(
                    random,
                    0.12f,
                    0.88f);

                float x = float.Lerp(
                    allocationBounds.Left,
                    allocationBounds.Right,
                    t);

                float coastDepth = GetCoastlineDepthAtX(
                    coastline,
                    x);

                float coastY =
                    hemisphere == IcecapHemisphere.Northern
                        ? allocationBounds.Top + coastDepth
                        : allocationBounds.Bottom - coastDepth;

                float islandSize = minimumDimension *
                    RandomRange(
                        random,
                        MinimumIslandSizeFraction,
                        MaximumIslandSizeFraction);

                // Island generator requires usable positive bounds.
                // Keep both dimensions at least 100 map units.
                float islandWidth = Math.Max(
                    100f,
                    islandSize * RandomRange(random, 1.0f, 1.45f));

                float islandHeight = Math.Max(
                    100f,
                    islandSize * RandomRange(random, 0.70f, 1.0f));

                float halfWidth = islandWidth * 0.5f;
                float halfHeight = islandHeight * 0.5f;

                // Place the island on the equator-facing side.
                float gap = minimumDimension *
                    RandomRange(
                        random,
                        MinimumIslandGapFraction,
                        MaximumIslandGapFraction);

                float centerY =
                    hemisphere == IcecapHemisphere.Northern
                        ? coastY + halfHeight + gap
                        : coastY - halfHeight - gap;

                // Keep the complete island selection rectangle
                // inside the icecap allocation.
                float minimumCenterY =
                    allocationBounds.Top + halfHeight;

                float maximumCenterY =
                    allocationBounds.Bottom - halfHeight;

                float minimumCenterX =
                    allocationBounds.Left + halfWidth;

                float maximumCenterX =
                    allocationBounds.Right - halfWidth;

                if (minimumCenterY > maximumCenterY ||
                    minimumCenterX > maximumCenterX)
                {
                    break;
                }

                centerY = Math.Clamp(
                    centerY,
                    minimumCenterY,
                    maximumCenterY);

                x = Math.Clamp(
                    x,
                    minimumCenterX,
                    maximumCenterX);

                SKRect islandBounds = new(
                    x - halfWidth,
                    centerY - halfHeight,
                    x + halfWidth,
                    centerY + halfHeight);

                // Reject placements whose selection rectangle
                // is already occupied by the main icecap.
                if (RectanglesIntersect(
                        islandBounds,
                        mainland.Geometry.Bounds))
                {
                    // The bounding rectangles may overlap even
                    // when the actual geometry does not. Continue
                    // to the actual geometry test below.
                }

                LandformGenerationResult? island = null;

                try
                {
                    var islandOptions =
                        new LandformGenerationOptions
                        {
                            Seed = random.Next()
                        };

                    island = IslandGeometryGenerator.Generate(
                        islandBounds,
                        islandOptions);

                    if (GeometriesIntersectRasterized(
                            island.Geometry,
                            mainland.Geometry))
                    {
                        island.Dispose();
                        island = null;
                        continue;
                    }

                    bool intersectsAnotherIsland =
                        acceptedIslands.Any(existing =>
                            GeometriesIntersectRasterized(
                                island.Geometry,
                                existing.Geometry));

                    if (intersectsAnotherIsland)
                    {
                        island.Dispose();
                        island = null;
                        continue;
                    }

                    acceptedIslands.Add(island);
                    results.Add(island);

                    // This island was successfully placed.
                    break;
                }
                catch (InvalidOperationException)
                {
                    island?.Dispose();

                    // An individual coastal island is optional.
                    // Try another placement.
                }
            }
        }
    }

    private static float GetCoastlineDepthAtX(
        IReadOnlyList<SKPoint> coastline,
        float x)
    {
        if (coastline.Count == 0)
            return 0f;

        if (x <= coastline[0].X)
            return coastline[0].Y;

        if (x >= coastline[^1].X)
            return coastline[^1].Y;

        for (int i = 1; i < coastline.Count; i++)
        {
            SKPoint previous = coastline[i - 1];
            SKPoint current = coastline[i];

            if (x > current.X)
                continue;

            float width = current.X - previous.X;

            if (width <= 0f)
                return current.Y;

            float t = (x - previous.X) / width;

            return float.Lerp(
                previous.Y,
                current.Y,
                t);
        }

        return coastline[^1].Y;
    }

    // =========================================================
    // Geometry intersection
    // =========================================================

    private static bool GeometriesIntersectRasterized(
        SKPath first,
        SKPath second)
    {
        SKRect overlapBounds = SKRect.Intersect(
            first.Bounds,
            second.Bounds);

        if (overlapBounds.Width <= 0f ||
            overlapBounds.Height <= 0f)
        {
            return false;
        }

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

        RasterizePath(
            first,
            firstMask,
            left,
            top,
            paint);

        RasterizePath(
            second,
            secondMask,
            left,
            top,
            paint);

        for (int y = 0; y < height; y++)
        {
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

    private static bool RectanglesIntersect(
        SKRect first,
        SKRect second)
    {
        return first.Left < second.Right &&
               first.Right > second.Left &&
               first.Top < second.Bottom &&
               first.Bottom > second.Top;
    }

    // =========================================================
    // Utilities
    // =========================================================

    private static float RandomRange(
        Random random,
        float minimum,
        float maximum)
    {
        return minimum +
            random.NextSingle() * (maximum - minimum);
    }

    private static float SmoothStep(
        float minimum,
        float maximum,
        float value)
    {
        if (maximum <= minimum)
            return value >= maximum ? 1f : 0f;

        float t = Math.Clamp(
            (value - minimum) / (maximum - minimum),
            0f,
            1f);

        return t * t * (3f - 2f * t);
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
        if (!Enum.IsDefined(hemisphere))
        {
            throw new ArgumentOutOfRangeException(
                nameof(hemisphere));
        }
    }
}
