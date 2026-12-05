
namespace RealmStudioX.WorldGeneration.LandformGeneration;

using SkiaSharp;

/// <summary>
/// Represents a two-dimensional signed scalar field describing
/// a generated landform.
/// Positive values represent land; negative values represent water.
/// </summary>
public sealed class LandformScalarField
{
    private readonly float[,] _values;

    public SKRect GenerationBounds { get; }

    public int Seed { get; }

    public int Width => _values.GetLength(1);

    public int Height => _values.GetLength(0);

    public const float SeaLevel = 0f;

    internal LandformScalarField(
        float[,] values,
        SKRect generationBounds,
        int seed)
    {
        ArgumentNullException.ThrowIfNull(values);

        _values = values;
        GenerationBounds = generationBounds;
        Seed = seed;
    }

    public float GetValue(int x, int y)
    {
        if ((uint)x >= Width || (uint)y >= Height)
            throw new ArgumentOutOfRangeException();

        return _values[y, x];
    }

    /// <summary>
    /// Creates a grayscale preview of the scalar field.
    /// Black represents water, white represents land,
    /// and intermediate values show distance from sea level.
    /// </summary>
    public SKBitmap CreatePreviewBitmap()
    {
        var bitmap = new SKBitmap(
            new SKImageInfo(
                Width,
                Height,
                SKColorType.Gray8,
                SKAlphaType.Opaque));

        Span<byte> pixels = bitmap.GetPixelSpan();

        float displayRange =
            Math.Min(
                GenerationBounds.Width,
                GenerationBounds.Height) * 0.20f;

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                float value = _values[y, x];

                float normalized =
                    0.5f + value / (2f * displayRange);

                pixels[y * Width + x] = (byte)Math.Clamp(
                    normalized * 255f,
                    0f,
                    255f);
            }
        }

        return bitmap;
    }

    /// <summary>
    /// Creates a binary black-and-white preview using sea level
    /// as the land/water threshold.
    /// </summary>
    public SKBitmap CreateLandMaskBitmap()
    {
        var bitmap = new SKBitmap(
            new SKImageInfo(
                Width,
                Height,
                SKColorType.Gray8,
                SKAlphaType.Opaque));

        Span<byte> pixels = bitmap.GetPixelSpan();

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                pixels[y * Width + x] =
                    _values[y, x] >= SeaLevel
                        ? (byte)255
                        : (byte)0;
            }
        }

        return bitmap;
    }

    public bool HasLandWithinBoundaryMargin(float margin)
    {
        if (!float.IsFinite(margin) || margin < 0f)
            throw new ArgumentOutOfRangeException(nameof(margin));

        float cellWidth =
            GenerationBounds.Width / (Width - 1f);

        float cellHeight =
            GenerationBounds.Height / (Height - 1f);

        int marginX = Math.Clamp(
            (int)MathF.Ceiling(margin / cellWidth),
            0,
            Width - 1);

        int marginY = Math.Clamp(
            (int)MathF.Ceiling(margin / cellHeight),
            0,
            Height - 1);

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                bool nearBoundary =
                    x <= marginX ||
                    x >= Width - 1 - marginX ||
                    y <= marginY ||
                    y >= Height - 1 - marginY;

                if (nearBoundary &&
                    _values[y, x] >= SeaLevel)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
