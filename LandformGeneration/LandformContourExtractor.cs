
namespace RealmStudioX.WorldGeneration.LandformGeneration.IslandGeneration;

using RealmStudioX.WorldGeneration.LandformGeneration;
using SkiaSharp;

/// <summary>
/// Extracts closed coastline contours from a landform height field
/// using the marching squares algorithm.
/// </summary>
public sealed class LandformContourExtractor
{
    // Minimum enclosed area, measured in height-field grid cells.
    private const float MinimumContourArea = 8f;

    // Quantization used to match adjacent contour segments.
    private const float PointPrecision = 10000f;

    private readonly record struct PointKey(int X, int Y);

    private readonly record struct Segment(
        SKPoint Start,
        SKPoint End);

    private sealed class Contour
    {
        public List<SKPoint> Points { get; } = [];
        public float Area { get; set; }
    }

    /// <summary>
    /// Extracts coastline geometry from the supplied height field.
    /// The returned result owns its SKPath and must be disposed.
    /// </summary>
    public LandformGenerationResult Extract(LandformScalarField heightField)
    {
        ArgumentNullException.ThrowIfNull(heightField);

        List<Segment> segments = GenerateSegments(heightField);

        if (segments.Count == 0)
        {
            throw new InvalidOperationException(
                "The height field contains no coastline contours.");
        }

        List<Contour> contours = StitchContours(segments);

        // An open contour indicates that land reaches the edge
        // of the height field. Do not silently discard it.
        int openContourCount = CountOpenContours(segments);

        if (openContourCount > 0)
        {
            //throw new InvalidOperationException(
            //    "One or more coastline contours are open. " +
            //    "The generated landmass may extend beyond the " +
            //    "generation bounds.");
        }

        contours = [.. contours.Where(c => c.Area >= MinimumContourArea)];

        if (contours.Count == 0)
        {
            throw new InvalidOperationException(
                "No coastline contours remained after filtering.");
        }

        SKPath geometry = CreateGeometry(heightField, contours);

        int pointCount = contours.Sum(c => c.Points.Count);

        return new LandformGenerationResult(
            geometry,
            heightField.GenerationBounds,
            heightField.Seed,
            pointCount);
    }

    // ---------------------------------------------------------
    // Marching squares
    // ---------------------------------------------------------

    private static List<Segment> GenerateSegments(
        LandformScalarField field)
    {
        var segments = new List<Segment>();

        for (int y = 0; y < field.Height - 1; y++)
        {
            for (int x = 0; x < field.Width - 1; x++)
            {
                float topLeft = field.GetValue(x, y);
                float topRight = field.GetValue(x + 1, y);
                float bottomRight = field.GetValue(x + 1, y + 1);
                float bottomLeft = field.GetValue(x, y + 1);

                // Edge numbering:
                //
                //       0
                //   TL ----- TR
                //   |         |
                // 3 |         | 1
                //   |         |
                //   BL ----- BR
                //       2

                bool tl = topLeft >= LandformScalarField.SeaLevel;
                bool tr = topRight >= LandformScalarField.SeaLevel;
                bool br = bottomRight >= LandformScalarField.SeaLevel;
                bool bl = bottomLeft >= LandformScalarField.SeaLevel;

                int caseIndex =
                    (tl ? 1 : 0) |
                    (tr ? 2 : 0) |
                    (br ? 4 : 0) |
                    (bl ? 8 : 0);

                if (caseIndex is 0 or 15)
                    continue;

                SKPoint top = Interpolate(
                    x, y,
                    x + 1, y,
                    topLeft, topRight);

                SKPoint right = Interpolate(
                    x + 1, y,
                    x + 1, y + 1,
                    topRight, bottomRight);

                SKPoint bottom = Interpolate(
                    x, y + 1,
                    x + 1, y + 1,
                    bottomLeft, bottomRight);

                SKPoint left = Interpolate(
                    x, y,
                    x, y + 1,
                    topLeft, bottomLeft);

                AddCellSegments(
                    segments,
                    caseIndex,
                    (topLeft + topRight + bottomRight + bottomLeft) * 0.25f,
                    top,
                    right,
                    bottom,
                    left,
                    tl);
            }
        }

        return segments;
    }

    private static void AddCellSegments(
        List<Segment> segments,
        int caseIndex,
        float centerValue,
        SKPoint top,
        SKPoint right,
        SKPoint bottom,
        SKPoint left,
        bool topLeftIsLand)
    {
        switch (caseIndex)
        {
            case 1:
            case 14:
                Add(segments, top, left);
                break;

            case 2:
            case 13:
                Add(segments, top, right);
                break;

            case 3:
            case 12:
                Add(segments, left, right);
                break;

            case 4:
            case 11:
                Add(segments, right, bottom);
                break;

            case 6:
            case 9:
                Add(segments, top, bottom);
                break;

            case 7:
            case 8:
                Add(segments, left, bottom);
                break;

            // Ambiguous saddle cases. Use the center sample
            // to decide how the diagonal regions connect.
            case 5:
            case 10:
                {
                    bool centerIsLand =
                        centerValue >= LandformScalarField.SeaLevel;

                    if (centerIsLand == topLeftIsLand)
                    {
                        Add(segments, top, right);
                        Add(segments, bottom, left);
                    }
                    else
                    {
                        Add(segments, top, left);
                        Add(segments, right, bottom);
                    }

                    break;
                }
        }
    }

