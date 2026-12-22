using Helion.Resources.IWad;
using Helion.Tests.Unit.GameAction.Util;
using Helion.World.Entities.Players;
using Helion.World.Impl.SinglePlayer;
using Xunit;

namespace Helion.Tests.Unit.GameAction.Mbf21;

[Collection("GameActions")]
public class ConsumeAmmo
{
    enum ConsumeAmmoAmount
    {
        Zero,
        Ten,
        NegativeTwelve
    }

    private readonly SinglePlayerWorld World;
    private Player Player => World.Player;

    public ConsumeAmmo()
    {
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, (world) => { }, IWadType.Doom2, dehackedPatch: Dehacked);
        Player.Inventory.Clear();
        Player.SetDefaultInventory();
    }

    [Fact(DisplayName = "A_ConsumeAmmo 0")]
    public void ConsumeAmmoZero()
    {
        InventoryUtil.AssertAmount(Player, "Clip", 50);
        ExecuteConsumeAmmo(ConsumeAmmoAmount.Zero);
        InventoryUtil.AssertAmount(Player, "Clip", 49);
    }

    [Fact(DisplayName = "A_ConsumeAmmo amount 10")]
    public void ConsumeAmmoAmountTen()
    {
        InventoryUtil.AssertAmount(Player, "Clip", 50);
        ExecuteConsumeAmmo(ConsumeAmmoAmount.Ten);
        InventoryUtil.AssertAmount(Player, "Clip", 40);
    }

    [Fact(DisplayName = "A_ConsumeAmmo amount negative")]
    public void ConsumeAmmoAmountNegative()
    {
        InventoryUtil.AssertAmount(Player, "Clip", 50);
        ExecuteConsumeAmmo(ConsumeAmmoAmount.NegativeTwelve);
        InventoryUtil.AssertAmount(Player, "Clip", 62);
    }

    private void ExecuteConsumeAmmo(ConsumeAmmoAmount amount)
    {
        var index = amount switch
        {
            ConsumeAmmoAmount.Zero => 100,
            ConsumeAmmoAmount.Ten => 101,
            _ => 102,
        };

        var masterIndex = World.ArchiveCollection.Definitions.EntityFrameTable.VanillaFrameMap[index].MasterFrameIndex;
        var weapon = Player.Weapon!;
        weapon.FrameState.SetFrameIndex(Player, masterIndex);
    }
    private static readonly string Dehacked =
@"
FRAME 100
Args1 = 0

FRAME 101
Args1 = 10

FRAME 102
Args1 = -12

[CODEPTR]
FRAME 100 = ConsumeAmmo
FRAME 101 = ConsumeAmmo
FRAME 102 = ConsumeAmmo
";
}
