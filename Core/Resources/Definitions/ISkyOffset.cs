using Helion.Geometry.Vectors;

namespace Helion.Resources.Definitions;


public interface ISkyOffset
{
    Vec2F GetOffset();
    Vec2F GetPrevOffset();
}
