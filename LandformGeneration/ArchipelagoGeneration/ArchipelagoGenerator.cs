
namespace RealmStudioX.WorldGeneration.LandformGeneration.ArchipelagoGeneration;

using SkiaSharp;
using RealmStudioX.WorldGeneration.LandformGeneration;
using RealmStudioX.WorldGeneration.LandformGeneration.IslandGeneration;

public static class ArchipelagoGenerator
{
    private const int MinimumIslandCount = 5;
    private const int MaximumIslandCount = 9;

    private const int MinimumClusterCount = 2;
    private const int MaximumClusterCount = 3;

    private const int PreferredPlacementAttempts = 24;
    private const float SpacingFraction = 0.035f;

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
            minorDimension * 0.04f);

        int islandCount = random.Next(
            MinimumIslandCount,
            MaximumIslandCount + 1);

        int clusterCount = Math.Min(
            random.Next(MinimumClusterCount, MaximumClusterCount + 1),
            islandCount);

        List<SKPoint> clusterCenters =
            CreateClusterCenters(usableBounds, clusterCount, random);

        int[] islandsPerCluster =
            DistributeIslandCounts(islandCount, clusterCount, random);

        float[] islandSizeFactors =
            CreateIslandSizeFactors(islandCount, random);

        int generatedIslandCount = 0;

        var results = new List<LandformGenerationResult>(islandCount);
        var acceptedBounds = new List<SKRect>(islandCount);

        try
        {
            for (int clusterIndex = 0;
                 clusterIndex < clusterCount;
                 clusterIndex++)
            {
                SKPoint clusterCenter = clusterCenters[clusterIndex];
                int count = islandsPerCluster[clusterIndex];

                for (int islandIndex = 0; islandIndex < count; islandIndex++)
                {
                    float sizeFactor =
                        islandSizeFactors[generatedIslandCount++];

                    LandformGenerationResult? result = TryGenerateIsland(
                        usableBounds,
                        clusterCenter,
                        sizeFactor,
                        acceptedBounds,
                        random);

                    if (result is null)
                    {
                        // If a separated placement cannot be found,
                        // allow overlap and try a slightly smaller island.
                        result = TryGenerateIsland(
                            usableBounds,
                            clusterCenter,
                            sizeFactor * 0.85f,
                            acceptedBounds: null,
                            random);
                    }

                    if (result is null)
                    {
                        throw new InvalidOperationException(
                            "Unable to generate an island within the selected area. " +
                            "Try selecting a larger area.");
                    }

                    results.Add(result);
                    acceptedBounds.Add(result.Geometry.Bounds);
                }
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

    private static float[] CreateIslandSizeFactors(
        int islandCount,
        Random random)
    {
        var sizes = new List<float>(islandCount);

        // One dominant island.
        sizes.Add(RandomRange(random, 0.42f, 0.50f));

        // A substantial, but noticeably smaller, second island.
        sizes.Add(RandomRange(random, 0.28f, 0.38f));

        // One or two medium-sized islands.
        int mediumCount = random.Next(1, 3);

        for (int i = 0; i < mediumCount && sizes.Count < islandCount; i++)
        {
            sizes.Add(RandomRange(random, 0.18f, 0.27f));
        }

        // Smaller islands, with a chance of very small ones.
        while (sizes.Count < islandCount)
        {
            double category = random.NextDouble();

            float size = category switch
            {
                < 0.25 => RandomRange(random, 0.05f, 0.09f),
                < 0.65 => RandomRange(random, 0.09f, 0.15f),
                _ => RandomRange(random, 0.14f, 0.20f)
            };

            sizes.Add(size);
        }

        // Shuffle so that size isn't tied to cluster or generation order.
        for (int i = sizes.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (sizes[i], sizes[j]) = (sizes[j], sizes[i]);
        }

        return [.. sizes];
    }

    private static LandformGenerationResult? TryGenerateIsland(
        SKRect usableBounds,
        SKPoint clusterCenter,
        float sizeFactor,
        List<SKRect>? acceptedBounds,
        Random random)
    {
        float minorDimension = Math.Min(
            usableBounds.Width,
            usableBounds.Height);

        float spacing = minorDimension * SpacingFraction;

        for (int attempt = 0;
             attempt < PreferredPlacementAttempts;
             attempt++)
        {
            float aspectRatio = RandomRange(random, 0.70f, 1.40f);
            float diameter = minorDimension * sizeFactor;

            float width = Math.Min(
                diameter * MathF.Sqrt(aspectRatio),
                usableBounds.Width);

            float height = Math.Min(
                diameter / MathF.Sqrt(aspectRatio),
                usableBounds.Height);

            float halfWidth = width * 0.5f;
            float halfHeight = height * 0.5f;

            // Use a broad placement radius to avoid tightly packed islands.
            float spread = minorDimension * RandomRange(random, 0.18f, 0.42f);

            float candidateX = clusterCenter.X +
                RandomRange(random, -spread, spread);

            float candidateY = clusterCenter.Y +
                RandomRange(random, -spread, spread);

            // Clamp the center to keep the generation rectangle inside
            // the usable selection bounds.
            float centerX = Math.Clamp(
                candidateX,
                usableBounds.Left + halfWidth,
                usableBounds.Right - halfWidth);

            float centerY = Math.Clamp(
                candidateY,
                usableBounds.Top + halfHeight,
                usableBounds.Bottom - halfHeight);

            var islandBounds = new SKRect(
                centerX - halfWidth,
                centerY - halfHeight,
                centerX + halfWidth,
                centerY + halfHeight);

            int islandSeed = random.Next();

            var islandOptions = new LandformGenerationOptions
            {
                Seed = islandSeed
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
                // The island generator may fail to find a suitable
                // skeleton within its own retry limit. Try again.
                continue;
            }

            SKRect actualBounds = result.Geometry.Bounds;

            if (!Contains(usableBounds, actualBounds))
            {
                result.Dispose();
                continue;
            }

            // A null acceptedBounds list means overlap is permitted.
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

    private static List<SKPoint> CreateClusterCenters(
        SKRect bounds,
        int clusterCount,
        Random random)
    {
        var centers = new List<SKPoint>(clusterCount);

        for (int i = 0; i < clusterCount; i++)
        {
            float x = RandomRange(
                random,
                bounds.Left + bounds.Width * 0.20f,
                bounds.Right - bounds.Width * 0.20f);

            float y = RandomRange(
                random,
                bounds.Top + bounds.Height * 0.20f,
                bounds.Bottom - bounds.Height * 0.20f);

            centers.Add(new SKPoint(x, y));
        }

        return centers;
    }

    private static int[] DistributeIslandCounts(
        int islandCount,
        int clusterCount,
        Random random)
    {
        var counts = new int[clusterCount];
        Array.Fill(counts, 1);

        for (int i = clusterCount; i < islandCount; i++)
            counts[random.Next(clusterCount)]++;

        return counts;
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
