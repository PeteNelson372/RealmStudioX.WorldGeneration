
namespace RealmStudioX.WorldGeneration.LandformGeneration;

using SkiaSharp;

/// <summary>
/// Describes a rectangular local coordinate system for generating
/// a landform and positioning its resulting geometry in map space.
/// </summary>
public readonly record struct LandformGenerationArea
{
    public SKPoint Center { get; }

    public float Width { get; }

    public float Height { get; }

    /// <summary>
    /// Rotation in radians, applied clockwise in screen coordinates.
    /// </summary>
    public float Rotation { get; }

    /// <summary>
    /// Axis-aligned bounds in local coordinates, centered at the origin.
    /// </summary>
    public SKRect LocalBounds => new(
        -Width / 2f,
        -Height / 2f,
        Width / 2f,
        Height / 2f);

    public LandformGenerationArea(
        SKPoint center,
        float width,
        float height,
        float rotation = 0f)
    {
        if (!float.IsFinite(center.X) ||
            !float.IsFinite(center.Y))
        {
            throw new ArgumentException(
                "The center must have finite coordinates.",
                nameof(center));
        }

        if (!float.IsFinite(width) || width <= 0f)
            throw new ArgumentOutOfRangeException(nameof(width));

        if (!float.IsFinite(height) || height <= 0f)
            throw new ArgumentOutOfRangeException(nameof(height));

        if (!float.IsFinite(rotation))
            throw new ArgumentOutOfRangeException(nameof(rotation));

        Center = center;
        Width = width;
        Height = height;
        Rotation = rotation;
    }

    /// <summary>
    /// Converts a point from local coordinates to map coordinates.
    /// </summary>
    public SKPoint ToMapCoordinates(SKPoint localPoint)
    {
        float cos = MathF.Cos(Rotation);
        float sin = MathF.Sin(Rotation);

        return new SKPoint(
            Center.X + localPoint.X * cos - localPoint.Y * sin,
            Center.Y + localPoint.X * sin + localPoint.Y * cos);
    }

    /// <summary>
    /// Converts a point from map coordinates to local coordinates.
    /// </summary>
    public SKPoint ToLocalCoordinates(SKPoint mapPoint)
    {
        float dx = mapPoint.X - Center.X;
        float dy = mapPoint.Y - Center.Y;

        float cos = MathF.Cos(Rotation);
        float sin = MathF.Sin(Rotation);

        return new SKPoint(
            dx * cos + dy * sin,
            -dx * sin + dy * cos);
    }

    /// <summary>
    /// Returns the four corners of the rotated rectangle in map coordinates.
    /// </summary>
    public SKPoint[] GetCorners()
    {
        SKRect bounds = LocalBounds;

        return
        [
            ToMapCoordinates(new SKPoint(bounds.Left, bounds.Top)),
            ToMapCoordinates(new SKPoint(bounds.Right, bounds.Top)),
            ToMapCoordinates(new SKPoint(bounds.Right, bounds.Bottom)),
            ToMapCoordinates(new SKPoint(bounds.Left, bounds.Bottom))
        ];
    }

    /// <summary>
    /// Returns the axis-aligned map-space bounding rectangle
    /// surrounding the rotated generation area.
    /// </summary>
    public SKRect GetMapBounds()
    {
        SKPoint[] corners = GetCorners();

        float left = corners.Min(p => p.X);
        float top = corners.Min(p => p.Y);
        float right = corners.Max(p => p.X);
        float bottom = corners.Max(p => p.Y);

        return new SKRect(left, top, right, bottom);
    }

    /// <summary>
    /// Tests whether all four rotated corners lie within map bounds.
    /// </summary>
    public bool IsInside(SKRect mapBounds)
    {
        foreach (SKPoint corner in GetCorners())
        {
            if (corner.X < mapBounds.Left ||
                corner.X > mapBounds.Right ||
                corner.Y < mapBounds.Top ||
                corner.Y > mapBounds.Bottom)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Tests intersection with another oriented generation area.
    /// An optional separation distance requires that much clearance
    /// between the two rectangles.
    /// </summary>
    public bool Intersects(
        LandformGenerationArea other,
        float separation = 0f)
    {
        if (!float.IsFinite(separation) || separation < 0f)
            throw new ArgumentOutOfRangeException(nameof(separation));

        // First perform a cheap axis-aligned rejection test.
        if (!GetMapBounds().IntersectsWith(other.GetMapBounds()))
        {
            if (separation == 0f)
                return false;
        }

        float cosA = MathF.Cos(Rotation);
        float sinA = MathF.Sin(Rotation);

        float cosB = MathF.Cos(other.Rotation);
        float sinB = MathF.Sin(other.Rotation);

        // The two local axes of each rectangle form the four
        // candidate separating axes.
        Span<SKPoint> axes =
        [
            new SKPoint(cosA, sinA),
            new SKPoint(-sinA, cosA),
            new SKPoint(cosB, sinB),
            new SKPoint(-sinB, cosB)
        ];

        float dx = other.Center.X - Center.X;
        float dy = other.Center.Y - Center.Y;

        float halfWidthA = Width / 2f;
        float halfHeightA = Height / 2f;

        float halfWidthB = other.Width / 2f;
        float halfHeightB = other.Height / 2f;

        foreach (SKPoint axis in axes)
        {
            float distance = MathF.Abs(
                dx * axis.X + dy * axis.Y);

            float radiusA =
                halfWidthA * MathF.Abs(
                    cosA * axis.X + sinA * axis.Y) +
                halfHeightA * MathF.Abs(
                    -sinA * axis.X + cosA * axis.Y);

            float radiusB =
                halfWidthB * MathF.Abs(
                    cosB * axis.X + sinB * axis.Y) +
                halfHeightB * MathF.Abs(
                    -sinB * axis.X + cosB * axis.Y);

            if (distance >= radiusA + radiusB + separation)
                return false;
        }

        return true;
    }
}
