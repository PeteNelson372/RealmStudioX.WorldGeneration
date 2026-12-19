namespace RealmStudioX.WorldGeneration.HeightMapGeneration;

using RealmStudioShapeRenderingLib;
using SkiaSharp;

/// <summary>
/// Analyzes a landform's filled geometry and calculates the distance from
/// each rasterized land-cell center to the nearest vector coastline segment.
/// The raster remains local to the landform's clipped map bounds.
/// </summary>
public static class LandformTerrainAnalysis
{
    private const int MaximumSupersampledRasterCells = 32_000_000;
    private const int SegmentBucketSize = 32;
    private const float CurveFlatnessTolerance = 0.20f;
    private const int MaximumCurveSubdivisionDepth = 12;

    private readonly record struct LineSegment(SKPoint A, SKPoint B)
    {
        public float MinX => MathF.Min(A.X, B.X);
        public float MinY => MathF.Min(A.Y, B.Y);
        public float MaxX => MathF.Max(A.X, B.X);
        public float MaxY => MathF.Max(A.Y, B.Y);
    }

    private static int GetSupersamplingFactor(int width, int height)
    {
        long cells = (long)width * height;
        if (cells <= 2_000_000) return 4;
        if (cells <= 8_000_000) return 2;
        return 1;
    }

    public static LandformTerrainAnalysisResult Analyze(
        Landform landform,
        int mapWidth,
        int mapHeight,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(landform);
        if (mapWidth <= 0) throw new ArgumentOutOfRangeException(nameof(mapWidth));
        if (mapHeight <= 0) throw new ArgumentOutOfRangeException(nameof(mapHeight));
        cancellationToken.ThrowIfCancellationRequested();

        SKPath path = landform.HitPath;
        if (path.IsEmpty)
            throw new ArgumentException("Cannot analyze an empty landform.", nameof(landform));

        path.GetBounds(out SKRect pathBounds);
        if (!IsValidBounds(pathBounds))
            throw new InvalidOperationException("The landform has invalid geometry bounds.");

        int left = Math.Max(0, (int)MathF.Floor(pathBounds.Left) - 1);
        int top = Math.Max(0, (int)MathF.Floor(pathBounds.Top) - 1);
        int rightExclusive = Math.Min(mapWidth, (int)MathF.Ceiling(pathBounds.Right) + 2);
        int bottomExclusive = Math.Min(mapHeight, (int)MathF.Ceiling(pathBounds.Bottom) + 2);
        int width = rightExclusive - left;
        int height = bottomExclusive - top;
        if (width <= 0 || height <= 0)
            throw new InvalidOperationException("The landform does not intersect the map.");

        int supersamplingFactor = GetSupersamplingFactor(width, height);
        int highWidth = checked(width * supersamplingFactor);
        int highHeight = checked(height * supersamplingFactor);
        long highCellCount = (long)highWidth * highHeight;
        if (highCellCount > MaximumSupersampledRasterCells)
            throw new InvalidOperationException(
                "The supersampled terrain-analysis raster exceeds its configured memory limit.");

        byte[] landMask = new byte[checked(width * height)];
        int filledArea = 0;

        using (SKBitmap bitmap = new(new SKImageInfo(
            highWidth, highHeight, SKColorType.Alpha8, SKAlphaType.Premul)))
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
                canvas.Scale(supersamplingFactor, supersamplingFactor);
                canvas.Translate(-left, -top);
                canvas.DrawPath(path, fillPaint);
                canvas.Flush();
            }

