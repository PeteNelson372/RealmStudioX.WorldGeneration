namespace RealmStudioX.WorldGeneration.LandformGeneration.IslandGeneration;

using RealmStudioX.WorldGeneration.LandformGeneration;
using SkiaSharp;

/// <summary>
/// Generates irregular island outlines using radial geometry
/// modified by multiple scales of simplex noise.
/// This class has no dependencies on the map model or WPF.
/// </summary>
public sealed class IslandGeometryGenerator
{
    const float InsetFraction = 0.05f;
    const float BoundarySafetyFraction = 0.02f;
    const int MaximumAttempts = 20;

    /// <summary>
    /// Generates an island outline within the supplied bounds.
    /// </summary>
    public static LandformGenerationResult Generate(
        SKRect selectionBounds,
        LandformGenerationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        ValidateBounds(selectionBounds);

        SKRect generationBounds = GetInsetGenerationBounds(
            selectionBounds,
            InsetFraction);

        float boundaryMargin =
            Math.Min(
                generationBounds.Width,
                generationBounds.Height) * BoundarySafetyFraction;

        var skeletonGenerator = new LandformSkeletonGenerator();
        var fieldGenerator = new LandformScalarFieldGenerator();
        var coastlineDistorter = new LandformCoastlineDistorter();

        int baseSeed = options.Seed ?? Random.Shared.Next();
        var contourExtractor = new LandformContourExtractor();
        LandformContourExtractionException? lastContourFailure = null;
        int lastAttemptSeed = baseSeed;

        for (int attempt = 0; attempt < MaximumAttempts; attempt++)
        {
            int attemptSeed = unchecked(
                baseSeed + attempt * (int)0x9E3779B9);

            lastAttemptSeed = attemptSeed;

            var attemptOptions = new LandformGenerationOptions
            {
                Seed = attemptSeed
            };

            LandformSkeleton skeleton =
                skeletonGenerator.Generate(
                    generationBounds,
                    attemptOptions);

            LandformScalarField landField =
                fieldGenerator.Generate(skeleton);

            LandformScalarField distortedField =
                coastlineDistorter.Distort(landField);

            if (distortedField.HasLandWithinBoundaryMargin(
                    boundaryMargin))
            {
                continue;
            }

            // A field that fits the selection can still produce a
            // degenerate marching-squares contour. Treat that as a
            // rejected generation attempt and try the next seed.
            try
            {
                return contourExtractor.Extract(distortedField);
            }
            catch (LandformContourExtractionException exception)
            {
                lastContourFailure = exception;
            }
        }

        string reason = lastContourFailure is null
            ? "No generated candidate fit within the selected area."
            : $"The coastline could not be extracted: {lastContourFailure.Message}";

        throw new InvalidOperationException(
            $"Unable to generate a valid island within the selected area " +
            $"after {MaximumAttempts} attempts. Last attempt seed: " +
            $"{lastAttemptSeed}. {reason} Try selecting a larger area.",
            lastContourFailure);
    }

    public static LandformGenerationResult Generate(
        LandformGenerationArea area,
        LandformGenerationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        using LandformGenerationResult localResult =
            Generate(
                area.LocalBounds,
                options);

        SKPath transformedGeometry =
            LandformGenerationGeometry.TransformToMapCoordinates(
                localResult.Geometry,
                area);

        return new LandformGenerationResult(
            transformedGeometry,
            transformedGeometry.Bounds,
            localResult.Seed,
            localResult.PointCount);
    }

    private static SKRect GetInsetGenerationBounds(
    SKRect selectionBounds,
    float insetFraction)
    {
        float margin =
            Math.Min(
                selectionBounds.Width,
                selectionBounds.Height) * insetFraction;

        return new SKRect(
            selectionBounds.Left + margin,
            selectionBounds.Top + margin,
            selectionBounds.Right - margin,
            selectionBounds.Bottom - margin);
    }

