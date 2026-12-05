
namespace RealmStudioX.WorldGeneration.LandformGeneration;

using SkiaSharp;

/// <summary>
/// Generates a structural skeleton consisting of either an
/// elliptical core or a curved primary spine, together with
/// secondary and tertiary branches.
/// </summary>
public sealed class LandformSkeletonGenerator
{
    private const int SpineSamplesPerSegment = 16;
    private const int BranchSampleCount = 24;
    private const int EllipseSampleCount = 64;

    private const float BoundaryMargin = 0.06f;

    public LandformSkeleton Generate(
        SKRect bounds,
        LandformGenerationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        ValidateBounds(bounds);

        int seed = options.Seed ?? Random.Shared.Next();
        var random = new Random(seed);

        float minimumDimension = Math.Min(
            bounds.Width,
            bounds.Height);

        bool useEllipticalCore = random.NextSingle() < 0.5f;

        List<LandformSkeletonPoint> primaryPoints =
            useEllipticalCore
                ? GenerateEllipticalCore(
                    bounds,
                    minimumDimension,
                    random)
                : GenerateCurvedSpine(
                    bounds,
                    minimumDimension,
                    random);

        var branches = new List<LandformSkeletonBranch>
        {
            new(-1, primaryPoints)
        };

        if (useEllipticalCore)
        {
            GenerateEllipticalBranches(
                bounds,
                minimumDimension,
                branches,
                random);
        }
        else
        {
            GenerateSpineBranches(
                bounds,
                minimumDimension,
                branches,
                random);
        }

        return new LandformSkeleton(
            bounds,
            seed,
            branches.ToArray());
    }

    // -----------------------------------------------------
    // Elliptical core
    // -----------------------------------------------------

    private static List<LandformSkeletonPoint>
        GenerateEllipticalCore(
            SKRect bounds,
            float minimumDimension,
            Random random)
    {
        float centerX = (bounds.Left + bounds.Right) * 0.5f;
        float centerY = (bounds.Top + bounds.Bottom) * 0.5f;

        float angle = NextFloat(random, 0f, MathF.Tau);

        float directionX = MathF.Cos(angle);
        float directionY = MathF.Sin(angle);

        float normalX = -directionY;
        float normalY = directionX;

        float availableMajor = Math.Min(
            DistanceToBoundary(
                bounds, centerX, centerY,
                directionX, directionY),
            DistanceToBoundary(
                bounds, centerX, centerY,
                -directionX, -directionY));

        float availableMinor = Math.Min(
            DistanceToBoundary(
                bounds, centerX, centerY,
                normalX, normalY),
            DistanceToBoundary(
                bounds, centerX, centerY,
                -normalX, -normalY));

        float axisRatio = NextFloat(random, 1.0f, 3.0f);

        float majorRadius = Math.Min(
            availableMajor * NextFloat(random, 0.55f, 0.82f),
            availableMinor * axisRatio * 0.82f);

        float minorRadius = majorRadius / axisRatio;

        var result = new List<LandformSkeletonPoint>(
            EllipseSampleCount + 1);

        for (int i = 0; i <= EllipseSampleCount; i++)
        {
            float t = -1f + 2f * i / EllipseSampleCount;

            float x = centerX +
                directionX * majorRadius * t;

            float y = centerY +
                directionY * majorRadius * t;

            float halfWidth = minorRadius *
                MathF.Sqrt(Math.Max(0f, 1f - t * t));

            result.Add(new LandformSkeletonPoint(
                new SKPoint(x, y),
                halfWidth));
        }

        return result;
    }

    // -----------------------------------------------------
    // Elliptical secondary and tertiary branches
    // -----------------------------------------------------

