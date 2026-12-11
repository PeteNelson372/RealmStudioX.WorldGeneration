namespace RealmStudioX.WorldGeneration.WorldGeneration;

using RealmStudioShapeRenderingLib;
using RealmStudioX.WorldGeneration.LandformGeneration;
using SkiaSharp;

public static class WorldRegionLayoutGenerator
{
    private const int MaximumPlacementAttempts = 500;

    private const float MapInsetFraction = 0.04f;

    // Icecap dimensions.
    private const float MinimumIcecapWidth = 0.45f;
    private const float MaximumIcecapWidth = 0.90f;
    private const float MinimumIcecapHeight = 0.12f;
    private const float MaximumIcecapHeight = 0.22f;

    // Minimum continent-to-continent separation.
    private const float ContinentSeparationFraction = 0.025f;

    public static WorldRegionLayout Generate(
        SKRect mapBounds,
        WorldGenerationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        ValidateBounds(mapBounds);

        int seed = settings.Seed ?? Random.Shared.Next();
        var random = new Random(seed);

        var regions = new List<WorldRegion>();

        // -----------------------------------------------------
        // 1. Reserve polar icecap regions.
        // -----------------------------------------------------

        AddIcecapRegions(
            mapBounds,
            settings,
            random,
            regions);

        // Determine the available area between the icecaps,
        // while retaining a margin around the map edges.
        SKRect usableBounds = GetInteriorBounds(
            mapBounds,
            regions);

        usableBounds = Inset(
            usableBounds,
            mapBounds.Width * MapInsetFraction,
            mapBounds.Height * MapInsetFraction);

        if (usableBounds.Width <= 0f ||
            usableBounds.Height <= 0f)
        {
            return new WorldRegionLayout(regions, seed);
        }

        // -----------------------------------------------------
        // 2. Generate continent regions.
        // -----------------------------------------------------

        int continentCount = GetContinentCount(
            settings.ContinentDensity,
            random);

        float continentGap =
            Math.Min(usableBounds.Width, usableBounds.Height) *
            ContinentSeparationFraction;

        PlaceRegions(
            usableBounds,
            continentCount,
            WorldRegionType.Continent,
            continentGap,
            random,
            regions);

        // -----------------------------------------------------
        // 3. Generate smaller island regions.
        // -----------------------------------------------------

        int islandCount = GetIslandRegionCount(
            settings.IslandDensity,
            random);

        PlaceRegions(
            usableBounds,
            islandCount,
            WorldRegionType.Island,
            0f,
            random,
            regions);

        return new WorldRegionLayout(regions, seed);
    }

    // =========================================================
    // Icecaps
    // =========================================================

    private static void AddIcecapRegions(
        SKRect mapBounds,
        WorldGenerationSettings settings,
        Random random,
        List<WorldRegion> regions)
    {
        if (settings.GenerateNorthPolarIcecap)
        {
            LandformGenerationArea area = CreateIcecapArea(
                mapBounds,
                true,
                random);

            regions.Add(new WorldRegion(
                WorldRegionType.NorthernIcecap,
                area));
        }

        if (settings.GenerateSouthPolarIcecap)
        {
            LandformGenerationArea area = CreateIcecapArea(
                mapBounds,
                false,
                random);

            regions.Add(new WorldRegion(
                WorldRegionType.SouthernIcecap,
                area));
        }
    }

    private static LandformGenerationArea CreateIcecapArea(
        SKRect mapBounds,
        bool northern,
        Random random)
    {
        float width = mapBounds.Width *
            RandomRange(
                random,
                MinimumIcecapWidth,
                MaximumIcecapWidth);

        float height = mapBounds.Height *
            RandomRange(
                random,
                MinimumIcecapHeight,
                MaximumIcecapHeight);

        float centerY = northern
            ? mapBounds.Top + height / 2f
            : mapBounds.Bottom - height / 2f;

        return new LandformGenerationArea(
            new SKPoint(mapBounds.MidX, centerY),
            width,
            height,
            0f);
    }

    private static SKRect GetInteriorBounds(
        SKRect mapBounds,
        List<WorldRegion> regions)
    {
        float top = mapBounds.Top;
        float bottom = mapBounds.Bottom;

        foreach (WorldRegion region in regions)
        {
            if (region.Type == WorldRegionType.NorthernIcecap)
            {
                top = Math.Max(
                    top,
                    region.Area.Center.Y + region.Area.Height / 2f);
            }

            if (region.Type == WorldRegionType.SouthernIcecap)
            {
                bottom = Math.Min(
                    bottom,
                    region.Area.Center.Y - region.Area.Height / 2f);
            }
        }

        return new SKRect(
            mapBounds.Left,
            top,
            mapBounds.Right,
            bottom);
    }

    // =========================================================
    // Region counts
    // =========================================================

    private static int GetContinentCount(
        LandformDensity density,
        Random random)
    {
        return density switch
        {
            LandformDensity.Sparse => random.Next(1, 3),
            LandformDensity.Moderate => random.Next(2, 5),
            LandformDensity.Dense => random.Next(4, 8),

            _ => throw new ArgumentOutOfRangeException(
                nameof(density))
        };
    }

