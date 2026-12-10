using Helion.Models;
using Helion.Util;
using Helion.World.Entities.Definition;
using Helion.World.Entities.Definition.States;
using Helion.World.Entities.Players;
using NLog;
using static Helion.Util.Assertion.Assert;

namespace Helion.World.Entities.Inventories;

public class Weapon : InventoryItem, ITickable
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    public readonly Player Owner;
    public FrameState FrameState;
    public FrameState FlashState;

    public readonly EntityDefinition? AmmoDefinition;
    public readonly string AmmoSprite;

    public bool ReadyToFire;
    public bool ReadyState;

    private bool m_tryingToFire;

    public int KickBack => Definition.Properties.Weapons.DefaultKickBack ? WorldStatic.World.GameInfo.DefKickBack : 
        Definition.Properties.Weapons.KickBack;

    public Weapon(EntityDefinition definition, Player owner,
        FrameStateModel? frameStateModel = null, FrameStateModel? flashStateModel = null) :
        base(definition, 1)
    {
        Precondition(definition.IsType(EntityDefinitionType.Weapon), "Trying to create a weapon from a non-weapon type");

        Owner = owner;

        if (frameStateModel == null)
            FrameState = new FrameState(FrameStateOptions.PlayerSprite);
        else
            FrameState = new FrameState(owner, frameStateModel.Value);

        if (flashStateModel == null)
            FlashState = new FrameState(FrameStateOptions.None);
        else
            FlashState = new FrameState(owner, flashStateModel.Value);

        AmmoDefinition = WorldStatic.EntityManager.DefinitionComposer.GetByName(definition.Properties.Weapons.AmmoType);
        AmmoSprite = string.Empty;

        if (AmmoDefinition != null && AmmoDefinition.Properties.Inventory.Icon.Length > 0)        
            AmmoSprite = AmmoDefinition.Properties.Inventory.Icon;
    }

    public void SetFlashState(EntityFrame frame)
    {
        Owner.WeaponFlashState = true;
        FlashState.SetState(Owner, frame);
        Owner.WeaponFlashState = false;
    }

    public void RequestFire()
    {
        m_tryingToFire = true;
    }

    public void SetFireState()
    {
        FrameState.SetState(Owner, Definition, Constants.FrameStates.Fire);
    }

    public void SetFlashState(int offset = 0)
    {
        Owner.WeaponFlashState = true;
        FlashState.SetState(Owner, Definition, Constants.FrameStates.Flash, offset, false);
        Owner.WeaponFlashState = false;
    }

    public void SetReadyState()
    {
        FrameState.SetState(Owner, Definition, Constants.FrameStates.Ready);
    }

    public void Tick()
    {
        ReadyState = false;
        ReadyToFire = false;

        FrameState.TickPlayerSprite(Owner);
        Owner.WeaponFlashState = true;
        FlashState.TickPlayerSprite(Owner);
        Owner.WeaponFlashState = false;

        if (m_tryingToFire && ReadyToFire)
        {
            SetToFireState();
            ReadyState = false;
            ReadyToFire = false;
        }

        m_tryingToFire = false;
    }

    private void SetToFireState()
    {
        if (!FrameState.SetState(Owner, Definition, Constants.FrameStates.Fire))
            Log.Warn("Unable to find Fire state for weapon {0}", Definition.Name);
    }

    public override string ToString() => Definition.Name;
}