    private static void GenerateEllipticalBranches(
        SKRect bounds,
        float minimumDimension,
        List<LandformSkeletonBranch> branches,
        Random random)
    {
        IReadOnlyList<LandformSkeletonPoint> core =
            branches[0].Points;

        // Distribute secondary branches across the major axis.
        int secondaryCount = random.Next(5, 11);

        List<int> attachmentIndices =
            GenerateDistributedAttachmentIndices(
                core.Count,
                secondaryCount,
                random);

        foreach (int attachmentIndex in attachmentIndices)
        {
            List<LandformSkeletonPoint>? points =
                GenerateBranch(
                    bounds,
                    minimumDimension,
                    core,
                    attachmentIndex,
                    random,
                    minimumDimension * 0.12f,
                    minimumDimension * 0.35f,
                    0.50f,
                    0.85f,
                    0.12f,
                    0.35f,
                    0.25f,
                    0.90f,
                    0.75f);

            if (points is null)
                continue;

            branches.Add(new LandformSkeletonBranch(
                0,
                points));
        }

        // Add tertiary branches to randomly selected
        // secondary branches.
        int tertiaryCount = random.Next(2, 9);

        for (int i = 0; i < tertiaryCount; i++)
        {
            if (branches.Count <= 1)
                break;

            int parentIndex = random.Next(1, branches.Count);

            IReadOnlyList<LandformSkeletonPoint> parent =
                branches[parentIndex].Points;

            int attachmentIndex = random.Next(
                3,
                parent.Count - 3);

            List<LandformSkeletonPoint>? points =
                GenerateBranch(
                    bounds,
                    minimumDimension,
                    parent,
                    attachmentIndex,
                    random,
                    minimumDimension * 0.07f,
                    minimumDimension * 0.22f,
                    0.45f,
                    0.75f,
                    0.10f,
                    0.30f,
                    0.20f,
                    0.65f,
                    1.0f);

            if (points is null)
                continue;

            branches.Add(new LandformSkeletonBranch(
                parentIndex,
                points));
        }
    }

    /// <summary>
    /// Produces attachment positions distributed across the
    /// available centerline, with randomized positions within
    /// each interval.
    /// </summary>
    private static List<int> GenerateDistributedAttachmentIndices(
        int pointCount,
        int attachmentCount,
        Random random)
    {
        const int endMargin = 4;

        int firstIndex = endMargin;
        int lastIndex = pointCount - endMargin - 1;

        int availableCount = lastIndex - firstIndex + 1;

        var result = new List<int>(attachmentCount);

        for (int i = 0; i < attachmentCount; i++)
        {
            float intervalStart =
                i / (float)attachmentCount;

            float intervalEnd =
                (i + 1) / (float)attachmentCount;

            float position = NextFloat(
                random,
                intervalStart,
                intervalEnd);

            int index = firstIndex +
                (int)(position * availableCount);

            index = Math.Clamp(
                index,
                firstIndex,
                lastIndex);

            result.Add(index);
        }

        return result;
    }

    // -----------------------------------------------------
    // Curved primary spine
    // -----------------------------------------------------

    private static List<LandformSkeletonPoint>
        GenerateCurvedSpine(
            SKRect bounds,
            float minimumDimension,
            Random random)
    {
        float centerX = (bounds.Left + bounds.Right) * 0.5f;
        float centerY = (bounds.Top + bounds.Bottom) * 0.5f;

        float angle = NextFloat(random, 0f, MathF.Tau);

        float directionX = MathF.Cos(angle);
        float directionY = MathF.Sin(angle);

        float normalX = -directionY;
        float normalY = directionX;

        float positiveDistance = DistanceToBoundary(
            bounds,
            centerX,
            centerY,
            directionX,
            directionY);

        float negativeDistance = DistanceToBoundary(
            bounds,
            centerX,
            centerY,
            -directionX,
            -directionY);

        float availableLength = Math.Min(
            positiveDistance,
            negativeDistance);

        float halfLength = availableLength *
            NextFloat(random, 0.35f, 0.88f);

        float lateralAmplitude = minimumDimension *
            NextFloat(random, 0.02f, 0.32f);

        float baseWidth = minimumDimension *
            NextFloat(random, 0.06f, 0.15f);

        int controlPointCount = random.Next(5, 9);

        var controls = new List<LandformSkeletonPoint>(
            controlPointCount);

        for (int i = 0; i < controlPointCount; i++)
        {
            float t = i / (float)(controlPointCount - 1);

            float longitudinal =
                (t * 2f - 1f) * halfLength;

            float lateralOffset =
                i == 0 || i == controlPointCount - 1
                    ? NextFloat(random, -0.02f, 0.02f) *
                      minimumDimension
                    : NextFloat(random, -1f, 1f) *
                      lateralAmplitude;

            float x = centerX +
                directionX * longitudinal +
                normalX * lateralOffset;

            float y = centerY +
                directionY * longitudinal +
                normalY * lateralOffset;

            float widthVariation =
                NextFloat(random, 0.72f, 1.30f);

            float halfWidth = baseWidth * widthVariation;

            controls.Add(new LandformSkeletonPoint(
                ClampToBounds(
                    new SKPoint(x, y),
                    bounds,
                    minimumDimension * BoundaryMargin),
                halfWidth));
        }

        return SampleCatmullRom(controls);
    }

    // -----------------------------------------------------
    // Curved-spine secondary branches
    // -----------------------------------------------------

