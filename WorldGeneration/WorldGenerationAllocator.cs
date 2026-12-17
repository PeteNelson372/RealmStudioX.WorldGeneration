namespace RealmStudioX.WorldGeneration.WorldGeneration;

using RealmStudioShapeRenderingLib;
using SkiaSharp;
using System.Diagnostics;

/// <summary>
/// Creates a rectangle-first layout for world landforms. Rectangles are
/// allocated within the usable map area before any landform geometry is made.
/// </summary>
public static class WorldGenerationAllocator
{
    private const float MapEdgeMargin = 20f;

    public static List<WorldFeatureRectangle> CreateWorldLayout(
        SKRect mapBounds,
        WorldGenerationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        ValidateBounds(mapBounds);

        int seed = settings.Seed ?? Random.Shared.Next();
        Random random = new(seed);

        float mapArea = mapBounds.Width * mapBounds.Height;
        float targetLandAreaPercentage = (1f - settings.OceanCoverage / 100f);

        List<WorldFeatureRectangle> icecaps =
            CreateIcecapRectangles(mapBounds, settings, random);

        SKRect remainingMapRect = new(
            mapBounds.Left + MapEdgeMargin,
            mapBounds.Top + MapEdgeMargin,
            mapBounds.Right - MapEdgeMargin,
            mapBounds.Bottom - MapEdgeMargin);

        if (settings.GenerateNorthPolarIcecap)
        {
            WorldFeatureRectangle northernIcecap = icecaps
                .First(f => f.Type == WorldFeatureType.NorthernIcecap);

            remainingMapRect.Top = Math.Max(remainingMapRect.Top, northernIcecap.Bounds.Bottom);
        }

        if (settings.GenerateSouthPolarIcecap)
        {
            WorldFeatureRectangle southernIcecap = icecaps
                .First(f => f.Type == WorldFeatureType.SouthernIcecap);

            remainingMapRect.Bottom = Math.Min(remainingMapRect.Bottom, southernIcecap.Bounds.Top);
        }

        float targetLandArea = remainingMapRect.Width * remainingMapRect.Height * targetLandAreaPercentage;

        int numContinents = GetContinentCount(settings.ContinentDensity, random);
        int numIslands = GetIslandCount(settings.IslandDensity, random);

        float continentAreaPercentage = targetLandAreaPercentage / numContinents;
        float continentArea = targetLandArea * 0.9f;

        float continentWidth = remainingMapRect.Width * continentAreaPercentage;
        float continentHeight = remainingMapRect.Height * continentAreaPercentage;

        int attempts = 0;
        int maxAttempts = 10;

        List<WorldFeatureRectangle> continentRectangles = [];
        float calculatedContinentArea = 0;

        do
        {
            attempts++;
            continentRectangles = LayoutContinents(
                remainingMapRect,
                numContinents,
                continentWidth,
                continentHeight,
                continentArea,
                random);

            calculatedContinentArea = continentRectangles.Sum(r => r.Bounds.Width * r.Bounds.Height);
        }
        while (calculatedContinentArea < continentArea && attempts < maxAttempts);

        float islandAreaPercentage = targetLandAreaPercentage / numIslands;
        float islandArea = mapArea * islandAreaPercentage;

        float islandWidth = remainingMapRect.Width * islandAreaPercentage * 1.5f;
        float islandHeight = remainingMapRect.Height * islandAreaPercentage * 1.5f;

        attempts = 0;
        maxAttempts = 10;
        
        List<WorldFeatureRectangle> islandRectangles = [];
        
        do
        {
            attempts++;
            islandRectangles = LayoutIslands(
                continentRectangles,
                remainingMapRect,
                numIslands,
                islandWidth,
                islandHeight,
                random);
        }
        while (islandRectangles.Count < numIslands && attempts < maxAttempts);

        if (continentRectangles.Count + islandRectangles.Count == 0)
        {
            throw new InvalidOperationException(
                "Failed to allocate any landform rectangles.");
        }

        List<WorldFeatureRectangle> allRectangles = [.. continentRectangles, .. islandRectangles, .. icecaps];

        float totalArea = allRectangles.Sum(r => r.Bounds.Width * r.Bounds.Height);

        if (totalArea < (mapArea * targetLandAreaPercentage * 0.8f))
        {
            Debug.WriteLine(
                "Allocated landform rectangles cover less than 80% of the target land area.");
        }

        foreach (WorldFeatureRectangle feature in allRectangles)
        {
            feature.Seed = random.Next();
        }

        return allRectangles;
    }


