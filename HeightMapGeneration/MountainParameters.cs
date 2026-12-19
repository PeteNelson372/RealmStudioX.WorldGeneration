namespace RealmStudioX.WorldGeneration.HeightMapGeneration;

using RealmStudioShapeRenderingLib;
using SkiaSharp;

/// <summary>Immutable world-space description of one generated mountain.</summary>
public sealed record MountainParameters
{
    /// <summary>
    /// The mountain's morphological type.
    /// Defaults to Dome for compatibility with existing initializers.
    /// </summary>
    public MountainType Type { get; init; } = MountainType.Dome;

    public required SKPoint Center { get; init; }
    public required float RidgeDirectionRadians { get; init; }
    public required float CoreRadiusAlongRidge { get; init; }
    public required float CoreRadiusAcrossRidge { get; init; }
    public required float OuterRadiusMultiplier { get; init; }
    public required float PeakUplift { get; init; }
    public required float SummitSharpness { get; init; }

    /// <summary>Controls how quickly the upper slope loses elevation away from the summit.</summary>
    public required float SummitFalloff { get; init; }

    public required float ShoulderExponent { get; init; }
    public required float ShapeIrregularity { get; init; }
    public required float CoastSlopeAsymmetry { get; init; }
    public required float InlandDirectionRadians { get; init; }
    public required int NoiseSeed { get; init; }

    public void Validate()
    {
        if (!Enum.IsDefined(Type) ||
            !float.IsFinite(Center.X) || !float.IsFinite(Center.Y) ||
            !float.IsFinite(RidgeDirectionRadians) ||
            !float.IsFinite(InlandDirectionRadians) ||
            !Positive(CoreRadiusAlongRidge) ||
            !Positive(CoreRadiusAcrossRidge) ||
            !Positive(OuterRadiusMultiplier) ||
            !Positive(PeakUplift) ||
            !Positive(SummitSharpness) ||
            !Positive(SummitFalloff) ||
            !Positive(ShoulderExponent) ||
            !NonNegative(ShapeIrregularity) || ShapeIrregularity > 0.45f ||
            !NonNegative(CoastSlopeAsymmetry) || CoastSlopeAsymmetry > 0.8f)
        {
            throw new ArgumentException("Mountain parameters contain invalid values.");
        }
    }

    private static bool Positive(float value) =>
        float.IsFinite(value) && value > 0f;

    private static bool NonNegative(float value) =>
        float.IsFinite(value) && value >= 0f;
}