    // -------------------------------------------------
    // Validation
    // -------------------------------------------------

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
                "Generation bounds must be finite and have positive dimensions.",
                nameof(bounds));
        }
    }

    // -------------------------------------------------
    // Deterministic random number generator
    // -------------------------------------------------

    internal sealed class DeterministicRandom
    {
        private uint _state;

        public DeterministicRandom(int seed)
        {
            _state = unchecked((uint)seed);

            if (_state == 0)
                _state = 0x6D2B79F5;
        }

        public uint NextUInt()
        {
            uint value = _state;

            value ^= value << 13;
            value ^= value >> 17;
            value ^= value << 5;

            _state = value;

            return value;
        }

        public int NextInt(int exclusiveMaximum)
        {
            return (int)(NextUInt() % (uint)exclusiveMaximum);
        }

        public float NextFloat(float minimum, float maximum)
        {
            float value = NextUInt() / (float)uint.MaxValue;

            return minimum + value * (maximum - minimum);
        }
    }

    // -------------------------------------------------
    // 2D Simplex noise
    // -------------------------------------------------

    internal sealed class SimplexNoise
    {
        private const float F2 = 0.3660254037844386f;
        private const float G2 = 0.2113248654051871f;

        private static readonly int[,] Gradients =
        {
            {  1,  1 },
            { -1,  1 },
            {  1, -1 },
            { -1, -1 },
            {  1,  0 },
            { -1,  0 },
            {  1,  0 },
            { -1,  0 },
            {  0,  1 },
            {  0, -1 },
            {  0,  1 },
            {  0, -1 }
        };

        private readonly int[] _permutation = new int[512];

        public SimplexNoise(DeterministicRandom random)
        {
            int[] values = new int[256];

            for (int i = 0; i < values.Length; i++)
                values[i] = i;

            // Fisher-Yates shuffle.

            for (int i = values.Length - 1; i > 0; i--)
            {
                int j = random.NextInt(i + 1);

                (values[i], values[j]) =
                    (values[j], values[i]);
            }

            for (int i = 0; i < _permutation.Length; i++)
                _permutation[i] = values[i & 255];
        }

        public float Sample(float x, float y)
        {
            float skew = (x + y) * F2;

            int i = FastFloor(x + skew);
            int j = FastFloor(y + skew);

            float unskew = (i + j) * G2;

            float x0 = x - (i - unskew);
            float y0 = y - (j - unskew);

            int i1;
            int j1;

            if (x0 > y0)
            {
                i1 = 1;
                j1 = 0;
            }
            else
            {
                i1 = 0;
                j1 = 1;
            }

            float x1 = x0 - i1 + G2;
            float y1 = y0 - j1 + G2;

            float x2 = x0 - 1f + 2f * G2;
            float y2 = y0 - 1f + 2f * G2;

            int ii = i & 255;
            int jj = j & 255;

            int gi0 =
                _permutation[ii + _permutation[jj]] % 12;

            int gi1 =
                _permutation[ii + i1 +
                    _permutation[jj + j1]] % 12;

            int gi2 =
                _permutation[ii + 1 +
                    _permutation[jj + 1]] % 12;

            float n0 = Contribution(gi0, x0, y0);
            float n1 = Contribution(gi1, x1, y1);
            float n2 = Contribution(gi2, x2, y2);

            return 70f * (n0 + n1 + n2);
        }

        private static float Contribution(
            int gradientIndex,
            float x,
            float y)
        {
            float attenuation =
                0.5f - x * x - y * y;

            if (attenuation < 0f)
                return 0f;

            attenuation *= attenuation;

            float gradientX = Gradients[gradientIndex, 0];
            float gradientY = Gradients[gradientIndex, 1];

            return attenuation * attenuation *
                (gradientX * x + gradientY * y);
        }

        private static int FastFloor(float value)
        {
            int integer = (int)value;

            return value < integer
                ? integer - 1
                : integer;
        }
    }
}