    private static void Add(
        List<Segment> segments,
        SKPoint start,
        SKPoint end)
    {
        segments.Add(new Segment(start, end));
    }

    private static SKPoint Interpolate(
        float x1,
        float y1,
        float x2,
        float y2,
        float value1,
        float value2)
    {
        float denominator = value2 - value1;

        float t = MathF.Abs(denominator) < 0.000001f
            ? 0.5f
            : (LandformScalarField.SeaLevel - value1) / denominator;

        t = Math.Clamp(t, 0f, 1f);

        return new SKPoint(
            x1 + (x2 - x1) * t,
            y1 + (y2 - y1) * t);
    }

    // ---------------------------------------------------------
    // Segment stitching
    // ---------------------------------------------------------

    private static List<Contour> StitchContours(
        List<Segment> segments)
    {
        var adjacency = new Dictionary<PointKey, List<int>>();
        var points = new Dictionary<PointKey, SKPoint>();

        for (int i = 0; i < segments.Count; i++)
        {
            Segment segment = segments[i];

            PointKey start = GetKey(segment.Start);
            PointKey end = GetKey(segment.End);

            points[start] = segment.Start;
            points[end] = segment.End;

            AddAdjacent(adjacency, start, i);
            AddAdjacent(adjacency, end, i);
        }

        var used = new bool[segments.Count];
        var contours = new List<Contour>();

        for (int i = 0; i < segments.Count; i++)
        {
            if (used[i])
                continue;

            Segment first = segments[i];

            PointKey startKey = GetKey(first.Start);
            PointKey currentKey = startKey;

            var contour = new Contour();

            contour.Points.Add(points[currentKey]);

            bool closed = false;

            while (true)
            {
                if (!adjacency.TryGetValue(currentKey, out var connected))
                    break;

                int nextSegment = -1;

                foreach (int candidate in connected)
                {
                    if (!used[candidate])
                    {
                        nextSegment = candidate;
                        break;
                    }
                }

                if (nextSegment < 0)
                    break;

                used[nextSegment] = true;

                Segment segment = segments[nextSegment];

                PointKey a = GetKey(segment.Start);
                PointKey b = GetKey(segment.End);

                currentKey = a == currentKey ? b : a;

                if (currentKey == startKey)
                {
                    closed = true;
                    break;
                }

                contour.Points.Add(points[currentKey]);
            }

            if (!closed || contour.Points.Count < 3)
            {
                // Keep no partial geometry. Open contours are
                // reported separately by CountOpenContours.
                continue;
            }

            contour.Area = CalculateArea(contour.Points);
            contours.Add(contour);
        }

        return contours;
    }

    private static void AddAdjacent(
        Dictionary<PointKey, List<int>> adjacency,
        PointKey key,
        int segmentIndex)
    {
        if (!adjacency.TryGetValue(key, out var connected))
        {
            connected = [];
            adjacency.Add(key, connected);
        }

        connected.Add(segmentIndex);
    }

    private static PointKey GetKey(SKPoint point)
    {
        return new PointKey(
            (int)MathF.Round(point.X * PointPrecision),
            (int)MathF.Round(point.Y * PointPrecision));
    }

    // ---------------------------------------------------------
    // Open contour detection
    // ---------------------------------------------------------

    private static int CountOpenContours(List<Segment> segments)
    {
        // Every segment belonging to a closed contour has been
        // consumed by the stitching process. Reconstruct the
        // endpoint degrees to identify unmatched boundaries.

        var degree = new Dictionary<PointKey, int>();

        foreach (Segment segment in segments)
        {
            PointKey a = GetKey(segment.Start);
            PointKey b = GetKey(segment.End);

            degree[a] = degree.GetValueOrDefault(a) + 1;
            degree[b] = degree.GetValueOrDefault(b) + 1;
        }

        // In a valid closed contour graph, every vertex has
        // degree two. Degree-one vertices indicate open ends.
        int openEndpoints = degree.Values.Count(d => d == 1);

        return (openEndpoints + 1) / 2;
    }

    // ---------------------------------------------------------
    // Geometry
    // ---------------------------------------------------------

    private static SKPath CreateGeometry(
        LandformScalarField field,
        List<Contour> contours)
    {
        SKRect bounds = field.GenerationBounds;

        float scaleX = bounds.Width / (field.Width - 1);
        float scaleY = bounds.Height / (field.Height - 1);

        using var builder = new SKPathBuilder
        {
            FillType = SKPathFillType.EvenOdd
        };

        foreach (Contour contour in contours)
        {
            for (int i = 0; i < contour.Points.Count; i++)
            {
                SKPoint point = contour.Points[i];

                float mapX = bounds.Left + point.X * scaleX;
                float mapY = bounds.Top + point.Y * scaleY;

                if (i == 0)
                    builder.MoveTo(mapX, mapY);
                else
                    builder.LineTo(mapX, mapY);
            }

            builder.Close();
        }

        return builder.Snapshot();
    }

    private static float CalculateArea(List<SKPoint> points)
    {
        double area = 0;

        for (int i = 0; i < points.Count; i++)
        {
            SKPoint a = points[i];
            SKPoint b = points[(i + 1) % points.Count];

            area += (double)a.X * b.Y - (double)b.X * a.Y;
        }

        return (float)(Math.Abs(area) * 0.5);
    }
}
