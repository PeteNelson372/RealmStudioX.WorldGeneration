
namespace RealmStudioX.WorldGeneration.WorldGeneration;

using RealmStudioShapeRenderingLib;
using RealmStudioX.WorldGeneration.LandformGeneration;
using RealmStudioX.WorldGeneration.LandformGeneration.ArchipelagoGeneration;
using RealmStudioX.WorldGeneration.LandformGeneration.AtollGeneration;
using RealmStudioX.WorldGeneration.LandformGeneration.ContinentGeneration;
using RealmStudioX.WorldGeneration.LandformGeneration.IcecapGeneration;
using RealmStudioX.WorldGeneration.LandformGeneration.IslandGeneration;
using SkiaSharp;
using System.Diagnostics;
using System.Threading;

public static class WorldGenerator
{
    /// <summary>
    /// Generates a world using the supplied settings.
    /// This overload preserves compatibility with existing callers.
    /// </summary>
    public static WorldGenerationResult Generate(
        SKRect mapBounds,
        WorldGenerationSettings settings)
    {
        return Generate(
            mapBounds,
            settings,
            progress: null,
            cancellationToken: CancellationToken.None);
    }

    /// <summary>
    /// Generates a world, reporting progress and supporting cancellation.
    /// </summary>
    public static WorldGenerationResult Generate(
        SKRect mapBounds,
        WorldGenerationSettings settings,
        IProgress<WorldGenerationProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var reporter = new WorldGenerationProgressReporter(progress);

        cancellationToken.ThrowIfCancellationRequested();

        reporter.Report(
            WorldGenerationPhase.Preparing,
            "Preparing world generation...",
            0,
            1);

        // CreateWorldLayout is currently synchronous and does not
        // support cancellation internally.
        List<WorldFeatureRectangle> featureRectangles =
            WorldGenerationAllocator.CreateWorldLayout(
                mapBounds,
                settings);

        cancellationToken.ThrowIfCancellationRequested();

        reporter.Report(
            WorldGenerationPhase.WorldLayout,
            "World layout completed.",
            1,
            1);

        var landforms = new List<LandformGenerationResult>();
        int? seed = settings.Seed;

        try
        {
            int totalFeatures = featureRectangles.Count;

            reporter.Report(
                WorldGenerationPhase.LandformGeneration,
                "Generating landforms...",
                0,
                totalFeatures);

            for (int i = 0; i < totalFeatures; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                WorldFeatureRectangle feature = featureRectangles[i];

                string featureName =
                    GetFeatureDisplayName(feature.Type);

                reporter.Report(
                    WorldGenerationPhase.LandformGeneration,
                    $"Generating {featureName} ({i + 1} of {totalFeatures})...",
                    i,
                    totalFeatures,
                    i + 1,
                    totalFeatures);

                var options = new LandformGenerationOptions
                {
                    Seed = feature.Seed
                };

                switch (feature.Type)
                {
                    case WorldFeatureType.Continent:
                        {
                            using LandformGroupGenerationResult group =
                                ContinentGeometryGenerator.Generate(
                                    feature.Bounds,
                                    options,
                                    reporter,
                                    cancellationToken);

                            AddGroup(
                                group,
                                landforms,
                                LandformTerrainType.Continent,
                                LandformTerrainType.CoastalIsland);

                            group.Bounds = feature.Bounds;

                            break;
                        }

                    case WorldFeatureType.Island:
                        {
                            LandformGenerationResult result =
                                IslandGeometryGenerator.Generate(
                                    feature.Bounds,
                                    options);

                            result.TerrainType =
                                LandformTerrainType.Island;

                            landforms.Add(result);

                            break;
                        }

                    case WorldFeatureType.Archipelago:
                        {
                            using LandformGroupGenerationResult group =
                                ArchipelagoGenerator.Generate(
                                    feature.Bounds,
                                    options);

                            AddGroup(
                                group,
                                landforms,
                                LandformTerrainType.ArchipelagoIsland,
                                LandformTerrainType.ArchipelagoIsland);

                            break;
                        }

                    case WorldFeatureType.Atoll:
                        {
                            using LandformGroupGenerationResult group =
                                AtollGenerator.Generate(
                                    feature.Bounds,
                                    options);

                            AddGroup(
                                group,
                                landforms,
                                LandformTerrainType.AtollIsland,
                                LandformTerrainType.AtollIsland);

                            break;
                        }

                    case WorldFeatureType.NorthernIcecap:
                        {
                            using LandformGroupGenerationResult group =
                                IcecapGeometryGenerator.Generate(
                                    feature.Bounds,
                                    options,
                                    IcecapHemisphere.Northern);

                            AddGroup(
                                group,
                                landforms,
                                LandformTerrainType.NorthernIcecap,
                                LandformTerrainType.CoastalIsland);

                            break;
                        }

                    case WorldFeatureType.SouthernIcecap:
                        {
                            using LandformGroupGenerationResult group =
                                IcecapGeometryGenerator.Generate(
                                    feature.Bounds,
                                    options,
                                    IcecapHemisphere.Southern);

                            AddGroup(
                                group,
                                landforms,
                                LandformTerrainType.SouthernIcecap,
                                LandformTerrainType.CoastalIsland);

                            break;
                        }

                    default:
                        throw new ArgumentOutOfRangeException(
                            nameof(feature.Type),
                            feature.Type,
                            "Unsupported world feature type.");
                }

                cancellationToken.ThrowIfCancellationRequested();

                reporter.Report(
                    WorldGenerationPhase.LandformGeneration,
                    $"Completed {featureName}.",
                    i + 1,
                    totalFeatures,
                    i + 1,
                    totalFeatures);
            }

            cancellationToken.ThrowIfCancellationRequested();

            reporter.Report(
                WorldGenerationPhase.Finalization,
                "Calculating land coverage...",
                0,
                1);

            float actualLandCoverage =
                LandAreaEstimator.EstimateCoverage(
                    mapBounds,
                    landforms);

            cancellationToken.ThrowIfCancellationRequested();

            float mapArea =
                mapBounds.Width * mapBounds.Height;

            float targetLandArea =
                mapArea * (1f - settings.OceanCoverage / 100f);

            Debug.WriteLine(
                $"World generation completed. Seed: {seed ?? 0}");

            Debug.WriteLine(
                $"Planned features: {featureRectangles.Count}");

            Debug.WriteLine(
                $"Generated landforms: {landforms.Count}");

            Debug.WriteLine(
                $"Target land coverage: {targetLandArea / mapArea:P1}");

            Debug.WriteLine(
                $"Actual land coverage: {actualLandCoverage:P1}");

            cancellationToken.ThrowIfCancellationRequested();

            reporter.Report(
                WorldGenerationPhase.Finalization,
                "World generation completed.",
                1,
                1);

            return new WorldGenerationResult(
                landforms,
                featureRectangles,
                seed ?? 0);
        }
        catch
        {
            // This also handles OperationCanceledException.
            foreach (LandformGenerationResult landform in landforms)
                landform.Dispose();

            throw;
        }
    }

