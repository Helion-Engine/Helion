namespace Helion.World.Entities.Definition.Properties.Components;

public class PlayerStartItem(string name, int amount)
{
    public readonly string Name = name;
    public int Amount { get; set; } = amount;
    public bool ForceInitialWeaponRaise { get; set; }
}
