
namespace RealmStudioX.WorldGeneration.LandformGeneration.AtollGeneration;

using SkiaSharp;
using RealmStudioX.WorldGeneration.LandformGeneration;
using RealmStudioX.WorldGeneration.LandformGeneration.IslandGeneration;

public static class AtollGenerator
{
    private const int MinimumIslandCount = 6;
    private const int MaximumIslandCount = 12;

    private const int MinimumMajorGaps = 1;
    private const int MaximumMajorGaps = 3;

    private const int PlacementAttempts = 24;

    private const float SelectionInsetFraction = 0.04f;
    private const float RingRadiusFraction = 0.27f;
    private const float SpacingFraction = 0.015f;

    public static LandformGroupGenerationResult Generate(
        SKRect selectionBounds,
        LandformGenerationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateBounds(selectionBounds);

        int seed = options.Seed ?? Random.Shared.Next();
        var random = new Random(seed);

        float minorDimension = Math.Min(
            selectionBounds.Width,
            selectionBounds.Height);

        SKRect usableBounds = Inset(
            selectionBounds,
            minorDimension * SelectionInsetFraction);

        // The lagoon and island ring are centered approximately within
        // the selection, with a little random displacement.
        float centerX = usableBounds.MidX +
            RandomRange(random, -usableBounds.Width * 0.04f,
                                   usableBounds.Width * 0.04f);

        float centerY = usableBounds.MidY +
            RandomRange(random, -usableBounds.Height * 0.04f,
                                   usableBounds.Height * 0.04f);

        float radiusX = usableBounds.Width * RingRadiusFraction;
        float radiusY = usableBounds.Height * RingRadiusFraction;

        int islandCount = random.Next(
            MinimumIslandCount,
            MaximumIslandCount + 1);

        float[] angles = CreateIslandAngles(islandCount, random);
        float[] sizeFactors = CreateIslandSizeFactors(islandCount, random);

        var results = new List<LandformGenerationResult>(islandCount);
        var acceptedBounds = new List<SKRect>(islandCount);

        try
        {
            for (int i = 0; i < islandCount; i++)
            {
                LandformGenerationResult? result = TryGenerateIsland(
                    usableBounds,
                    centerX,
                    centerY,
                    radiusX,
                    radiusY,
                    angles[i],
                    sizeFactors[i],
                    acceptedBounds,
                    random);

                // If a separated position cannot be found, allow
                // overlap and make another attempt at a smaller size.
                result ??= TryGenerateIsland(
                    usableBounds,
                    centerX,
                    centerY,
                    radiusX,
                    radiusY,
                    angles[i],
                    sizeFactors[i] * 0.80f,
                    acceptedBounds: null,
                    random);

                if (result is null)
                {
                    throw new InvalidOperationException(
                        "Unable to generate an atoll island within the " +
                        "selected area. Try selecting a larger area.");
                }

                results.Add(result);
                acceptedBounds.Add(result.Geometry.Bounds);
            }

            return new LandformGroupGenerationResult(results, seed);
        }
        catch
        {
            foreach (LandformGenerationResult result in results)
                result.Dispose();

            throw;
        }
    }

