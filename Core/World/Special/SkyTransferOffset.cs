using Helion.Geometry.Vectors;
using Helion.Resources.Definitions;
using Helion.World.Geometry.Sides;
using Helion.World.Geometry.Walls;

namespace Helion.World.Special;

public enum SkySideTransferType
{
    Static,
    Scroll
}

public abstract class SkySideTransferBase(Side side, SkySideTransferType type)
{
    public readonly Side Side = side;
    public readonly SkySideTransferType Type = type;
}

public class SkyTransferOffset(Side side) : SkySideTransferBase(side, SkySideTransferType.Scroll), ISkyOffset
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

    public override int GetHashCode()
    {
        // Unique per side since each side can have different scrolling applied.
        return Side.Id;
    }

    public override bool Equals(object? obj)
    {
        if (obj is not SkyTransferOffset offset)
            return false;

        return Side.Id == offset.Side.Id;
    }
}
