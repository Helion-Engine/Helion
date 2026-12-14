using Helion.Geometry.Vectors;
using Helion.Resources.Definitions;
using Helion.World.Geometry.Sides;

namespace Helion.World.Special;

public class SkyStaticOffset(Side side) : SkySideTransferBase(side, SkySideTransferType.Static), ISkyOffset
{
    private readonly Vec2F m_baseOffset = new(0, side.Offset.Y);
    public Vec2F GetOffset() => m_baseOffset;
    public Vec2F GetPrevOffset() => m_baseOffset;
    public override int GetHashCode() => m_baseOffset.GetHashCode();
    public override bool Equals(object? obj)
    {
        if (obj is not SkyStaticOffset offset)
            return false;

        return m_baseOffset == offset.m_baseOffset;
    }
}
