using Helion.Geometry.Vectors;
using Helion.Maps.Specials;
using Helion.Resources.Definitions;
using Helion.World.Geometry.Sectors;
using Helion.World.Special;

namespace Helion.Models;

public struct SectorModel
{
    public int Id;
    public int SoundValidationCount;
    public int SoundBlock;
    public int? SoundTarget;

    public int SectorDataChanges;
    public double? FloorZ;
    public double? CeilingZ;
    public short? LightLevel;
    public short? FloorLightLevel;
    public short? CeilingLightLevel;
    // Integer textures handles are deprecated here. Keeping for backwards compatibility.
    public int? FloorTexture;
    public int? CeilingTexture;
    public string? FloorTex;
    public string? CeilingTex;
    public int? SectorSpecialType;
    public int? SkyTexture;
    public int? FloorSkyTexture;
    public int? CeilingSkyTexture;
    public bool? Secret;
    public int DamageAmount;
    public int? TransferFloorLight;
    public int? TransferCeilingLight;
    public int? TransferHeights;
    public string? ColorMap;
    public Vector3F? ColorMapRgb;
    public string? TransferHeightsColormapUpper;
    public string? TransferHeightsColormapMiddle;
    public string? TransferHeightsColormapLower;
    public double? Friction;
    public double? Gravity;
    public SectorEffect? SectorEffect;
    public Vector2D? FloorOffset;
    public Vector2D? CeilingOffset;
    public double? FloorRotate;
    public double? CeilingRotate;
    public Vector2D? FloorScale;
    public Vector2D? CeilingScale;
    public uint? FogColor;
    public float? FogDensity;
    public int? SkyTransferSide;
    public SkySideTransferType? SkyTransferType;
    public SkyOptions? SkyOptions;
}

public struct SectorLinkModel
{
    public int ControlId;
    public int SectorId;
    public SectorPlaneFace Face;
    public SectorLinkFlags Flags;
}
