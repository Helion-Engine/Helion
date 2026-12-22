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
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (world) => { }, IWadType.Doom2, dehackedPatch: Dehacked, cacheWorld: false);
        TestFrame = new EntityFrame(World.ArchiveCollection.EntityFrameTable, "", 0, -1, default, null, 0, "")
        {
            VanillaIndex = 42069
        };
        World.ArchiveCollection.EntityFrameTable.AddFrame(TestFrame);
    }

    [Fact(DisplayName = "RefireTo success")]
    public void RefireToSuccess()
    {
        var weapon = Player.Weapon!;
        Player.TickCommand.Add(TickCommands.Attack);
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteRefireTo(flashState: false);
        weapon.FrameState.Frame.Should().Be(TestFrame);
    }

    [Fact(DisplayName = "RefireTo failure not attacking")]
    public void RefireToNotAttacking()
    {
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteRefireTo(flashState: false);
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
    }

    [Fact(DisplayName = "RefireTo failure not enough ammo")]
    public void RefireToNotEnoughAmmo()
    {
        Player.Inventory.SetAmount(GetClip(), 0);
        var weapon = Player.Weapon!;
        Player.TickCommand.Add(TickCommands.Attack);
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteRefireTo(flashState: false);
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
    }

    [Fact(DisplayName = "RefireTo flash frame")]
    public void RefireToFlashFrame()
    {
        var weapon = Player.Weapon!;
        Player.TickCommand.Add(TickCommands.Attack);

        weapon.FlashState.Frame.Should().NotBe(TestFrame);
        ExecuteRefireTo(flashState: true);
        weapon.FlashState.Frame.Should().Be(TestFrame);
    }

    private EntityDefinition GetClip()
    {
        return World.EntityManager.DefinitionComposer.GetByName("Clip")!;
    }

    private void ExecuteRefireTo(bool flashState)
    {
        var index = World.ArchiveCollection.Definitions.EntityFrameTable.VanillaFrameMap[100].MasterFrameIndex;
        var weapon = Player.Weapon!;
        if (flashState)
            weapon.SetFlashState(World.ArchiveCollection.Definitions.EntityFrameTable.Frames[index]);
        else
            weapon.FrameState.SetFrameIndex(Player, index);
    }

    private static readonly string Dehacked =
@"
FRAME 100
Args1 = 42069
Args2 = 0

[CODEPTR]
FRAME 100 = RefireTo
";
}
