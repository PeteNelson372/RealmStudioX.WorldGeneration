namespace RealmStudioX.WorldGeneration.LandformGeneration;

/// <summary>
/// Options controlling landform generation.
/// A null seed requests a new random seed.
/// </summary>
public sealed class LandformGenerationOptions
{
    /// <summary>
    /// Optional seed for reproducible generation.
    /// When null, a new seed is generated automatically.
    /// </summary>
    public int? Seed { get; set; }
}