    private static string GetFeatureDisplayName(
        WorldFeatureType type)
    {
        return type switch
        {
            WorldFeatureType.Continent => "continent",
            WorldFeatureType.Island => "island",
            WorldFeatureType.Archipelago => "archipelago",
            WorldFeatureType.Atoll => "atoll",
            WorldFeatureType.NorthernIcecap => "northern icecap",
            WorldFeatureType.SouthernIcecap => "southern icecap",
            _ => type.ToString()
        };
    }

    /// <summary>
    /// Clones the generated group into the destination list,
    /// assigning the primary classification to the first result
    /// and the secondary classification to all remaining results.
    /// </summary>
    private static void AddGroup(
        LandformGroupGenerationResult group,
        List<LandformGenerationResult> destination,
        LandformTerrainType primaryTerrainType,
        LandformTerrainType secondaryTerrainType)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(destination);

        for (int i = 0; i < group.Landforms.Count; i++)
        {
            LandformGenerationResult source = group.Landforms[i];

            LandformGenerationResult clone = CloneResult(source);

            clone.TerrainType =
                i == 0
                    ? primaryTerrainType
                    : secondaryTerrainType;

            destination.Add(clone);
        }
    }

    private static LandformGenerationResult CloneResult(
        LandformGenerationResult source)
    {
        return new LandformGenerationResult(
            new SKPath(source.Geometry),
            source.GenerationBounds,
            source.Seed,
            source.PointCount)
        {
            TerrainType = source.TerrainType
        };
    }
}