            ReadOnlySpan<byte> pixels = bitmap.GetPixelSpan();
            int rowBytes = bitmap.RowBytes;
            int centerOffset = supersamplingFactor / 2;
            for (int y = 0; y < height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int sampleY = y * supersamplingFactor + centerOffset;
                int pixelRow = sampleY * rowBytes;
                int maskRow = y * width;
                for (int x = 0; x < width; x++)
                {
                    int sampleX = x * supersamplingFactor + centerOffset;
                    if (pixels[pixelRow + sampleX] == 0) continue;
                    landMask[maskRow + x] = 1;
                    filledArea++;
                }
            }
        }

        if (filledArea == 0)
            throw new InvalidOperationException("The landform contains no rasterized land cells.");

        List<LineSegment> segments = ExtractCoastlineSegments(path, cancellationToken);
        // If the path extends beyond the map, the clipped map boundary is
        // also a coastline wherever the rasterized land touches that edge.
        AddClippedMapBoundarySegmentsIfNeeded(
            pathBounds, mapWidth, mapHeight, left, top, width, height,
            landMask, segments, cancellationToken);
        if (segments.Count == 0)
            throw new InvalidOperationException("The landform path contains no usable coastline segments.");

        SegmentSpatialIndex spatialIndex = new(segments, cancellationToken);
        float[] distances = new float[landMask.Length];
        float maximumDistance = 0f;
        int coastlineLength = CalculateCoastlineLength(
            landMask, width, height, cancellationToken);

        int stamp = 0;
        for (int y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                int index = row + x;
                if (landMask[index] == 0) continue;

                float distance = spatialIndex.GetNearestDistance(
                    left + x + 0.5f, top + y + 0.5f, ++stamp);
                distances[index] = distance;
                if (distance > maximumDistance) maximumDistance = distance;
            }
        }

        return new LandformTerrainAnalysisResult(
            left, top, width, height, filledArea, landMask, distances,
            maximumDistance, coastlineLength, supersamplingFactor);
    }

    private static List<LineSegment> ExtractCoastlineSegments(
        SKPath path,
        CancellationToken cancellationToken)
    {
        List<LineSegment> segments = new();
        using SKPath.RawIterator iterator = path.CreateRawIterator();
        SKPoint[] points = new SKPoint[4];
        SKPoint contourStart = default;
        SKPoint current = default;
        bool hasContour = false;
        bool contourClosed = false;

        void Add(SKPoint a, SKPoint b)
        {
            if (IsFinite(a) && IsFinite(b) && DistanceSquared(a, b) > 1e-10f)
                segments.Add(new LineSegment(a, b));
        }

        void CloseOpenContour()
        {
            if (hasContour && !contourClosed) Add(current, contourStart);
            contourClosed = true;
        }

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SKPathVerb verb = iterator.Next(points);
            switch (verb)
            {
                case SKPathVerb.Move:
                    CloseOpenContour();
                    contourStart = current = points[0];
                    hasContour = true;
                    contourClosed = false;
                    break;

                case SKPathVerb.Line:
                    if (!hasContour)
                    {
                        contourStart = current = points[0];
                        hasContour = true;
                    }
                    Add(points[0], points[1]);
                    current = points[1];
                    break;

                case SKPathVerb.Quad:
                    FlattenCurve(points[0], points[1], points[2], null, 0f,
                        segments, cancellationToken);
                    current = points[2];
                    break;

                case SKPathVerb.Conic:
                    FlattenCurve(points[0], points[1], points[2], null,
                        iterator.ConicWeight(), segments, cancellationToken);
                    current = points[2];
                    break;

                case SKPathVerb.Cubic:
                    FlattenCurve(points[0], points[1], points[2], points[3], 0f,
                        segments, cancellationToken);
                    current = points[3];
                    break;

                case SKPathVerb.Close:
                    if (hasContour) Add(current, contourStart);
                    current = contourStart;
                    contourClosed = true;
                    break;

                case SKPathVerb.Done:
                    CloseOpenContour();
                    return segments;
            }
        }
    }

    // A null fourth point denotes a quadratic curve. A nonzero conic weight
    // denotes a rational quadratic; otherwise the curve is cubic when p3 exists.
    private static void FlattenCurve(
        SKPoint p0, SKPoint p1, SKPoint p2, SKPoint? p3, float conicWeight,
        List<LineSegment> output, CancellationToken cancellationToken)
    {
        SKPoint Evaluate(float t)
        {
            float u = 1f - t;
            if (p3.HasValue)
            {
                SKPoint p = p3.Value;
                return new SKPoint(
                    u * u * u * p0.X + 3f * u * u * t * p1.X +
                    3f * u * t * t * p2.X + t * t * t * p.X,
                    u * u * u * p0.Y + 3f * u * u * t * p1.Y +
                    3f * u * t * t * p2.Y + t * t * t * p.Y);
            }
            if (conicWeight != 0f)
            {
                float denominator = u * u + 2f * conicWeight * u * t + t * t;
                float a = u * u / denominator;
                float b = 2f * conicWeight * u * t / denominator;
                float c = t * t / denominator;
                return new SKPoint(
                    a * p0.X + b * p1.X + c * p2.X,
                    a * p0.Y + b * p1.Y + c * p2.Y);
            }
            return new SKPoint(
                u * u * p0.X + 2f * u * t * p1.X + t * t * p2.X,
                u * u * p0.Y + 2f * u * t * p1.Y + t * t * p2.Y);
        }

        void Subdivide(float t0, SKPoint a, float t1, SKPoint b, int depth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            float tm = (t0 + t1) * 0.5f;
            SKPoint mid = Evaluate(tm);
            float tq1 = (t0 + tm) * 0.5f;
            float tq3 = (tm + t1) * 0.5f;
            SKPoint q1 = Evaluate(tq1);
            SKPoint q3 = Evaluate(tq3);
            float flatness = MathF.Max(
                DistanceToSegment(q1, a, b),
                MathF.Max(DistanceToSegment(mid, a, b), DistanceToSegment(q3, a, b)));
            if (depth >= MaximumCurveSubdivisionDepth || flatness <= CurveFlatnessTolerance)
            {
                if (DistanceSquared(a, b) > 1e-10f)
                    output.Add(new LineSegment(a, b));
                return;
            }
            Subdivide(t0, a, tm, mid, depth + 1);
            Subdivide(tm, mid, t1, b, depth + 1);
        }

        Subdivide(0f, p0, 1f, p3 ?? p2, 0);
    }

    private static void AddClippedMapBoundarySegmentsIfNeeded(
        SKRect pathBounds, int mapWidth, int mapHeight,
        int left, int top, int width, int height, byte[] landMask,
        List<LineSegment> segments, CancellationToken cancellationToken)
    {
        if (pathBounds.Left < 0f && left == 0)
            AddBoundaryRuns(true, 0, left, top, width, height, landMask, segments);
        if (pathBounds.Right > mapWidth && left + width == mapWidth)
            AddBoundaryRuns(true, width - 1, left, top, width, height, landMask, segments);
        if (pathBounds.Top < 0f && top == 0)
            AddBoundaryRuns(false, 0, left, top, width, height, landMask, segments);
        if (pathBounds.Bottom > mapHeight && top + height == mapHeight)
            AddBoundaryRuns(false, height - 1, left, top, width, height, landMask, segments);
    }

    private static void AddBoundaryRuns(
        bool vertical, int fixedIndex, int left, int top, int width, int height,
        byte[] mask, List<LineSegment> segments)
    {
        int count = vertical ? height : width;
        int start = -1;
        for (int i = 0; i <= count; i++)
        {
            bool land = i < count && mask[vertical ? i * width + fixedIndex : fixedIndex * width + i] != 0;
            if (land && start < 0) start = i;
            if ((!land || i == count) && start >= 0)
            {
                if (vertical)
                {
                    float x = left + fixedIndex + (fixedIndex == width - 1 ? 1f : 0f);
                    segments.Add(new LineSegment(new SKPoint(x, top + start), new SKPoint(x, top + i)));
                }
                else
                {
                    float y = top + fixedIndex + (fixedIndex == height - 1 ? 1f : 0f);
                    segments.Add(new LineSegment(new SKPoint(left + start, y), new SKPoint(left + i, y)));
                }
                start = -1;
            }
        }
    }

    private static int CalculateCoastlineLength(
        byte[] landMask, int width, int height, CancellationToken cancellationToken)
    {
        int length = 0;
        for (int y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                if (landMask[row + x] == 0) continue;
                if (x == 0 || landMask[row + x - 1] == 0) length++;
                if (x == width - 1 || landMask[row + x + 1] == 0) length++;
                if (y == 0 || landMask[row - width + x] == 0) length++;
                if (y == height - 1 || landMask[row + width + x] == 0) length++;
            }
        }
        return length;
    }

    private static float DistanceToSegment(SKPoint p, SKPoint a, SKPoint b)
    {
        float dx = b.X - a.X;
        float dy = b.Y - a.Y;
        float lengthSquared = dx * dx + dy * dy;
        if (lengthSquared <= 1e-12f) return MathF.Sqrt(DistanceSquared(p, a));
        float t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lengthSquared, 0f, 1f);
        float x = a.X + t * dx;
        float y = a.Y + t * dy;
        float ox = p.X - x;
        float oy = p.Y - y;
        return MathF.Sqrt(ox * ox + oy * oy);
    }

    private static float DistanceSquared(SKPoint a, SKPoint b)
    {
        float dx = a.X - b.X;
        float dy = a.Y - b.Y;
        return dx * dx + dy * dy;
    }

    private static bool IsFinite(SKPoint point) =>
        float.IsFinite(point.X) && float.IsFinite(point.Y);

    private static bool IsValidBounds(SKRect bounds) =>
        float.IsFinite(bounds.Left) && float.IsFinite(bounds.Top) &&
        float.IsFinite(bounds.Right) && float.IsFinite(bounds.Bottom) &&
        bounds.Width > 0f && bounds.Height > 0f;

    private sealed class SegmentSpatialIndex
    {
        private readonly List<LineSegment> _segments;
        private readonly Dictionary<long, List<int>> _buckets = new();
        private readonly int[] _lastTested;
        private readonly int _minBucketX, _maxBucketX, _minBucketY, _maxBucketY;

        public int SegmentCount => _segments.Count;

        public SegmentSpatialIndex(List<LineSegment> segments, CancellationToken cancellationToken)
        {
            _segments = segments;
            _lastTested = new int[segments.Count];
            int minX = int.MaxValue, minY = int.MaxValue;
            int maxX = int.MinValue, maxY = int.MinValue;
            for (int i = 0; i < segments.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                LineSegment s = segments[i];
                int x0 = Bucket(s.MinX), x1 = Bucket(s.MaxX);
                int y0 = Bucket(s.MinY), y1 = Bucket(s.MaxY);
                minX = Math.Min(minX, x0); maxX = Math.Max(maxX, x1);
                minY = Math.Min(minY, y0); maxY = Math.Max(maxY, y1);
                for (int by = y0; by <= y1; by++)
                    for (int bx = x0; bx <= x1; bx++)
                    {
                        long key = Key(bx, by);
                        if (!_buckets.TryGetValue(key, out List<int>? list))
                            _buckets[key] = list = new List<int>();
                        list.Add(i);
                    }
            }
            _minBucketX = minX; _maxBucketX = maxX;
            _minBucketY = minY; _maxBucketY = maxY;
        }

        public float GetNearestDistance(float x, float y, int stamp)
        {
            int centerX = Bucket(x), centerY = Bucket(y);
            float bestSquared = float.PositiveInfinity;
            int maxRing = Math.Max(
                Math.Max(Math.Abs(centerX - _minBucketX), Math.Abs(centerX - _maxBucketX)),
                Math.Max(Math.Abs(centerY - _minBucketY), Math.Abs(centerY - _maxBucketY)));

            for (int ring = 0; ring <= maxRing; ring++)
            {
                int x0 = centerX - ring, x1 = centerX + ring;
                int y0 = centerY - ring, y1 = centerY + ring;
                for (int bx = x0; bx <= x1; bx++)
                {
                    TestBucket(bx, y0, x, y, stamp, ref bestSquared);
                    if (y1 != y0) TestBucket(bx, y1, x, y, stamp, ref bestSquared);
                }
                for (int by = y0 + 1; by < y1; by++)
                {
                    TestBucket(x0, by, x, y, stamp, ref bestSquared);
                    if (x1 != x0) TestBucket(x1, by, x, y, stamp, ref bestSquared);
                }

                float left = x0 * SegmentBucketSize;
                float right = (x1 + 1) * SegmentBucketSize;
                float top = y0 * SegmentBucketSize;
                float bottom = (y1 + 1) * SegmentBucketSize;
                float lowerBound = MathF.Min(
                    MathF.Min(x - left, right - x),
                    MathF.Min(y - top, bottom - y));
                if (bestSquared <= lowerBound * lowerBound)
                    return MathF.Sqrt(bestSquared);
            }
            return float.IsFinite(bestSquared) ? MathF.Sqrt(bestSquared) : 0f;
        }

        private void TestBucket(int bx, int by, float x, float y, int stamp, ref float bestSquared)
        {
            if (!_buckets.TryGetValue(Key(bx, by), out List<int>? indices)) return;
            SKPoint p = new(x, y);
            foreach (int index in indices)
            {
                if (_lastTested[index] == stamp) continue;
                _lastTested[index] = stamp;
                LineSegment segment = _segments[index];
                float distance = DistanceToSegment(p, segment.A, segment.B);
                float squared = distance * distance;
                if (squared < bestSquared) bestSquared = squared;
            }
        }

        private static int Bucket(float coordinate) =>
            (int)MathF.Floor(coordinate / SegmentBucketSize);

        private static long Key(int x, int y) =>
            ((long)x << 32) | (uint)y;
    }
}

