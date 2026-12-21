using FluentAssertions;
using Helion.Resources.IWad;
using Helion.World.Entities;
using Helion.World.Entities.Definition;
using Helion.World.Entities.Definition.States;
using Helion.World.Entities.Players;
using Helion.World.Impl.SinglePlayer;
using Xunit;
using static Helion.Dehacked.DehackedDefinition;

namespace Helion.Tests.Unit.GameAction.Mbf21;

[Collection("GameActions")]
public class RefireTo
{
    private readonly SinglePlayerWorld World;
    private readonly EntityFrame TestFrame;
    private Player Player => World.Player;

    public RefireTo()
    {
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (world) => { }, IWadType.Doom2, dehackedPatch: "", cacheWorld: false);
        TestFrame = new EntityFrame(World.ArchiveCollection.EntityFrameTable, "", 0, -1, default, null, 0, "")
        {
            VanillaIndex = 42069
        };
        World.ArchiveCollection.EntityFrameTable.AddFrame(TestFrame);
    }

    [Fact(DisplayName = "RefireTo success")]
    public void RefireToSuccess()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        var weapon = Player.Weapon!;
        Player.TickCommand.Add(TickCommands.Attack);
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteRefireTo(Player, Player.Weapon!.FrameState.Frame, TestFrame);
        weapon.FrameState.Frame.Should().Be(TestFrame);
    }

    [Fact(DisplayName = "RefireTo failure not attacking")]
    public void RefireToNotAttacking()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteRefireTo(Player, Player.Weapon!.FrameState.Frame, TestFrame);
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
    }

    [Fact(DisplayName = "RefireTo failure not enough ammo")]
    public void RefireToNotEnoughAmmo()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        Player.Inventory.SetAmount(GetClip(), 0);
        var weapon = Player.Weapon!;
        Player.TickCommand.Add(TickCommands.Attack);
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteRefireTo(Player, Player.Weapon!.FrameState.Frame, TestFrame);
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
    }

    [Fact(DisplayName = "RefireTo flash frame")]
    public void RefireToFlashFrame()
    {
        GameActions.TickWorld(World, () => { return Player.PendingWeapon != null; }, () => { });
        var weapon = Player.Weapon!;
        Player.TickCommand.Add(TickCommands.Attack);

        weapon.FlashState.Frame.Should().NotBe(TestFrame);
        var flashFrame = World.ArchiveCollection.EntityFrameTable.VanillaFrameMap[(int)ThingState.PISTOLFLASH];
        flashFrame.ActionFunction = EntityActionFunctions.A_RefireTo;
        flashFrame.DehackedArgs1 = TestFrame.VanillaIndex;
        weapon.SetFlashState();
        weapon.FlashState.Frame.Should().Be(TestFrame);
    }

    private EntityDefinition GetClip()
    {
        return World.EntityManager.DefinitionComposer.GetByName("Clip")!;
    }

    private static void ExecuteRefireTo(Entity entity, EntityFrame frame, EntityFrame toFrame)
    {
        frame.ActionFunction = EntityActionFunctions.A_RefireTo;
        frame.DehackedArgs1 = toFrame.VanillaIndex;
        frame.ActionFunction(entity, ref entity.FrameState);
    }
}
