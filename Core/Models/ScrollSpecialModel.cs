using Helion.Geometry.Vectors;
using Helion.Maps.Specials.ZDoom;
using Helion.World;
using Helion.World.Entities;
using Helion.World.Geometry.Sectors;
using Helion.World.Special;
using Helion.World.Special.Specials;

namespace Helion.Models;

public struct ScrollSideOffsets
{
    public Vector2D Up { get; set; }   
    public Vector2D Mid { get; set; }
    public Vector2D Low { get; set; }
}

public struct ScrollSpecialModel : ISpecialModel
{
    public int? SectorId { get; set; }
    public int? LineId { get; set; }
    public int PlaneType { get; set; }
    public int? Type { get; set; }
    public int? Options { get; set; }
    public double SpeedX { get; set; }
    public double SpeedY { get; set; }
    public double? OffsetX { get; set; }
    public double? OffsetY { get; set; }
    public int? AccelSectorId { get; set; }
    public double? AccelSpeedX { get; set; }
    public double? AccelSpeedY { get; set; }
    public double? AccelLastZ { get; set; }
    public int ScrollFlags { get; set; }
    public ScrollSideOffsets? FrontOffset { get; set; }
    public ScrollSideOffsets? BackOffset { get; set; }

    // Deprecated
    public double[]? OffsetFrontX { get; set; }
    public double[]? OffsetFrontY { get; set; }
    public double[]? OffsetBackX { get; set; }
    public double[]? OffsetBackY { get; set; }

    public readonly ISpecial? ToWorldSpecial(IWorld world, IEntityIdLookup entityIdLookup)
    {
        Sector? accelSector = null;
        if (AccelSectorId.HasValue && world.IsSectorIdValid(AccelSectorId.Value))
            accelSector = world.Sectors[AccelSectorId.Value];

        if (LineId.HasValue)
        {
            int lineId = LineId.Value;
            if (!world.IsLineIdValid(lineId))
                return null;

            return ScrollSpecial.ToWorldSpecial(world.Lines[lineId], accelSector, this);
        }
        else if (SectorId.HasValue)
        {
            int sectorId = SectorId.Value;
            if (!world.IsSectorIdValid(sectorId))
                return null;

            return ScrollSpecial.ToWorldSpecial(world.Sectors[sectorId].GetSectorPlane((SectorPlaneFace)PlaneType), accelSector, this);
        }

        return new ScrollSpecial(world.Lines[0], Vec2D.Zero, ZDoomLineScroll.MiddleTexture);
    }
}
