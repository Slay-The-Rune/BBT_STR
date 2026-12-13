using MegaCrit.Sts2.Core.Map;

namespace BBT_STR.Act4;

internal sealed class ArchitectMap : ActMap
{
    public override MapPoint StartingMapPoint { get; } = Point(0, MapPointType.RestSite);
    public override MapPoint BossMapPoint { get; } = Point(3, MapPointType.Boss);
    protected override MapPoint?[,] Grid { get; } = new MapPoint?[7, 3];

    internal ArchitectMap()
    {
        // The save format stores the start and boss separately from the grid.
        var shop = Grid[3, 1] = Point(1, MapPointType.Shop);
        var elite = Grid[3, 2] = Point(2, MapPointType.Elite);
        startMapPoints.Add(shop);
        StartingMapPoint.AddChildPoint(shop);
        shop.AddChildPoint(elite);
        elite.AddChildPoint(BossMapPoint);
    }

    private static MapPoint Point(int row, MapPointType type) =>
        new(3, row) { PointType = type, CanBeModified = false };
}
