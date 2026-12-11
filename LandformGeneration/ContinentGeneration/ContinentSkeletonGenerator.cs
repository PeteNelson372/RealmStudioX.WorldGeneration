
namespace RealmStudioX.WorldGeneration.LandformGeneration;

using SkiaSharp;

/// <summary>
/// Generates a continent skeleton composed of multiple substantial
/// land masses connected by narrower curved land bridges.
/// The supplied bounds establish a reference scale only.
/// Skeleton geometry is not constrained by those bounds.
/// </summary>
public sealed class ContinentSkeletonGenerator
{
    private const int EllipseSampleCount = 64;
    private const int BridgeSampleCount = 32;
    private const int BranchSampleCount = 24;

    public LandformSkeleton Generate(
        SKRect bounds,
        LandformGenerationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateBounds(bounds);

        int seed = options.Seed ?? Random.Shared.Next();
        var random = new Random(seed);

        float referenceWidth = bounds.Width;
        float referenceHeight = bounds.Height;
        float minimumDimension = Math.Min(
            referenceWidth,
            referenceHeight);

        SKPoint referenceCenter = new(
            bounds.MidX,
            bounds.MidY);

        int sectionCount = random.Next(2, 4);

        List<Section> sections = GenerateSections(
            referenceCenter,
            referenceWidth,
            referenceHeight,
            minimumDimension,
            sectionCount,
            random);

        var branches = new List<LandformSkeletonBranch>();

        // Generate the major continental sections.
        foreach (Section section in sections)
        {
            branches.Add(new LandformSkeletonBranch(
                -1,
                GenerateEllipticalCore(section)));
        }

        // Connect the major sections.
        for (int i = 0; i < sections.Count - 1; i++)
        {
            branches.Add(new LandformSkeletonBranch(
                i,
                GenerateBridge(
                    sections[i],
                    sections[i + 1],
                    random)));
        }

        // Add unconstrained coastal extensions.
        for (int i = 0; i < sections.Count; i++)
        {
            GenerateSectionExtensions(
                sections[i],
                i,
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
    // Major continental sections
    // -----------------------------------------------------

    private static List<Section> GenerateSections(
        SKPoint referenceCenter,
        float referenceWidth,
        float referenceHeight,
        float minimumDimension,
        int sectionCount,
        Random random)
    {
        var centers = new List<SKPoint>(sectionCount);

        // Place the first section near the reference center.
        centers.Add(new SKPoint(
            referenceCenter.X + RandomRange(
                random,
                -referenceWidth * 0.12f,
                referenceWidth * 0.12f),

            referenceCenter.Y + RandomRange(
                random,
                -referenceHeight * 0.12f,
                referenceHeight * 0.12f)));

        // Distribute additional sections around the first.
        for (int i = 1; i < sectionCount; i++)
        {
            SKPoint previous = centers[^1];

            centers.Add(new SKPoint(
                previous.X + RandomRange(
                    random,
                    -referenceWidth * 0.22f,
                    referenceWidth * 0.22f),

                previous.Y + RandomRange(
                    random,
                    -referenceHeight * 0.22f,
                    referenceHeight * 0.22f)));
        }

        var sections = new List<Section>(sectionCount);

        foreach (SKPoint center in centers)
        {
            float angle = RandomRange(
                random,
                0f,
                MathF.Tau);

            float majorRadius = minimumDimension *
                RandomRange(random, 0.22f, 0.32f);

            float minorRadius = minimumDimension *
                RandomRange(random, 0.13f, 0.20f);

            sections.Add(new Section(
                center,
                angle,
                majorRadius,
                minorRadius));
        }

        return sections;
    }

    // -----------------------------------------------------
    // Elliptical section geometry
    // -----------------------------------------------------

    private static List<LandformSkeletonPoint>
        GenerateEllipticalCore(Section section)
    {
        float directionX = MathF.Cos(section.Angle);
        float directionY = MathF.Sin(section.Angle);

        var result = new List<LandformSkeletonPoint>(
            EllipseSampleCount + 1);

        for (int i = 0; i <= EllipseSampleCount; i++)
        {
            float t = -1f + 2f * i / EllipseSampleCount;

            float x = section.Center.X +
                directionX * section.MajorRadius * t;

            float y = section.Center.Y +
                directionY * section.MajorRadius * t;

            float halfWidth = section.MinorRadius *
                MathF.Sqrt(Math.Max(0f, 1f - t * t));

            result.Add(new LandformSkeletonPoint(
                new SKPoint(x, y),
                halfWidth));
        }

        return result;
    }

    // -----------------------------------------------------
    // Connecting land bridges
    // -----------------------------------------------------

    private static List<LandformSkeletonPoint> GenerateBridge(
        Section first,
        Section second,
        Random random)
    {
        float dx = second.Center.X - first.Center.X;
        float dy = second.Center.Y - first.Center.Y;

        float distance = MathF.Sqrt(dx * dx + dy * dy);

        if (distance < 0.001f)
        {
            dx = 1f;
            dy = 0f;
            distance = 1f;
        }

        float directionX = dx / distance;
        float directionY = dy / distance;

        float firstReach = first.MajorRadius * 0.55f;
        float secondReach = second.MajorRadius * 0.55f;

        SKPoint start = new(
            first.Center.X + directionX * firstReach,
            first.Center.Y + directionY * firstReach);

        SKPoint end = new(
            second.Center.X - directionX * secondReach,
            second.Center.Y - directionY * secondReach);

        float bridgeLength = Distance(start, end);

        float normalX = -directionY;
        float normalY = directionX;

        float width = Math.Min(
            first.MinorRadius,
            second.MinorRadius) *
            RandomRange(random, 0.28f, 0.42f);

        float endWidth = width *
            RandomRange(random, 0.75f, 1.15f);

        float bulge = width *
            RandomRange(random, 0.15f, 0.45f);

        float curve = RandomRange(
            random,
            -0.24f,
            0.24f) * bridgeLength;

        SKPoint control1 = new(
            start.X + directionX * bridgeLength * 0.33f +
                normalX * curve,
            start.Y + directionY * bridgeLength * 0.33f +
                normalY * curve);

        SKPoint control2 = new(
            end.X - directionX * bridgeLength * 0.33f +
                normalX * curve,
            end.Y - directionY * bridgeLength * 0.33f +
                normalY * curve);

        return SampleBezier(
            start,
            control1,
            control2,
            end,
            width,
            endWidth,
            bulge,
            BridgeSampleCount);
    }

    // -----------------------------------------------------
    // Section extensions
    // -----------------------------------------------------

    private static void GenerateSectionExtensions(
        Section section,
        int sectionIndex,
        float minimumDimension,
        List<LandformSkeletonBranch> branches,
        Random random)
    {
        int extensionCount = random.Next(2, 5);

        float directionX = MathF.Cos(section.Angle);
        float directionY = MathF.Sin(section.Angle);

        for (int i = 0; i < extensionCount; i++)
        {
            float angle = RandomRange(
                random,
                0f,
                MathF.Tau);

            float dx = MathF.Cos(angle);
            float dy = MathF.Sin(angle);

            float t = RandomRange(random, -0.65f, 0.65f);

            SKPoint start = new(
                section.Center.X +
                    directionX * section.MajorRadius * t,
                section.Center.Y +
                    directionY * section.MajorRadius * t);

            float startWidth = section.MinorRadius *
                RandomRange(random, 0.30f, 0.48f);

            float endWidth = startWidth *
                RandomRange(random, 0.12f, 0.30f);

            float bulge = startWidth * 0.25f;

            // Branch length is relative to the reference scale,
            // not the distance to a rectangular boundary.
            float branchLength = minimumDimension *
                RandomRange(random, 0.12f, 0.30f);

            SKPoint end = new(
                start.X + dx * branchLength,
                start.Y + dy * branchLength);

            float curve = RandomRange(
                random,
                -0.22f,
                0.22f) * branchLength;

            float branchNormalX = -dy;
            float branchNormalY = dx;

            SKPoint control1 = new(
                start.X + dx * branchLength * 0.35f +
                    branchNormalX * curve,
                start.Y + dy * branchLength * 0.35f +
                    branchNormalY * curve);

            SKPoint control2 = new(
                end.X - dx * branchLength * 0.30f +
                    branchNormalX * curve * 0.5f,
                end.Y - dy * branchLength * 0.30f +
                    branchNormalY * curve * 0.5f);

            List<LandformSkeletonPoint> points =
                SampleBezier(
                    start,
                    control1,
                    control2,
                    end,
                    startWidth,
                    endWidth,
                    bulge,
                    BranchSampleCount);

            branches.Add(new LandformSkeletonBranch(
                sectionIndex,
                points));
        }
    }

    // -----------------------------------------------------
    // Bézier sampling
    // -----------------------------------------------------

    private static List<LandformSkeletonPoint> SampleBezier(
        SKPoint p0,
        SKPoint p1,
        SKPoint p2,
        SKPoint p3,
        float startWidth,
        float endWidth,
        float bulge,
        int sampleCount)
    {
        var result = new List<LandformSkeletonPoint>(
            sampleCount + 1);

        for (int i = 0; i <= sampleCount; i++)
        {
            float t = i / (float)sampleCount;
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
    // Utilities
    // -----------------------------------------------------

    private static float RandomRange(
        Random random,
        float minimum,
        float maximum)
    {
        return minimum +
            random.NextSingle() * (maximum - minimum);
    }

    private static float Distance(
        SKPoint first,
        SKPoint second)
    {
        float dx = second.X - first.X;
        float dy = second.Y - first.Y;

        return MathF.Sqrt(dx * dx + dy * dy);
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

    private sealed record Section(
        SKPoint Center,
        float Angle,
        float MajorRadius,
        float MinorRadius);
}
