using Helion.Geometry.Vectors;
using Helion.Resources.Definitions;
using Helion.World.Geometry.Sides;
using Helion.World.Geometry.Walls;

namespace Helion.World.Special;

public abstract class SkySideTransferBase(Side side)
{
    public readonly Side Side = side;
}

public class SkyTransferOffset(Side side) : SkySideTransferBase(side), ISkyOffset
{
    // The x appears to be ignored in mbf on the base offset but scrolling adds to both x and y.
    private readonly Vec2F m_baseOffset = new(0, side.Offset.Y);
    private static readonly Vec2F ScrollScale = new(-1 / 64f, 1);

    public Vec2F GetOffset()
    {
        if (Side.ScrollData == null)
            return m_baseOffset;
        return m_baseOffset + Side.ScrollData.Offset(WallLocation.Middle, false).Float * ScrollScale;
    }

    public Vec2F GetPrevOffset()
    {
        if (Side.ScrollData == null)
            return m_baseOffset;
        return m_baseOffset + Side.ScrollData.Offset(WallLocation.Middle, true).Float * ScrollScale;
    }
}
