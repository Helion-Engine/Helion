using Helion.World;
using Helion.World.Entities;
using Helion.World.Special;

namespace Helion.Models;

public struct SwitchChangeSpecialModel : ISpecialModel
{
    public int LineId { get; set; }
    public bool Repeat { get; set; }
    public int Tics { get; set; }
    public int Texture { get; set; }

    public readonly ISpecial? ToWorldSpecial(IWorld world, IEntityIdLookup entityIdLookup)
    {
        if (!world.IsLineIdValid(LineId))
            return null;

        return world.DataCache.GetSwitchChangeSpecial(world, world.Lines[LineId], this);
    }
}
