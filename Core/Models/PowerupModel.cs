namespace Helion.Models;

public struct PowerupModel
{
    public PowerupModel()
    {
    }

    public string Name { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public int PowerupType { get; set; }
    public ColorModel? PowerupColor { get; set; }
    public ColorModel? DrawColor { get; set; }
    public float DrawAlpha { get; set; }
    public bool DrawPowerupEffect { get; set; } = true;
    public bool DrawEffectActive { get; set; } = true;
    public int EffectType { get; set; }
    public int Tics { get; set; }
    public int EffectTics { get; set; }
    public float SubAlpha { get; set; }
    public float PowerupAlpha { get; set; }
}
