
namespace RealmStudioX.WorldGeneration.LandformGeneration;

using SkiaSharp;

/// <summary>
/// Provides geometry operations shared by landform generators.
/// </summary>
public static class LandformGenerationGeometry
{
    /// <summary>
    /// Transforms geometry from a generation area's local coordinates
    /// into map coordinates.
    ///
    /// The source path is not modified. The returned path is owned
    /// by the caller and must be disposed.
    /// </summary>
    public static SKPath TransformToMapCoordinates(
        SKPath localGeometry,
        LandformGenerationArea area)
    {
        ArgumentNullException.ThrowIfNull(localGeometry);

        var mapGeometry = new SKPath(localGeometry);

        try
        {
            // First rotate around the local origin.
            SKMatrix rotation = SKMatrix.CreateRotation(area.Rotation);

            mapGeometry.Transform(rotation);

            // Then translate the rotated geometry to its map-space center.
            mapGeometry.Offset(
                area.Center.X,
                area.Center.Y);

            return mapGeometry;
        }
        catch
        {
            mapGeometry.Dispose();
            throw;
        }
    }
}