    private static void GenerateSpineBranches(
        SKRect bounds,
        float minimumDimension,
        List<LandformSkeletonBranch> branches,
        Random random)
    {
        IReadOnlyList<LandformSkeletonPoint> spine =
            branches[0].Points;

        int branchCount = random.Next(2, 8);

        for (int i = 0; i < branchCount; i++)
        {
            int attachmentIndex = random.Next(
                3,
                spine.Count - 3);

            List<LandformSkeletonPoint>? points =
                GenerateBranch(
                    bounds,
                    minimumDimension,
                    spine,
                    attachmentIndex,
                    random,
                    minimumDimension * 0.12f,
                    minimumDimension * 0.34f,
                    0.50f,
                    0.85f,
                    0.12f,
                    0.35f,
                    0.25f,
                    0.90f,
                    0.75f);

            if (points is null)
                continue;

            branches.Add(new LandformSkeletonBranch(
                0,
                points));
        }
    }

    // -----------------------------------------------------
    // General branch generation
    // -----------------------------------------------------

    private static List<LandformSkeletonPoint>? GenerateBranch(
        SKRect bounds,
        float minimumDimension,
        IReadOnlyList<LandformSkeletonPoint> parent,
        int attachmentIndex,
        Random random,
        float minimumLength,
        float maximumLength,
        float minimumStartWidthFactor,
        float maximumStartWidthFactor,
        float minimumEndWidthFactor,
        float maximumEndWidthFactor,
        float minimumBulgeFactor,
        float maximumBulgeFactor,
        float angleVariation)
    {
        if (attachmentIndex < 1 ||
            attachmentIndex >= parent.Count - 1)
        {
            return null;
        }

        LandformSkeletonPoint attachment =
            parent[attachmentIndex];

        SKPoint previous =
            parent[attachmentIndex - 1].Position;

        SKPoint next =
            parent[attachmentIndex + 1].Position;

        float tangentX = next.X - previous.X;
        float tangentY = next.Y - previous.Y;

        float tangentLength = MathF.Sqrt(
            tangentX * tangentX +
            tangentY * tangentY);

        if (tangentLength < 0.0001f)
            return null;

        tangentX /= tangentLength;
        tangentY /= tangentLength;

        float side = random.NextSingle() < 0.5f
            ? -1f
            : 1f;

        float baseAngle =
            MathF.Atan2(tangentY, tangentX) +
            side * MathF.PI * 0.5f;

        float angle = baseAngle +
            NextFloat(
                random,
                -angleVariation,
                angleVariation);

        float branchLength = NextFloat(
            random,
            minimumLength,
            maximumLength);

        float directionX = MathF.Cos(angle);
        float directionY = MathF.Sin(angle);

        SKPoint endpoint = new(
            attachment.Position.X +
                directionX * branchLength,
            attachment.Position.Y +
                directionY * branchLength);

        endpoint = ClampToBounds(
            endpoint,
            bounds,
            minimumDimension * BoundaryMargin);

        float actualLength = Distance(
            attachment.Position,
            endpoint);

        if (actualLength < minimumDimension * 0.07f)
            return null;

        float curveVariation = NextFloat(
            random,
            -0.25f,
            0.25f) * actualLength;

        float normalX = -directionY;
        float normalY = directionX;

        SKPoint control1 = new(
            attachment.Position.X +
                directionX * actualLength * 0.32f +
                normalX * curveVariation,
            attachment.Position.Y +
                directionY * actualLength * 0.32f +
                normalY * curveVariation);

        SKPoint control2 = new(
            endpoint.X -
                directionX * actualLength * 0.28f -
                normalX * curveVariation * 0.5f,
            endpoint.Y -
                directionY * actualLength * 0.28f -
                normalY * curveVariation * 0.5f);

        control1 = ClampToBounds(control1, bounds, 0f);
        control2 = ClampToBounds(control2, bounds, 0f);

        float startWidth = attachment.HalfWidth *
            NextFloat(
                random,
                minimumStartWidthFactor,
                maximumStartWidthFactor);

        float endWidth = startWidth *
            NextFloat(
                random,
                minimumEndWidthFactor,
                maximumEndWidthFactor);

        float bulge = startWidth *
            NextFloat(
                random,
                minimumBulgeFactor,
                maximumBulgeFactor);

        return SampleBezierBranch(
            attachment.Position,
            control1,
            control2,
            endpoint,
            startWidth,
            endWidth,
            bulge);
    }

    // -----------------------------------------------------
    // Boundary distance
    // -----------------------------------------------------

    private static float DistanceToBoundary(
        SKRect bounds,
        float x,
        float y,
        float directionX,
        float directionY)
    {
        float distanceX = float.PositiveInfinity;
        float distanceY = float.PositiveInfinity;

        if (directionX > 0f)
            distanceX = (bounds.Right - x) / directionX;
        else if (directionX < 0f)
            distanceX = (bounds.Left - x) / directionX;

        if (directionY > 0f)
            distanceY = (bounds.Bottom - y) / directionY;
        else if (directionY < 0f)
            distanceY = (bounds.Top - y) / directionY;

        return Math.Min(distanceX, distanceY);
    }