/// <summary>Raster analysis of a single landform. Query coordinates are world coordinates.</summary>
public sealed class LandformTerrainAnalysisResult
{
    private readonly byte[] _landMask;
    private readonly float[] _distances;

    public int SupersamplingFactor { get; }
    public int OriginX { get; }
    public int OriginY { get; }
    public int Width { get; }
    public int Height { get; }
    public SKRect RasterBounds { get; }
    public int FilledArea { get; }

    /// <summary>Approximate perimeter in map pixels, measured from exposed raster-cell edges.</summary>
    public float CoastlineLength { get; }
    public bool HasCoastline { get; }
    public float MaximumInteriorDistance { get; }
    public ReadOnlyMemory<float> DistanceField => _distances;

    internal LandformTerrainAnalysisResult(
        int originX, int originY, int width, int height, int filledArea,
        byte[] landMask, float[] distances, float maximumDistance,
        int coastlineLength, int supersamplingFactor)
    {
        OriginX = originX; OriginY = originY;
        Width = width; Height = height;
        FilledArea = filledArea;
        CoastlineLength = coastlineLength;
        _landMask = landMask;
        _distances = distances;
        SupersamplingFactor = supersamplingFactor;
        RasterBounds = new SKRect(originX, originY, originX + width, originY + height);
        HasCoastline = maximumDistance > 0f && float.IsFinite(maximumDistance);
        MaximumInteriorDistance = HasCoastline ? maximumDistance : 0f;
    }

