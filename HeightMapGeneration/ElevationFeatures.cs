
namespace RealmStudioX.WorldGeneration.HeightMapGeneration;

using SkiaSharp;

/// <summary>
/// Base type for an explicit terrain elevation feature.
/// Feature dimensions and positions are expressed in world coordinates.
/// Elevation values are expressed in the map's elevation units.
/// </summary>
public abstract record ElevationFeature;

/// <summary>
/// Result of generating explicit terrain features. The legacy
/// MountainBeltSegments property is retained for serialization/API
/// compatibility and is empty for newly generated terrain.
/// </summary>
public sealed record ElevationFeatureGenerationResult(
    IReadOnlyList<ElevationFeature> Features,
    IReadOnlyList<MountainBeltSegment> MountainBeltSegments);

/// <summary>
/// A localized mountain with a distinct summit.
/// </summary>
public sealed record MountainFeature : ElevationFeature
{
    public SKPoint Center { get; init; }

    public float RadiusX { get; init; }
    public float RadiusY { get; init; }

    /// <summary>
    /// Summit elevation above the surrounding terrain.
    /// </summary>
    public float PeakElevation { get; init; }

    /// <summary>
    /// Controls how quickly the mountain slopes descend.
    /// Larger values produce steeper slopes.
    /// </summary>
    public float FalloffExponent { get; init; } = 2.0f;

    /// <summary>
    /// Controls irregularity in the mountain's outline and slopes.
    /// </summary>
    public float ShapeIrregularity { get; init; } = 0.15f;

    public float RotationRadians { get; init; }

    /// <summary>
    /// Multiplier applied to the main mountain radii to determine
    /// the outer extent of the foothill region.
    /// </summary>
    public float FoothillRadiusMultiplier { get; init; } = 2.6f;

    /// <summary>
    /// Controls how much the mountain's outline and slopes vary.
    /// </summary>
    public float FoothillIrregularity { get; init; } = 0.15f;

    /// <summary>
    /// Controls the asymmetry of the mountain slopes.
    /// </summary>
    public float SlopeAsymmetry { get; init; } = 0.15f;

    /// <summary>
    /// Direction, in radians, toward which the mountain slopes
    /// are extended or compressed.
    /// </summary>
    public float SlopeDirectionRadians { get; init; }
}


/// <summary>
/// Broad, low-relief terrain envelope surrounding a mountain-range spine.
/// The spine is geometry only; this feature contributes elevation that
/// falls exactly to zero at the envelope boundary.
/// </summary>
public sealed record MountainRangeEnvelopeFeature : ElevationFeature
{
    public IReadOnlyList<SKPoint> Spine { get; init; } = Array.Empty<SKPoint>();
    public float HalfWidth { get; init; }
    public float MaximumElevation { get; init; }
    public int NoiseSeed { get; init; }
    public SKRect Bounds { get; init; }
}

/// <summary>
/// One overlapping segment of a broad mountain belt. These segments
/// establish the continuous elevated backbone and its ridge/valley
/// relief; they are not individual mountain peaks.
/// </summary>
public sealed record MountainBeltSegment
{
    public SKPoint Center { get; init; }

    /// <summary>Axis-aligned bounds used to avoid evaluating distant pixels.</summary>
    public SKRect Bounds { get; init; }

    /// <summary>Half-length along the belt axis.</summary>
    public float RadiusX { get; init; }

    /// <summary>Half-width on the coast-facing side of the belt.</summary>
    public float CoastalHalfWidth { get; init; }

    /// <summary>Half-width on the inland-facing side of the belt.</summary>
    public float InlandHalfWidth { get; init; }

    /// <summary>Underlying elevation of the raised mountain belt.</summary>
    public float Elevation { get; init; }

    /// <summary>
    /// Width of the broad inland foreland transition beyond the belt's
    /// inland foothill boundary.
    /// </summary>
    public float ForelandReach { get; init; }

    /// <summary>
    /// Available coast-facing foreland reach beyond the coastal side of
    /// the mountain belt. Zero means there is insufficient land for a
    /// meaningful coastal foreland.
    /// </summary>
    public float CoastalForelandReach { get; init; }

