
namespace RealmStudioX.WorldGeneration.WorldGeneration;

using RealmStudioX.WorldGeneration.LandformGeneration;
using RealmStudioX.WorldGeneration.LandformGeneration.ArchipelagoGeneration;
using RealmStudioX.WorldGeneration.LandformGeneration.AtollGeneration;
using RealmStudioX.WorldGeneration.LandformGeneration.ContinentGeneration;
using RealmStudioX.WorldGeneration.LandformGeneration.IcecapGeneration;
using RealmStudioX.WorldGeneration.LandformGeneration.IslandGeneration;
using SkiaSharp;
using System.Diagnostics;

public static class WorldGenerator
{
    public static WorldGenerationResult Generate(
        SKRect mapBounds,
        WorldGenerationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        List<WorldFeatureRectangle> featureRectangles =
            WorldGenerationAllocator.CreateWorldLayout(
                mapBounds,
                settings);

        var landforms = new List<LandformGenerationResult>();
        int? seed = settings.Seed;

        try
        {
            foreach (WorldFeatureRectangle feature in featureRectangles)
            {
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
                                    options);

                            AddGroup(group, landforms);

                            group.Bounds = feature.Bounds;

                            break;
                        }

                    case WorldFeatureType.Island:
                        {
                            LandformGenerationResult result =
                                IslandGeometryGenerator.Generate(
                                    feature.Bounds,
                                    options);

                            landforms.Add(result);
                            break;
                        }

                    case WorldFeatureType.Archipelago:
                        {
                            using LandformGroupGenerationResult group =
                                ArchipelagoGenerator.Generate(
                                    feature.Bounds,
                                    options);

                            AddGroup(group, landforms);
                            break;
                        }

                    case WorldFeatureType.Atoll:
                        {
                            using LandformGroupGenerationResult group =
                                AtollGenerator.Generate(
                                    feature.Bounds,
                                    options);

                            AddGroup(group, landforms);
                            break;
                        }

                    case WorldFeatureType.NorthernIcecap:
                        {
                            LandformGenerationResult result =
                                IcecapGeometryGenerator.Generate(
                                    feature.Bounds,
                                    options,
                                    IcecapHemisphere.Northern);

                            landforms.Add(result);
                            break;
                        }

                    case WorldFeatureType.SouthernIcecap:
                        {
                            LandformGenerationResult result =
                                IcecapGeometryGenerator.Generate(
                                    feature.Bounds,
                                    options,
                                    IcecapHemisphere.Southern);

                            landforms.Add(result);
                            break;
                        }

                    default:
                        throw new ArgumentOutOfRangeException(
                            nameof(feature.Type),
                            feature.Type,
                            "Unsupported world feature type.");
                }
            }

            float actualLandCoverage =
                LandAreaEstimator.EstimateCoverage(
                    mapBounds,
                    landforms);

            float mapArea = mapBounds.Width * mapBounds.Height;
            float targetLandArea =
                mapArea * (1f - settings.OceanCoverage / 100f);

            return new WorldGenerationResult(
                landforms,
                featureRectangles,
                seed ?? 0);
        }
        catch
        {
            foreach (LandformGenerationResult landform in landforms)
                landform.Dispose();

            throw;
        }
    }

    private static void AddGroup(
        LandformGroupGenerationResult group,
        List<LandformGenerationResult> destination)
    {
        foreach (LandformGenerationResult source in group.Landforms)
        {
            destination.Add(CloneResult(source));
        }
    }

    private static LandformGenerationResult CloneResult(
        LandformGenerationResult source)
    {
        return new LandformGenerationResult(
            new SKPath(source.Geometry),
            source.GenerationBounds,
            source.Seed,
            source.PointCount);
    }
}
