
namespace RealmStudioX.WorldGeneration.HeightMapGeneration;

using RealmStudioShapeRenderingLib;
using SkiaSharp;

/// <summary>
/// Analyzes the filled geometry of a landform and calculates its
/// distance from the coastline at each rasterized land cell.
///
/// The raster is local to the landform's clipped bounds, not the
/// entire map.
/// </summary>
public static class LandformTerrainAnalysis
{
    private const ushort UninitializedLandDistance = ushort.MaxValue;

    // Chamfer distance weights:
    // orthogonal = 3
    // diagonal   = 4
    //
    // This approximates Euclidean distance with a maximum error of
    // approximately 5.7 percent for diagonal directions.
    private const ushort OrthogonalWeight = 3;
    private const ushort DiagonalWeight = 4;

    public static LandformTerrainAnalysisResult Analyze(
        Landform landform,
        int mapWidth,
        int mapHeight,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(landform);

        if (mapWidth <= 0)
            throw new ArgumentOutOfRangeException(nameof(mapWidth));

        if (mapHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(mapHeight));

        cancellationToken.ThrowIfCancellationRequested();

        SKPath path = landform.HitPath;

        if (path.IsEmpty)
            throw new ArgumentException(
                "Cannot analyze an empty landform.",
                nameof(landform));

        path.GetBounds(out SKRect pathBounds);

        if (!IsValidBounds(pathBounds))
            throw new InvalidOperationException(
                "The landform has invalid geometry bounds.");

        // Include a one-pixel border around the geometry wherever
        // the map boundaries permit it. This ensures that land cells
        // along the raster boundary can still detect adjacent sea.
        int left = Math.Max(
            0,
            (int)MathF.Floor(pathBounds.Left) - 1);

        int top = Math.Max(
            0,
            (int)MathF.Floor(pathBounds.Top) - 1);

        int rightExclusive = Math.Min(
            mapWidth,
            (int)MathF.Ceiling(pathBounds.Right) + 2);

        int bottomExclusive = Math.Min(
            mapHeight,
            (int)MathF.Ceiling(pathBounds.Bottom) + 2);

        int width = rightExclusive - left;
        int height = bottomExclusive - top;

        if (width <= 0 || height <= 0)
            throw new InvalidOperationException(
                "The landform does not intersect the map.");

        // One ushort per raster cell. Sea is zero; land cells start
        // at the maximum value and are reduced by the distance pass.
        ushort[] distances = new ushort[
            checked(width * height)];

        int filledArea = 0;

        using (SKBitmap bitmap = new(
            new SKImageInfo(
                width,
                height,
                SKColorType.Alpha8,
                SKAlphaType.Premul)))
        {
            bitmap.Erase(SKColors.Transparent);

            using (SKCanvas canvas = new(bitmap))
            using (SKPaint fillPaint = new()
            {
                Style = SKPaintStyle.Fill,
                Color = SKColors.White,
                IsAntialias = false
            })
            {
                canvas.Translate(-left, -top);
                canvas.DrawPath(path, fillPaint);
                canvas.Flush();
            }

            ReadOnlySpan<byte> pixels = bitmap.GetPixelSpan();
            int rowBytes = bitmap.RowBytes;

            for (int y = 0; y < height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int pixelRow = y * rowBytes;
                int distanceRow = y * width;

                for (int x = 0; x < width; x++)
                {
                    if (pixels[pixelRow + x] == 0)
                        continue;

                    distances[distanceRow + x] =
                        UninitializedLandDistance;

                    filledArea++;
                }
            }
        }

        if (filledArea == 0)
        {
            throw new InvalidOperationException(
                "The landform contains no rasterized land cells.");
        }

        // Calculate distance to the nearest sea cell.
        CalculateDistanceTransform(
            distances,
            width,
            height,
            cancellationToken);

        // Estimate coastline length from exposed raster-cell edges.
        // Each exposed horizontal or vertical edge contributes one map pixel.
        int coastlineLength = CalculateCoastlineLength(
            distances,
            width,
            height,
            cancellationToken);

        ushort maximumDistance = 0;

        for (int i = 0; i < distances.Length; i++)
        {
            if (distances[i] != UninitializedLandDistance &&
                distances[i] > maximumDistance)
            {
                maximumDistance = distances[i];
            }
        }

        return new LandformTerrainAnalysisResult(
            left,
            top,
            width,
            height,
            filledArea,
            distances,
            maximumDistance,
            coastlineLength);
    }

    private static int CalculateCoastlineLength(
        ushort[] distances,
        int width,
        int height,
        CancellationToken cancellationToken)
    {
        int coastlineLength = 0;

        for (int y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int row = y * width;

            for (int x = 0; x < width; x++)
            {
                if (distances[row + x] == 0)
                    continue;

                // Count each land/sea boundary edge exactly once,
                // from the land cell's point of view.
                if (x == 0 || distances[row + x - 1] == 0)
                    coastlineLength++;

                if (x == width - 1 || distances[row + x + 1] == 0)
                    coastlineLength++;

                if (y == 0 || distances[row - width + x] == 0)
                    coastlineLength++;

                if (y == height - 1 || distances[row + width + x] == 0)
                    coastlineLength++;
            }
        }

        return coastlineLength;
    }

