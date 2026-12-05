
namespace RealmStudioX.WorldGeneration.LandformGeneration;

public sealed class LandformSkeletonBranch
{
    /// <summary>
    /// Index of the parent branch in LandformSkeleton.Branches.
    /// A value of -1 identifies the primary branch.
    /// </summary>
    public int ParentBranchIndex { get; }

    public bool IsPrimary => ParentBranchIndex < 0;

    public IReadOnlyList<LandformSkeletonPoint> Points { get; }

    internal LandformSkeletonBranch(
        int parentBranchIndex,
        IReadOnlyList<LandformSkeletonPoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);

        if (parentBranchIndex < -1)
            throw new ArgumentOutOfRangeException(
                nameof(parentBranchIndex));

        if (points.Count < 2)
            throw new ArgumentException(
                "A skeleton branch must contain at least two points.",
                nameof(points));

        ParentBranchIndex = parentBranchIndex;
        Points = points;
    }
}