    private static int GetIslandRegionCount(
        LandformDensity density,
        Random random)
    {
        return density switch
        {
            LandformDensity.Sparse => random.Next(2, 5),
            LandformDensity.Moderate => random.Next(4, 8),
            LandformDensity.Dense => random.Next(7, 13),

            _ => throw new ArgumentOutOfRangeException(
                nameof(density))
        };
    }

    // =========================================================
    // Region placement
    // =========================================================

    private static void PlaceRegions(
        SKRect availableBounds,
        int count,
        WorldRegionType type,
        float separation,
        Random random,
        List<WorldRegion> regions)
    {
        for (int i = 0; i < count; i++)
        {
            bool placed = false;

            for (int attempt = 0;
                 attempt < MaximumPlacementAttempts;
                 attempt++)
            {
                LandformGenerationArea candidate = type switch
                {
                    WorldRegionType.Continent =>
                        CreateContinentArea(
                            availableBounds,
                            random),

                    WorldRegionType.Island =>
                        CreateIslandArea(
                            availableBounds,
                            random),

                    _ => throw new ArgumentOutOfRangeException(
                        nameof(type))
                };

                if (!candidate.IsInside(availableBounds))
                    continue;

                if (OverlapsExisting(
                    candidate,
                    regions,
                    separation,
                    type))
                {
                    continue;
                }

                regions.Add(new WorldRegion(type, candidate));
                placed = true;
                break;
            }

            // Never force an overlapping placement.
            if (!placed)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"Could not place requested {type} region {i + 1}.");
            }
        }
    }

    private static LandformGenerationArea CreateContinentArea(
        SKRect bounds,
        Random random)
    {
        float width = bounds.Width *
            RandomRange(random, 0.25f, 0.48f);

        float height = bounds.Height *
            RandomRange(random, 0.30f, 0.58f);

        // Occasionally create a more elongated region.
        if (random.NextDouble() < 0.35)
        {
            if (random.NextDouble() < 0.5)
                width *= 1.20f;
            else
                height *= 1.20f;
        }

        width = Math.Min(width, bounds.Width);
        height = Math.Min(height, bounds.Height);

        return CreateRandomArea(
            bounds,
            width,
            height,
            random);
    }

    private static LandformGenerationArea CreateIslandArea(
        SKRect bounds,
        Random random)
    {
        float width = bounds.Width *
            RandomRange(random, 0.10f, 0.22f);

        float height = bounds.Height *
            RandomRange(random, 0.12f, 0.24f);

        width = Math.Min(width, bounds.Width);
        height = Math.Min(height, bounds.Height);

        return CreateRandomArea(
            bounds,
            width,
            height,
            random);
    }

    // =========================================================
    // Overlap and geometry helpers
    // =========================================================

    private static bool OverlapsExisting(
        LandformGenerationArea candidate,
        List<WorldRegion> regions,
        float separation,
        WorldRegionType candidateType)
    {
        // Islands are allowed to touch other regions, but not overlap.
        // Continents use the configured separation.
        float requiredSeparation =
            candidateType == WorldRegionType.Continent
                ? separation
                : 0f;

        foreach (WorldRegion region in regions)
        {
            if (candidate.Intersects(
                region.Area,
                requiredSeparation))
            {
                return true;
            }
        }

        return false;
    }

    private static LandformGenerationArea CreateRandomArea(
        SKRect bounds,
        float width,
        float height,
        Random random)
    {
        width = Math.Clamp(width, 1f, bounds.Width);
        height = Math.Clamp(height, 1f, bounds.Height);

        float rotation = RandomRange(
            random,
            0f,
            MathF.PI);

        // Calculate the axis-aligned half-extents of the rotated
        // rectangle so its center can be sampled within valid limits.
        float cos = MathF.Abs(MathF.Cos(rotation));
        float sin = MathF.Abs(MathF.Sin(rotation));

        float halfWidth =
            (width * cos + height * sin) / 2f;

        float halfHeight =
            (width * sin + height * cos) / 2f;

        // If the chosen rotation cannot fit, retain the dimensions
        // but use an unrotated area.
        if (halfWidth * 2f > bounds.Width ||
            halfHeight * 2f > bounds.Height)
        {
            rotation = 0f;
            halfWidth = width / 2f;
            halfHeight = height / 2f;
        }

        float centerX = RandomRange(
            random,
            bounds.Left + halfWidth,
            bounds.Right - halfWidth);

        float centerY = RandomRange(
            random,
            bounds.Top + halfHeight,
            bounds.Bottom - halfHeight);

        return new LandformGenerationArea(
            new SKPoint(centerX, centerY),
            width,
            height,
            rotation);
    }

    private static SKRect Inset(
        SKRect bounds,
        float horizontal,
        float vertical)
    {
        return new SKRect(
            bounds.Left + horizontal,
            bounds.Top + vertical,
            bounds.Right - horizontal,
            bounds.Bottom - vertical);
    }

    private static float RandomRange(
        Random random,
        float minimum,
        float maximum)
    {
        return minimum +
            random.NextSingle() * (maximum - minimum);
    }

    // =========================================================
    // Validation
    // =========================================================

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
                "Map bounds must have finite, positive dimensions.",
                nameof(bounds));
        }
    }
}