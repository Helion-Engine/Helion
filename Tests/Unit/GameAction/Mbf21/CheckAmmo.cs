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
    private readonly EntityFrame TestFrame;
    private Player Player => World.Player;

    public CheckAmmo()
    {
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (world) => { }, IWadType.Doom2, dehackedPatch: Dehacked);
        TestFrame = new EntityFrame(World.ArchiveCollection.EntityFrameTable, "", 0, -1, default, null, 0, "")
        {
            VanillaIndex = 42069
        };
        World.ArchiveCollection.EntityFrameTable.AddFrame(TestFrame);
    }

    [Fact(DisplayName = "A_CheckAmmo 0 fail")]
    public void CheckAmmoZeroFail()
    {
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteCheckAmmo(true);
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
    }

    [Fact(DisplayName = "A_CheckAmmo 0 success")]
    public void CheckAmmoZero()
    {
        Player.Inventory.SetAmount(GetClip(), 0);
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteCheckAmmo(true);
        weapon.FrameState.Frame.Should().Be(TestFrame);
    }

    [Fact(DisplayName = "A_CheckAmmo amount 10 fail")]
    public void CheckAmmountAmountTen()
    {
        Player.Inventory.SetAmount(GetClip(), 10);
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteCheckAmmo(false);
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
    }

    [Fact(DisplayName = "A_CheckAmmo amount 10 success")]
    public void CheckAmmountAmountTenFail()
    {
        Player.Inventory.SetAmount(GetClip(), 9);
        var weapon = Player.Weapon!;
        weapon.FrameState.Frame.Should().NotBe(TestFrame);
        ExecuteCheckAmmo(false);
        weapon.FrameState.Frame.Should().Be(TestFrame);
    }

    private EntityDefinition GetClip()
    {
        return World.EntityManager.DefinitionComposer.GetByName("Clip")!;
    }

    private void ExecuteCheckAmmo(bool zero)
    {
        var weapon = Player.Weapon!;

        if (zero)
            weapon.FrameState.SetFrameIndex(Player, World.ArchiveCollection.Definitions.EntityFrameTable.VanillaFrameMap[10].MasterFrameIndex);
        else
            weapon.FrameState.SetFrameIndex(Player, World.ArchiveCollection.Definitions.EntityFrameTable.VanillaFrameMap[11].MasterFrameIndex);

        weapon.FrameState.Frame.ActionFunction?.Invoke(Player, ref weapon.FrameState);
    }

    private static readonly string Dehacked =
@"
FRAME 10
Args1 = 42069
Args2 = 0

FRAME 11
Args1 = 42069
Args2 = 10

[CODEPTR]
FRAME 10 = CheckAmmo
FRAME 11 = CheckAmmo
";
}