    private static List<WorldFeatureRectangle> LayoutContinents(
        SKRect remainingMapRect,
        int numContinents,
        float continentWidth,
        float continentHeight,
        float continentArea,
        Random random)
    {
        const int maxAttempts = 30;
        const float sizeIncrease = 1.025f;

        List<SKRect> bestRects = [];
        float bestArea = 0f;

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            List<SKRect> candidateRects = SubdivideMapRect(
                [],
                remainingMapRect,
                numContinents,
                continentWidth,
                continentHeight,
                random);

            float candidateArea = candidateRects.Sum(r => r.Width * r.Height);

            //Debug.WriteLine($"**** Attempt {attempt + 1}: {candidateArea:N0}, target: {continentArea:N0}");

            // Retain the best layout, even if this attempt is worse.
            if (candidateArea > bestArea)
            {
                bestArea = candidateArea;
                bestRects = candidateRects;
            }

            // Target reached.
            if (candidateArea >= continentArea)
                break;

            // Increase both dimensions while preserving aspect ratio.
            continentWidth *= sizeIncrease;
            continentHeight *= sizeIncrease;

            // Stop if the requested rectangles have become impractically large.
            if (continentWidth > remainingMapRect.Width ||
                continentHeight > remainingMapRect.Height)
            {
                break;
            }
        }

        //Debug.WriteLine($"**** Best continent area: {bestArea:N0}, target: {continentArea:N0}");

        List<WorldFeatureRectangle> continentRectangles = [];

        foreach (SKRect rect in bestRects)
        {
            continentRectangles.Add(new WorldFeatureRectangle
            {
                Type = WorldFeatureType.Continent,
                Bounds = rect
            });
        }