    public static LandformGroupGenerationResult Generate(
        LandformGenerationArea area,
        LandformGenerationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        using LandformGroupGenerationResult localGroup =
            Generate(
                area.LocalBounds,
                options);

        var transformedResults =
            new List<LandformGenerationResult>(localGroup.Landforms.Count);

        try
        {
            foreach (LandformGenerationResult result in localGroup.Landforms)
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
                localGroup.Seed);
        }
        catch
        {
            foreach (LandformGenerationResult result in transformedResults)
                result.Dispose();

            throw;
        }
    }

    private static float[] CreateIslandAngles(
        int islandCount,
        Random random)
    {
        // Each island occupies an angular interval. Some intervals
        // are deliberately enlarged to create channels through the ring.
        var intervalWeights = new float[islandCount];
        Array.Fill(intervalWeights, 1.0f);

        int gapCount = random.Next(
            MinimumMajorGaps,
            MaximumMajorGaps + 1);

        var selectedGaps = new HashSet<int>();

        while (selectedGaps.Count < gapCount)
            selectedGaps.Add(random.Next(islandCount));

        foreach (int index in selectedGaps)
        {
            intervalWeights[index] = RandomRange(random, 2.0f, 3.5f);
        }

        float totalWeight = intervalWeights.Sum();
        float anglePerWeight = MathF.Tau / totalWeight;

        var angles = new float[islandCount];

        float currentAngle = RandomRange(
            random,
            0,
            MathF.Tau);

        for (int i = 0; i < islandCount; i++)
        {
            angles[i] = currentAngle;

            currentAngle += intervalWeights[i] * anglePerWeight;
        }

        return angles;
    }

    private static float[] CreateIslandSizeFactors(
        int islandCount,
        Random random)
    {
        var sizes = new List<float>(islandCount)
        {
            RandomRange(random, 0.20f, 0.32f),
            RandomRange(random, 0.16f, 0.25f)
        };

        int mediumCount = random.Next(1, 4);

        for (int i = 0; i < mediumCount && sizes.Count < islandCount; i++)
            sizes.Add(RandomRange(random, 0.15f, 0.20f));

        while (sizes.Count < islandCount)
            sizes.Add(RandomRange(random, 0.10f, 0.14f));

        for (int i = sizes.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (sizes[i], sizes[j]) = (sizes[j], sizes[i]);
        }

        return [.. sizes];
    }

    private static LandformGenerationResult? TryGenerateIsland(
        SKRect usableBounds,
        float centerX,
        float centerY,
        float radiusX,
        float radiusY,
        float baseAngle,
        float sizeFactor,
        List<SKRect>? acceptedBounds,
        Random random)
    {
        float minorDimension = Math.Min(
            usableBounds.Width,
            usableBounds.Height);

        float spacing = minorDimension * SpacingFraction;

        for (int attempt = 0; attempt < PlacementAttempts; attempt++)
        {
            float aspectRatio = RandomRange(random, 0.70f, 1.40f);
            float diameter = minorDimension * sizeFactor;

            float width = diameter * MathF.Sqrt(aspectRatio);
            float height = diameter / MathF.Sqrt(aspectRatio);

            width = Math.Min(width, usableBounds.Width);
            height = Math.Min(height, usableBounds.Height);

            float halfWidth = width * 0.5f;
            float halfHeight = height * 0.5f;

            // Slightly vary the angular position and distance from
            // the lagoon centerline.
            float angle = baseAngle +
                RandomRange(random, -0.12f, 0.12f);

            float radialOffset = RandomRange(
                random,
                -minorDimension * 0.025f,
                minorDimension * 0.025f);

            float islandCenterX =
                centerX + MathF.Cos(angle) * (radiusX + radialOffset);

            float islandCenterY =
                centerY + MathF.Sin(angle) * (radiusY + radialOffset);

            // Keep the entire generation rectangle within the selection.
            islandCenterX = Math.Clamp(
                islandCenterX,
                usableBounds.Left + halfWidth,
                usableBounds.Right - halfWidth);

            islandCenterY = Math.Clamp(
                islandCenterY,
                usableBounds.Top + halfHeight,
                usableBounds.Bottom - halfHeight);

            var islandBounds = new SKRect(
                islandCenterX - halfWidth,
                islandCenterY - halfHeight,
                islandCenterX + halfWidth,
                islandCenterY + halfHeight);

            var islandOptions = new LandformGenerationOptions
            {
                Seed = random.Next()
            };

            LandformGenerationResult result;

            try
            {
                result = IslandGeometryGenerator.Generate(
                    islandBounds,
                    islandOptions);
            }
            catch (InvalidOperationException)
            {
                continue;
            }

            SKRect actualBounds = result.Geometry.Bounds;

            if (!Contains(usableBounds, actualBounds))
            {
                result.Dispose();
                continue;
            }

            // Prefer separated islands, but do not require separation.
            if (acceptedBounds is not null &&
                OverlapsExisting(actualBounds, acceptedBounds, spacing))
            {
                result.Dispose();
                continue;
            }

            return result;
        }

        return null;
    }

    private static bool OverlapsExisting(
        SKRect candidate,
        List<SKRect> existingBounds,
        float spacing)
    {
        SKRect expandedCandidate = Expand(candidate, spacing);

        foreach (SKRect existing in existingBounds)
        {
            if (Intersects(expandedCandidate, existing))
                return true;
        }

        return false;
    }

    private static SKRect Expand(SKRect bounds, float amount)
    {
        return new SKRect(
            bounds.Left - amount,
            bounds.Top - amount,
            bounds.Right + amount,
            bounds.Bottom + amount);
    }

    private static bool Intersects(SKRect a, SKRect b)
    {
        return a.Left < b.Right &&
               a.Right > b.Left &&
               a.Top < b.Bottom &&
               a.Bottom > b.Top;
    }

    private static SKRect Inset(SKRect bounds, float amount)
    {
        return new SKRect(
            bounds.Left + amount,
            bounds.Top + amount,
            bounds.Right - amount,
            bounds.Bottom - amount);
    }

    private static bool Contains(SKRect outer, SKRect inner)
    {
        return inner.Left >= outer.Left &&
               inner.Top >= outer.Top &&
               inner.Right <= outer.Right &&
               inner.Bottom <= outer.Bottom;
    }

    private static float RandomRange(
        Random random,
        float minimum,
        float maximum)
    {
        return minimum +
            (float)random.NextDouble() * (maximum - minimum);
    }

    private static void ValidateBounds(SKRect bounds)
    {
        if (!float.IsFinite(bounds.Left) ||
            !float.IsFinite(bounds.Top) ||
            !float.IsFinite(bounds.Right) ||
            !float.IsFinite(bounds.Bottom) ||
            bounds.Width <= 0 ||
            bounds.Height <= 0 ||
            Math.Min(bounds.Width, bounds.Height) < 50)
        {
            throw new ArgumentException(
                "The selection area must have finite, positive dimensions " +
                "and a minimum dimension of at least 50.",
                nameof(bounds));
        }
    }
}
