using Helion.Resources.IWad;
using Helion.Tests.Unit.GameAction.Util;
using Helion.World.Entities;
using Helion.World.Entities.Definition.States;
using Helion.World.Entities.Players;
using Helion.World.Impl.SinglePlayer;
using Xunit;

namespace Helion.Tests.Unit.GameAction.Mbf21;

[Collection("GameActions")]
public class ConsumeAmmo
{
    private readonly SinglePlayerWorld World;
    private Player Player => World.Player;

    public ConsumeAmmo()
    {
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (world) => { }, IWadType.Doom2, cacheWorld: false);
    }

    [Fact(DisplayName = "A_ConsumeAmmo 0")]
    public void ConsumeAmmoZero()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        InventoryUtil.AssertAmount(Player, "Clip", 50);
        ExecuteConsumeAmmo(Player, Player.Weapon!.FrameState.Frame, 0);
        InventoryUtil.AssertAmount(Player, "Clip", 49);
    }

    [Fact(DisplayName = "A_ConsumeAmmo amount 10")]
    public void ConsumeAmmoAmountTen()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        InventoryUtil.AssertAmount(Player, "Clip", 50);
        ExecuteConsumeAmmo(Player, Player.Weapon!.FrameState.Frame, 10);
        InventoryUtil.AssertAmount(Player, "Clip", 40);
    }

    [Fact(DisplayName = "A_ConsumeAmmo amount negative")]
    public void ConsumeAmmoAmountNegative()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        InventoryUtil.AssertAmount(Player, "Clip", 50);
        ExecuteConsumeAmmo(Player, Player.Weapon!.FrameState.Frame, -12);
        InventoryUtil.AssertAmount(Player, "Clip", 62);
    }

    private static void ExecuteConsumeAmmo(Entity entity, EntityFrame frame, int amount)
    {
        frame.ActionFunction = EntityActionFunctions.A_ConsumeAmmo;
        frame.DehackedArgs1 = amount;
        frame.ActionFunction(entity, ref entity.FrameState);
    }
}
