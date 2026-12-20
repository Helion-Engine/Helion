using FluentAssertions;
using Helion.Resources.IWad;
using Helion.World.Entities;
using Helion.World.Entities.Definition;
using Helion.World.Entities.Definition.States;
using Helion.World.Entities.Players;
using Helion.World.Impl.SinglePlayer;
using Xunit;

namespace Helion.Tests.Unit.GameAction.Mbf21;

[Collection("GameActions")]
public class CheckAmmo
{
    private readonly SinglePlayerWorld World;
    private Player Player => World.Player;

    public CheckAmmo()
    {
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (world) => { }, IWadType.Doom2, dehackedPatch: "");
        World.Player.SetDefaultInventory();
    }

    [Fact(DisplayName = "A_CheckAmmo 0 fail")]
    public void CheckAmmoZeroFail()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(GetTestFrame());
        ExecuteCheckAmmo(Player, weapon.FrameState.Frame, GetTestFrame(), 0);
        weapon.FrameState.Frame.Should().NotBe(GetTestFrame());
    }

    [Fact(DisplayName = "A_CheckAmmo 0 success")]
    public void CheckAmmoZero()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        Player.Inventory.SetAmount(GetClip(), 0);
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(GetTestFrame());
        ExecuteCheckAmmo(Player, weapon.FrameState.Frame, GetTestFrame(), 0);
        weapon.FrameState.Frame.Should().Be(GetTestFrame());
    }

    [Fact(DisplayName = "A_CheckAmmo amount 10 fail")]
    public void CheckAmmountAmountTen()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        Player.Inventory.SetAmount(GetClip(), 10);
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(GetTestFrame());
        ExecuteCheckAmmo(Player, Player.Weapon!.FrameState.Frame, GetTestFrame(), 10);
        weapon.FrameState.Frame.Should().NotBe(GetTestFrame());
    }

    [Fact(DisplayName = "A_CheckAmmo amount 10 success")]
    public void CheckAmmountAmountTenFail()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        Player.Inventory.SetAmount(GetClip(), 9);
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(GetTestFrame());
        ExecuteCheckAmmo(Player, Player.Weapon!.FrameState.Frame, GetTestFrame(), 10);
        weapon.FrameState.Frame.Should().Be(GetTestFrame());
    }

    private EntityDefinition GetClip()
    {
        return World.EntityManager.DefinitionComposer.GetByName("Clip")!;
    }

    private EntityFrame GetTestFrame()
    {
        return Player.Weapon!.FlashState.Frame;
    }

    private static void ExecuteCheckAmmo(Entity entity, EntityFrame frame, EntityFrame toFrame, int amount)
    {
        frame.ActionFunction = EntityActionFunctions.A_CheckAmmo;
        frame.DehackedArgs1 = toFrame.VanillaIndex;
        frame.DehackedArgs2 = amount;
        frame.ActionFunction(entity);
    }
}