    public bool IsLand(int worldX, int worldY) =>
        TryGetIndex(worldX, worldY, out int index) && _landMask[index] != 0;

    /// <summary>Returns the distance from a land-cell center to the nearest vector coastline, in map pixels.</summary>
    public float GetDistanceToCoast(int worldX, int worldY)
    {
        if (!TryGetIndex(worldX, worldY, out int index) || _landMask[index] == 0)
            return 0f;
        return _distances[index];
    }

    /// <summary>Returns coastline distance normalized to 0–1.</summary>
    public float GetNormalizedCoastDistance(int worldX, int worldY)
    {
        if (!HasCoastline || MaximumInteriorDistance <= 0f) return 0f;
        return Math.Clamp(GetDistanceToCoast(worldX, worldY) / MaximumInteriorDistance, 0f, 1f);
    }

    private bool TryGetIndex(int worldX, int worldY, out int index)
    {
        int localX = worldX - OriginX;
        int localY = worldY - OriginY;
        if ((uint)localX >= (uint)Width || (uint)localY >= (uint)Height)
        {
            index = -1;
            return false;
        }
        index = localY * Width + localX;
        return true;
    }

    public void SaveNormalizedCoastDistancePng(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        using SKBitmap bitmap = new(new SKImageInfo(
            Width, Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        Span<byte> pixels = bitmap.GetPixelSpan();
        int rowBytes = bitmap.RowBytes;
        for (int y = 0; y < Height; y++)
        {
            int row = y * rowBytes;
            for (int x = 0; x < Width; x++)
            {
                int index = y * Width + x;
                byte value = 0;
                if (_landMask[index] != 0 && HasCoastline)
                {
                    float normalized = _distances[index] / MaximumInteriorDistance;
                    value = (byte)Math.Clamp((int)MathF.Round(normalized * 255f), 0, 255);
                }
                int pixel = row + x * 4;
                pixels[pixel] = value;
                pixels[pixel + 1] = value;
                pixels[pixel + 2] = value;
                pixels[pixel + 3] = 255;
            }
        }
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        if (data == null)
            throw new InvalidOperationException("Unable to encode the coast-distance diagnostic image.");
        System.IO.File.WriteAllBytes(filePath, data.ToArray());
    }
}