    // -----------------------------------------------------
    // Catmull-Rom spine sampling
    // -----------------------------------------------------

    private static List<LandformSkeletonPoint>
        SampleCatmullRom(
            IReadOnlyList<LandformSkeletonPoint> controls)
    {
        var result = new List<LandformSkeletonPoint>();

        for (int i = 0; i < controls.Count - 1; i++)
        {
            LandformSkeletonPoint p0 =
                controls[Math.Max(0, i - 1)];

            LandformSkeletonPoint p1 = controls[i];
            LandformSkeletonPoint p2 = controls[i + 1];

            LandformSkeletonPoint p3 =
                controls[Math.Min(controls.Count - 1, i + 2)];

            for (int j = 0; j < SpineSamplesPerSegment; j++)
            {
                float t = j / (float)SpineSamplesPerSegment;

                result.Add(new LandformSkeletonPoint(
                    CatmullRom(
                        p0.Position,
                        p1.Position,
                        p2.Position,
                        p3.Position,
                        t),
                    CatmullRom(
                        p0.HalfWidth,
                        p1.HalfWidth,
                        p2.HalfWidth,
                        p3.HalfWidth,
                        t)));
            }
        }

        result.Add(controls[^1]);

        return result;
    }

    private static SKPoint CatmullRom(
        SKPoint p0,
        SKPoint p1,
        SKPoint p2,
        SKPoint p3,
        float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;

        return new SKPoint(
            0.5f * (
                2f * p1.X +
                (-p0.X + p2.X) * t +
                (2f * p0.X - 5f * p1.X +
                 4f * p2.X - p3.X) * t2 +
                (-p0.X + 3f * p1.X -
                 3f * p2.X + p3.X) * t3),

            0.5f * (
                2f * p1.Y +
                (-p0.Y + p2.Y) * t +
                (2f * p0.Y - 5f * p1.Y +
                 4f * p2.Y - p3.Y) * t2 +
                (-p0.Y + 3f * p1.Y -
                 3f * p2.Y + p3.Y) * t3));
    }

    private static float CatmullRom(
        float p0,
        float p1,
        float p2,
        float p3,
        float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;

        return 0.5f * (
            2f * p1 +
            (-p0 + p2) * t +
            (2f * p0 - 5f * p1 +
             4f * p2 - p3) * t2 +
            (-p0 + 3f * p1 -
             3f * p2 + p3) * t3);
    }

    // -----------------------------------------------------
    // Bézier branch sampling
    // -----------------------------------------------------

    private static List<LandformSkeletonPoint>
        SampleBezierBranch(
            SKPoint p0,
            SKPoint p1,
            SKPoint p2,
            SKPoint p3,
            float startWidth,
            float endWidth,
            float bulge)
    {
        var result = new List<LandformSkeletonPoint>(
            BranchSampleCount + 1);

        for (int i = 0; i <= BranchSampleCount; i++)
        {
            float t = i / (float)BranchSampleCount;
            float inverse = 1f - t;

            float x =
                inverse * inverse * inverse * p0.X +
                3f * inverse * inverse * t * p1.X +
                3f * inverse * t * t * p2.X +
                t * t * t * p3.X;

            float y =
                inverse * inverse * inverse * p0.Y +
                3f * inverse * inverse * t * p1.Y +
                3f * inverse * t * t * p2.Y +
                t * t * t * p3.Y;

            float width = float.Lerp(
                startWidth,
                endWidth,
                t);

            width += bulge * MathF.Sin(t * MathF.PI);

            result.Add(new LandformSkeletonPoint(
                new SKPoint(x, y),
                width));
        }

        return result;
    }

    // -----------------------------------------------------
    // Utility methods
    // -----------------------------------------------------

    private static float NextFloat(
        Random random,
        float minimum,
        float maximum)
    {
        return minimum +
            random.NextSingle() * (maximum - minimum);
    }

    private static float Distance(
        SKPoint a,
        SKPoint b)
    {
        float dx = b.X - a.X;
        float dy = b.Y - a.Y;

        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private static SKPoint ClampToBounds(
        SKPoint point,
        SKRect bounds,
        float margin)
    {
        return new SKPoint(
            Math.Clamp(
                point.X,
                bounds.Left + margin,
                bounds.Right - margin),
            Math.Clamp(
                point.Y,
                bounds.Top + margin,
                bounds.Bottom - margin));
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
