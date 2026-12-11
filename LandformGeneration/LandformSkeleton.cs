
namespace RealmStudioX.WorldGeneration.LandformGeneration;

using SkiaSharp;

/// <summary>
/// Describes the structural centerlines of a generated landform.
/// </summary>
public sealed class LandformSkeleton
{
    public SKRect Bounds { get; }

    public int Seed { get; }

    public IReadOnlyList<LandformSkeletonBranch> Branches { get; }

    internal LandformSkeleton(
        SKRect bounds,
        int seed,
        IReadOnlyList<LandformSkeletonBranch> branches)
    {
        ArgumentNullException.ThrowIfNull(branches);

        Bounds = bounds;
        Seed = seed;
        Branches = branches;
    }

    /// <summary>
    /// Fits the complete skeleton to the specified rectangle.
    /// Positions are transformed independently along the X and Y
    /// axes. Branch widths are adjusted according to the transformed
    /// local cross-section direction.
    /// </summary>
    public LandformSkeleton FitToBounds(SKRect targetBounds)
    {
        ValidateBounds(targetBounds);

        if (Branches.Count == 0)
            throw new InvalidOperationException(
                "The skeleton contains no branches.");

        SKRect sourceBounds = CalculateEnvelope();

        float scaleX = targetBounds.Width / sourceBounds.Width;
        float scaleY = targetBounds.Height / sourceBounds.Height;

        float sourceCenterX = sourceBounds.MidX;
        float sourceCenterY = sourceBounds.MidY;

        float targetCenterX = targetBounds.MidX;
        float targetCenterY = targetBounds.MidY;

        var transformedBranches =
            new List<LandformSkeletonBranch>(Branches.Count);

        for (int branchIndex = 0;
             branchIndex < Branches.Count;
             branchIndex++)
        {
            LandformSkeletonBranch branch = Branches[branchIndex];
            IReadOnlyList<LandformSkeletonPoint> sourcePoints =
                branch.Points;

            var transformedPoints =
                new LandformSkeletonPoint[sourcePoints.Count];

            for (int i = 0; i < sourcePoints.Count; i++)
            {
                LandformSkeletonPoint point = sourcePoints[i];

                SKPoint position = new(
                    targetCenterX +
                        (point.Position.X - sourceCenterX) * scaleX,
                    targetCenterY +
                        (point.Position.Y - sourceCenterY) * scaleY);

                SKPoint tangent = GetTangent(sourcePoints, i);

                float tangentLength = MathF.Sqrt(
                    tangent.X * tangent.X +
                    tangent.Y * tangent.Y);

                float transformedHalfWidth = point.HalfWidth;

                if (tangentLength > 0.0001f)
                {
                    tangent = new SKPoint(
                        tangent.X / tangentLength,
                        tangent.Y / tangentLength);

                    // The original cross-section is perpendicular
                    // to the original tangent.
                    float normalX = -tangent.Y;
                    float normalY = tangent.X;

                    // Transform the cross-section vector using the
                    // same affine scale as the centerline.
                    float transformedNormalX =
                        normalX * scaleX;

                    float transformedNormalY =
                        normalY * scaleY;

                    float widthScale = MathF.Sqrt(
                        transformedNormalX * transformedNormalX +
                        transformedNormalY * transformedNormalY);

                    transformedHalfWidth *= widthScale;
                }
                else
                {
                    transformedHalfWidth *=
                        MathF.Sqrt(scaleX * scaleY);
                }

                transformedPoints[i] =
                    new LandformSkeletonPoint(
                        position,
                        transformedHalfWidth);
            }

            transformedBranches.Add(
                new LandformSkeletonBranch(
                    branch.ParentBranchIndex,
                    transformedPoints));
        }

        return new LandformSkeleton(
            targetBounds,
            Seed,
            transformedBranches);
    }

    /// <summary>
    /// Calculates the actual skeleton envelope, including
    /// the width of each branch.
    /// </summary>
    private SKRect CalculateEnvelope()
    {
        float left = float.PositiveInfinity;
        float top = float.PositiveInfinity;
        float right = float.NegativeInfinity;
        float bottom = float.NegativeInfinity;

        foreach (LandformSkeletonBranch branch in Branches)
        {
            foreach (LandformSkeletonPoint point in branch.Points)
            {
                float width = point.HalfWidth;

                left = Math.Min(left, point.Position.X - width);
                top = Math.Min(top, point.Position.Y - width);
                right = Math.Max(right, point.Position.X + width);
                bottom = Math.Max(bottom, point.Position.Y + width);
            }
        }

        var bounds = new SKRect(left, top, right, bottom);

        ValidateBounds(bounds);

        return bounds;
    }

    private static SKPoint GetTangent(
        IReadOnlyList<LandformSkeletonPoint> points,
        int index)
    {
        SKPoint previous = points[Math.Max(0, index - 1)].Position;
        SKPoint next = points[Math.Min(points.Count - 1, index + 1)].Position;

        return new SKPoint(
            next.X - previous.X,
            next.Y - previous.Y);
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
                "Bounds must have finite, positive dimensions.",
                nameof(bounds));
        }
    }
}