        return continentRectangles;
    }


    private static List<WorldFeatureRectangle> LayoutIslands(List<WorldFeatureRectangle> continentRectangles, SKRect remainingMapRect, int numIslands, float islandWidth, float islandHeight, Random random)
    {
        List<WorldFeatureRectangle> islandRectangles = [];

        // Implementation for laying out islands
        List<SKRect> islandRects = SubdivideMapRect(
            [.. continentRectangles.Select(r => r.Bounds)],
            remainingMapRect,
            numIslands,
            islandWidth,
            islandHeight,
            random);

        int tries = 0;
        while (islandRects.Count < numIslands && tries < 20)
        {
            tries++;
            islandWidth = Math.Max(50, islandWidth * 0.98f);
            islandHeight = Math.Max(50, islandHeight * 0.98f);

            islandRects = SubdivideMapRect(
                        [.. continentRectangles.Select(r => r.Bounds)],
                        remainingMapRect,
                        numIslands,
                        islandWidth,
                        islandHeight,
                        random);
        }

        foreach (SKRect rect in islandRects)
        {
            int randInt = random.Next(0, 100);

            WorldFeatureType islandType = randInt switch
            {
                < 20 => WorldFeatureType.Atoll,
                < 60 => WorldFeatureType.Archipelago,
                _ => WorldFeatureType.Island
            };

            WorldFeatureRectangle island = new()
            {
                Type = islandType,
                Bounds = rect
            };

            islandRectangles.Add(island);
        }

        return islandRectangles;
    }

    internal static List<SKRect> SubdivideMapRect(
        List<SKRect> existingRects,
        SKRect mapRect,
        int numDivisions,
        float rectWidth,
        float rectHeight,
        Random random)
    {
        List<SKRect> rects = [];

        if (numDivisions <= 0 ||
            rectWidth <= 0 ||
            rectHeight <= 0 ||
            mapRect.Width <= 0 ||
            mapRect.Height <= 0)
        {
            return rects;
        }

        const int maxLocationAttempts = 100;
        const int maxDimensionAttempts = 20;
        const float placementMargin = 10f;
        const float minimumAspectRatio = 0.5f;
        const float maximumAspectRatio = 2.0f;

        float targetArea = rectWidth * rectHeight;

        List<SKRect> occupiedRects = [.. existingRects];

        for (int i = 0; i < numDivisions; i++)
        {
            bool placed = false;

            for (int dimensionAttempt = 0;
                 dimensionAttempt < maxDimensionAttempts && !placed;
                 dimensionAttempt++)
            {
                // Generate a random aspect ratio.
                float aspectRatio = minimumAspectRatio +
                    (float)random.NextDouble() *
                    (maximumAspectRatio - minimumAspectRatio);

                // Preserve the requested rectangle area.
                float width = MathF.Sqrt(targetArea * aspectRatio);
                float height = targetArea / width;

                // Ensure the rectangle can fit inside the map.
                if (width > mapRect.Width || height > mapRect.Height)
                    continue;

                for (int locationAttempt = 0;
                     locationAttempt < maxLocationAttempts;
                     locationAttempt++)
                {
                    // Generate a random top-left corner.
                    float left = mapRect.Left +
                        (float)random.NextDouble() * (mapRect.Width - width);

                    float top = mapRect.Top +
                        (float)random.NextDouble() * (mapRect.Height - height);

                    SKRect candidate = new(
                        left,
                        top,
                        left + width,
                        top + height);

                    // Check against existing and newly placed rectangles.
                    bool intersects = occupiedRects.Any(r =>
                        candidate.Left < r.Right + placementMargin &&
                        candidate.Right > r.Left - placementMargin &&
                        candidate.Top < r.Bottom + placementMargin &&
                        candidate.Bottom > r.Top - placementMargin);

                    if (intersects)
                        continue;

                    rects.Add(candidate);
                    occupiedRects.Add(candidate);

                    placed = true;
                    break;
                }
            }

            // If a rectangle cannot be placed, return the partial layout.
            if (!placed)
                break;
        }

        return rects;
    }

    private static List<WorldFeatureRectangle> CreateIcecapRectangles(
        SKRect mapBounds,
        WorldGenerationSettings settings,
        Random random)
    {
        List<WorldFeatureRectangle> icecaps = [];

        float minWidth = mapBounds.Width * 0.65f;
        float maxWidth = mapBounds.Width * 0.95f;

        float minHeight = mapBounds.Height * 0.10f;
        float maxHeight = mapBounds.Height * 0.25f;

        if (settings.GenerateNorthPolarIcecap)
        {
            float width = GetBiasedRandom(random, minWidth, maxWidth);
            float height = minHeight +
                (float)random.NextDouble() * (maxHeight - minHeight);

            SKRect bounds = new(
                mapBounds.MidX - width / 2f,
                mapBounds.Top,
                mapBounds.MidX + width / 2f,
                mapBounds.Top + height);

            icecaps.Add(new WorldFeatureRectangle
            {
                Type = WorldFeatureType.NorthernIcecap,
                Bounds = bounds
            });
        }

        if (settings.GenerateSouthPolarIcecap)
        {
            float width = GetBiasedRandom(random, minWidth, maxWidth);
            float height = minHeight +
                (float)random.NextDouble() * (maxHeight - minHeight);

            SKRect bounds = new(
                mapBounds.MidX - width / 2f,
                mapBounds.Bottom - height,
                mapBounds.MidX + width / 2f,
                mapBounds.Bottom);

            icecaps.Add(new WorldFeatureRectangle
            {
                Type = WorldFeatureType.SouthernIcecap,
                Bounds = bounds
            });
        }

        return icecaps;
    }

    private static float GetBiasedRandom(
        Random random,
        float minimum,
        float maximum)
    {
        float t = (float)random.NextDouble();

        // Bias toward the upper end.
        t = 1f - (1f - t) * (1f - t);

        return minimum + t * (maximum - minimum);
    }


    private static int GetContinentCount(
        LandformDensity density,
        Random random)
    {
        return density switch
        {
            LandformDensity.Sparse => random.Next(1, 3),
            LandformDensity.Moderate => random.Next(2, 5),
            LandformDensity.Dense => random.Next(4, 8),
            _ => throw new ArgumentOutOfRangeException(nameof(density))
        };
    }

    private static int GetIslandCount(
        LandformDensity density,
        Random random)
    {
        return density switch
        {
            LandformDensity.Sparse => random.Next(2, 5),
            LandformDensity.Moderate => random.Next(4, 8),
            LandformDensity.Dense => random.Next(7, 13),
            _ => throw new ArgumentOutOfRangeException(nameof(density))
        };
    }

    // =====================================================
    // Validation and utilities
    // =====================================================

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
                "Map bounds must have positive, finite dimensions.",
                nameof(bounds));
        }
    }
}