    /// <summary>
    /// Maximum elevation contribution of the inland foreland ramp.
    /// </summary>
    public float ForelandElevation { get; init; }

    /// <summary>Amplitude of the main ridge network.</summary>
    public float RidgeAmplitude { get; init; }

    /// <summary>Amplitude of secondary valley and terrain variation.</summary>
    public float ValleyAmplitude { get; init; }

    /// <summary>Wavelength of ridge variation parallel to the belt.</summary>
    public float RidgeWavelengthAlong { get; init; }

    /// <summary>Wavelength of ridge variation across the belt.</summary>
    public float RidgeWavelengthAcross { get; init; }

    public float RotationRadians { get; init; }

    /// <summary>World-space direction pointing toward the land interior.</summary>
    public float InlandDirectionRadians { get; init; }

    public float EdgeIrregularity { get; init; } = 0.10f;

    /// <summary>Shared deterministic noise seed for all segments of one belt.</summary>
    public int NoiseSeed { get; init; }
}

/// <summary>
/// A broad elevated region with generally rounded transitions.
/// </summary>
public record HighlandFeature : ElevationFeature
{
    public SKPoint Center { get; init; }

    public float RadiusX { get; init; }
    public float RadiusY { get; init; }

    public float Elevation { get; init; }

    public float EdgeFalloffExponent { get; init; } = 1.5f;
    public float ShapeIrregularity { get; init; } = 0.20f;

    public float RotationRadians { get; init; }
}

/// <summary>
/// A broad elevated region with a relatively level top
/// and more pronounced transitions around its margins.
/// </summary>
public sealed record PlateauFeature : ElevationFeature
{
    public SKPoint Center { get; init; }

    public float RadiusX { get; init; }
    public float RadiusY { get; init; }

    public float Elevation { get; init; }

    /// <summary>
    /// Controls how level the plateau's interior is.
    /// </summary>
    public float TopFlatness { get; init; } = 0.85f;

    /// <summary>
    /// Controls the steepness of the plateau's outer transition.
    /// </summary>
    public float EdgeSteepness { get; init; } = 3.0f;

    public float ShapeIrregularity { get; init; } = 0.15f;
    public float RotationRadians { get; init; }
}

/// <summary>
/// A localized depression, optionally containing an elevated rim
/// and/or a central uplift.
/// </summary>
public sealed record DepressionFeature : ElevationFeature
{
    public SKPoint Center { get; init; }

    public float BasinRadiusX { get; init; }
    public float BasinRadiusY { get; init; }

    /// <summary>
    /// Depth below the surrounding terrain.
    /// </summary>
    public float BasinDepth { get; init; }

    /// <summary>
    /// Controls the curvature of the basin floor.
    /// Zero produces a flatter floor; larger values produce
    /// a more rounded depression.
    /// </summary>
    public float BasinFloorFlatness { get; init; } = 0.25f;

    public float BasinFalloffExponent { get; init; } = 2.0f;
    public float BasinIrregularity { get; init; } = 0.15f;

    /// <summary>
    /// Whether the depression has an elevated surrounding rim.
    /// </summary>
    public bool HasElevatedRim { get; init; }

    /// <summary>
    /// Rim elevation above the surrounding terrain.
    /// </summary>
    public float RimHeight { get; init; }

    /// <summary>
    /// Width of the rim, relative to the basin radius.
    /// </summary>
    public float RimWidth { get; init; } = 0.20f;

    public float RimIrregularity { get; init; } = 0.15f;

    /// <summary>
    /// Whether the depression contains an elevated central peak.
    /// </summary>
    public bool HasCentralPeak { get; init; }

    /// <summary>
    /// Central peak elevation above the basin floor.
    /// </summary>
    public float CentralPeakHeight { get; init; }

    public float CentralPeakRadius { get; init; }
    public float CentralPeakFalloffExponent { get; init; } = 2.0f;

    public float RotationRadians { get; init; }
}

/// <summary>
/// A broad, relatively low-relief elevation within an icecap.
/// </summary>
public sealed record IcecapHighlandFeature : HighlandFeature;

/// <summary>
/// A gentle, low-relief elevation within a sufficiently large atoll.
/// </summary>
public sealed record AtollHighlandFeature : HighlandFeature;