    private static void CalculateDistanceTransform(
        ushort[] distances,
        int width,
        int height,
        CancellationToken cancellationToken)
    {
        // Forward pass: upper-left to lower-right.
        for (int y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int row = y * width;

            for (int x = 0; x < width; x++)
            {
                int index = row + x;

                if (distances[index] == 0)
                    continue;

                ushort best = distances[index];

                // Left
                if (x > 0)
                {
                    best = Math.Min(
                        best,
                        AddDistance(
                            distances[index - 1],
                            OrthogonalWeight));
                }

                // Above
                if (y > 0)
                {
                    best = Math.Min(
                        best,
                        AddDistance(
                            distances[index - width],
                            OrthogonalWeight));

                    // Upper-left
                    if (x > 0)
                    {
                        best = Math.Min(
                            best,
                            AddDistance(
                                distances[index - width - 1],
                                DiagonalWeight));
                    }

                    // Upper-right
                    if (x < width - 1)
                    {
                        best = Math.Min(
                            best,
                            AddDistance(
                                distances[index - width + 1],
                                DiagonalWeight));
                    }
                }

                distances[index] = best;
            }
        }

        // Backward pass: lower-right to upper-left.
        for (int y = height - 1; y >= 0; y--)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int row = y * width;

            for (int x = width - 1; x >= 0; x--)
            {
                int index = row + x;

                if (distances[index] == 0)
                    continue;

                ushort best = distances[index];

                // Right
                if (x < width - 1)
                {
                    best = Math.Min(
                        best,
                        AddDistance(
                            distances[index + 1],
                            OrthogonalWeight));
                }

                // Below
                if (y < height - 1)
                {
                    best = Math.Min(
                        best,
                        AddDistance(
                            distances[index + width],
                            OrthogonalWeight));

                    // Lower-left
                    if (x > 0)
                    {
                        best = Math.Min(
                            best,
                            AddDistance(
                                distances[index + width - 1],
                                DiagonalWeight));
                    }

                    // Lower-right
                    if (x < width - 1)
                    {
                        best = Math.Min(
                            best,
                            AddDistance(
                                distances[index + width + 1],
                                DiagonalWeight));
                    }
                }

                distances[index] = best;
            }
        }

        // If the raster contains no sea cells, the distances remain
        // at the uninitialized value. The result will report that it
        // has no coastline.
    }

    private static ushort AddDistance(
        ushort distance,
        ushort weight)
    {
        if (distance == 0)
            return weight;

        if (distance == UninitializedLandDistance)
            return UninitializedLandDistance;

        return (ushort)Math.Min(
            ushort.MaxValue,
            distance + weight);
    }

    private static bool IsValidBounds(SKRect bounds)
    {
        return
            float.IsFinite(bounds.Left) &&
            float.IsFinite(bounds.Top) &&
            float.IsFinite(bounds.Right) &&
            float.IsFinite(bounds.Bottom) &&
            bounds.Width > 0 &&
            bounds.Height > 0;
    }
}

/// <summary>
/// Raster analysis of a single landform.
///
/// Coordinates passed to the query methods are world coordinates.
/// </summary>
public sealed class LandformTerrainAnalysisResult
{
    private const float DistanceScale = 3.0f;

    private readonly ushort[] _distances;

    public int OriginX { get; }
    public int OriginY { get; }

    public int Width { get; }
    public int Height { get; }

    public SKRect RasterBounds { get; }

    public int FilledArea { get; }

    /// <summary>
    /// Approximate coastline perimeter in map pixels, measured from
    /// exposed horizontal and vertical raster-cell edges.
    /// </summary>
    public float CoastlineLength { get; }

    public bool HasCoastline { get; }

    public float MaximumInteriorDistance { get; }

    public ReadOnlyMemory<ushort> DistanceField => _distances;

    internal LandformTerrainAnalysisResult(
        int originX,
        int originY,
        int width,
        int height,
        int filledArea,
        ushort[] distances,
        ushort maximumDistance,
        int coastlineLength)
    {
        OriginX = originX;
        OriginY = originY;

        Width = width;
        Height = height;

        FilledArea = filledArea;
        CoastlineLength = coastlineLength;

        _distances = distances;

        RasterBounds = new SKRect(
            originX,
            originY,
            originX + width,
            originY + height);

        HasCoastline = maximumDistance != 0 &&
                       maximumDistance != ushort.MaxValue;

        MaximumInteriorDistance = HasCoastline
            ? maximumDistance / DistanceScale
            : 0f;
    }

    public bool IsLand(int worldX, int worldY)
    {
        if (!TryGetIndex(worldX, worldY, out int index))
            return false;

        return _distances[index] != 0;
    }

    /// <summary>
    /// Returns the approximate distance from a land cell to the
    /// nearest coastline, in map pixels.
    ///
    /// Returns zero for sea cells or coordinates outside the raster.
    /// </summary>
    public float GetDistanceToCoast(
        int worldX,
        int worldY)
    {
        if (!TryGetIndex(worldX, worldY, out int index))
            return 0f;

        ushort distance = _distances[index];

        if (distance == 0 ||
            distance == ushort.MaxValue)
        {
            return 0f;
        }

        return distance / DistanceScale;
    }

    /// <summary>
    /// Returns coastline distance normalized to the range 0–1.
    /// A value of 0 is near the coast; 1 is the deepest interior.
    /// </summary>
    public float GetNormalizedCoastDistance(
        int worldX,
        int worldY)
    {
        if (!HasCoastline ||
            MaximumInteriorDistance <= 0f)
        {
            return 0f;
        }

        return Math.Clamp(
            GetDistanceToCoast(worldX, worldY) /
            MaximumInteriorDistance,
            0f,
            1f);
    }

    private bool TryGetIndex(
        int worldX,
        int worldY,
        out int index)
    {
        int localX = worldX - OriginX;
        int localY = worldY - OriginY;

        if ((uint)localX >= (uint)Width ||
            (uint)localY >= (uint)Height)
        {
            index = -1;
            return false;
        }

        index = localY * Width + localX;
        return true;
    }
}
