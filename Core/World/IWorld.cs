using Helion.Geometry.Vectors;
using Helion.Graphics;
using Helion.Graphics.Palettes;
using Helion.Maps;
using Helion.Maps.Components;
using Helion.Maps.Shared;
using Helion.Maps.Specials;
using Helion.Maps.Specials.ZDoom;
using Helion.Models;
using Helion.Render.OpenGL.Renderers.Legacy.World;
using Helion.Resources;
using Helion.Resources.Archives.Collection;
using Helion.Resources.Definitions.Compatibility;
using Helion.Resources.Definitions.MapInfo;
using Helion.Util;
using Helion.Util.Configs;
using Helion.Util.Container;
using Helion.Util.RandomGenerators;
using Helion.World.Blockmap;
using Helion.World.Bsp;
using Helion.World.Cheats;
using Helion.World.Entities;
using Helion.World.Entities.Definition;
using Helion.World.Entities.Definition.Flags;
using Helion.World.Entities.Definition.States;
using Helion.World.Entities.Players;
using Helion.World.Geometry;
using Helion.World.Geometry.Lines;
using Helion.World.Geometry.Sectors;
using Helion.World.Geometry.Sides;
using Helion.World.Geometry.Subsectors;
using Helion.World.Geometry.Walls;
using Helion.World.Impl.SinglePlayer;
using Helion.World.Physics;
using Helion.World.Physics.Blockmap;
using Helion.World.Sound;
using Helion.World.Special;
using Helion.World.Special.Specials;
using Helion.World.Stats;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Helion.World;

public delegate void SetTracerAngle(Entity entity, Entity tracer, double threshold, double maxTurnAngle);
public delegate double GetTracerVelocityZ(Entity tracer, Entity target);

public interface IWorld : IDisposable
{
    event EventHandler<LevelChangeEvent>? LevelExit;
    event EventHandler? LevelExiting;
    event EventHandler? WorldPaused;
    event EventHandler? WorldResumed;
    event EventHandler? ClearConsole;
    event EventHandler? OnResetInterpolation;
    event EventHandler<SectorPlane>? SectorMoveStart;
    event EventHandler<SectorPlane>? SectorMoveComplete;
    event EventHandler<SectorPlane>? SectorMove;
    event EventHandler<SectorPlane>? SectorPlaneTransformed;
    event EventHandler<SideTextureEvent>? SideTextureChanged;
    event EventHandler<PlaneTextureEvent>? PlaneTextureChanged;
    event EventHandler<Sector>? SectorLightChanged;
    event EventHandler<Sector>? SectorColorMapChanged;
    event EventHandler<SectorFogEvent>? SectorFogColorChanged;
    event EventHandler<PlayerMessageEvent>? PlayerMessage;
    event EventHandler<MusicChangeEvent>? OnMusicChanged;
    event EventHandler? OnTick;
    event EventHandler? OnDestroying;

    WorldType WorldType { get; }
    int Id { get; }
    string MapName { get; }
    // Increments every tick unless the game is paused.
    int Gametick { get; }
    // Increments every tick, even if the game is paused;
    int GameTicker { get; }
    int LevelTime { get; }
    double Gravity { get; }
    WorldState WorldState { get; }
    List<Line> Lines { get; }
    List<Side> Sides { get; }
    List<Sector> Sectors { get; }
    DynamicArray<StructLine> StructLines { get; }
    List<HighlightArea> HighlightAreas { get; }
    CompactBspTree BspTree { get; }
    IRandom Random { get; }
    // Used for randomization that should not affect demos
    IRandom SecondaryRandom { get; }
    PhysicsManager PhysicsManager { get; }
    EntityManager EntityManager { get; }
    WorldSoundManager SoundManager { get; }
    BlockmapTraverser BlockmapTraverser { get; }
    BlockMap Blockmap { get; }
    BlockMap RenderBlockmap { get; }
    SpecialManager SpecialManager { get; }
    TextureManager TextureManager { get; }
    IConfig Config { get; }
    SkillDef SkillDefinition { get; }
    SkillLevel SkillLevel { get; }
    ArchiveCollection ArchiveCollection { get; }
    MapInfoDef MapInfo { get; set; }
    GameInfoDef GameInfo { get; }
    LevelStats LevelStats { get; }
    bool Paused { get; }
    bool DrawPause { get; }
    bool PlayingDemo { get; }
    GlobalData GlobalData { get; }
    CheatManager CheatManager { get; }
    DataCache DataCache { get; }
    Player Player { get; }
    bool IsFastMonsters { get; }
    bool IsFreeCamMode { get; }
    bool DrawHud { get; }
    bool AnyLayerObscuring { get; set; }
    bool IsDisposed { get; }
    bool SameAsPreviousMap { get; set; }
    MarkSpecials MarkSpecials { get; }
    MapGeometry Geometry { get; }
    CompatibilityMapDefinition? CompatibilityMapDefinition { get; }
    MapType MapType { get; }
    ACS.WorldExecutor AcsExecutor { get; }
    byte[]? Behavior { get; }
    Entity TestClampEntity { get; }

    void Link(Entity entity);
    void LinkClamped(Entity entity);
    void Tick();
    void Pause(PauseOptions options = PauseOptions.None);
    void Resume();
    IList<Sector> FindBySectorTag(int tag);
    LinkableList<Entity> FindByTid(int tid);
    IEnumerable<Line> FindByLineId(int lineId);
    void SetLineId(Line line, int lineId);
    void ExitLevel(ExitLevelArgs args);
    Entity[] GetBossTargets();
    int CurrentBossTarget { get; set; }
    void TelefragBlockingEntities(Entity entity);
    bool EntityUse(Entity entity);
    void OnTryEntityUseLine(Entity entity, Line line);
    bool CanActivate(Entity entity, Line line, ActivationContext context, double originX, double originY);
    bool CanUnlock(Entity entity, ZDoomKeyType key, bool objectMessage);
    bool ActivateSpecialLine(Entity entity, Line line, ActivationContext context, double originX, double originY);
    bool GetAutoAimEntity(Entity startEntity, in Vec3D start, double angle, double distance, out double pitch, out Entity? entity);
    Entity? FireProjectile(Entity shooter, double angle, double pitch, double autoAimDistance, bool autoAim, EntityDefinition projectileDef, out Entity? autoAimEntity,
        double addAngle = 0, double addPitch = 0, double zOffset = 0);
    void FirePlayerHitscanBullets(Player shooter, int bulletCount, double spreadAngleRadians, double spreadPitchRadians, double pitch, double distance, bool autoAim,
        Func<DamageFuncParams, int>? damageFunc = null, DamageFuncParams damageParams = default);
    Entity? FireHitscan(Entity shooter, double angle, double pitch, double distance, int damage, HitScanOptions options = HitScanOptions.Default);
    BlockmapIntersect? FireHitScan(Entity shooter, Vec3D start, Vec3D end, double angle, double pitch, double distance, int damage,
        HitScanOptions options, double tanPitch, ref Vec3D intersect, out Sector? hitSector, out SectorPlane? hitPlane3D);
    bool DamageEntity(Entity target, Entity? source, int damage, DamageType damageType, Thrust thrust = Thrust.HorizontalAndVertical, 
        Sector? sectorSource = null, DamageEntityOptions options = DamageEntityOptions.Default);
    void ApplyVelocity(Entity entity, Vec3D velocity);
    bool SetPosition(Entity entity, Vec3D position, bool checkBlocking);
    bool GiveItem(Player player, Entity item, EntityFlags? flags, out EntityDefinition definition, bool pickupFlash = true);
    void PerformItemPickup(Entity entity, Entity item);
    void ClearInventory(Player player);
    bool GiveInventory(Player player, ReadOnlySpan<char> className, int amount);
    void TakeInventory(Player player, ReadOnlySpan<char> className, int amount);
    void HandleEntityHit(Entity entity, in Vec3D previousVelocity, TryMoveData? tryMove);
    void HandleEntityClipPlane(Entity entity, SectorPlane plane);
    void HandleEntityIntersections(Entity entity, in Vec3D previousVelocity, TryMoveData? tryMove);
    void HandleFinalizeEntityIntersections(Entity entity, TryMoveData? tryMove);
    bool CheckLineOfSight(Entity from, Entity to);
    bool InFieldOfView(Entity from, Entity to, double fieldOfViewRadians);
    void RadiusExplosion(Entity damageSource, Entity? attackSource, int radius, int maxDamage);
    SectorMoveStatus MoveSectorZ(double speed, double destZ, SectorMoveSpecial moveSpecial);
    void InvokeSectorMoveStart(SectorPlane sectorPlane);
    void InvokeSectorMove(SectorPlane sectorPlane);
    void HandleEntityDeath(Entity deathEntity, Entity? deathSource, DamageType damageType, bool gibbed);
    void DisplayMessage(string message, bool isCentered = false) => DisplayMessage(new DisplayMessageArgs(message, null, null, IsCentered: true));
    void DisplayMessage(Player? player, Player? other, string message, bool isCentered = false) => DisplayMessage(new DisplayMessageArgs(message, player, other, IsCentered: true));
    void DisplayMessage(DisplayMessageArgs args);
    // Checks if the entity will be blocked by another entity at the given position. Will use the entity definition's height and solid values.
    bool IsPositionBlockedByEntity(Entity entity, in Vec3D position);
    bool IsPositionBlocked(Entity entity, Vec3D position);
    bool IsPositionBlocked(Entity entity) => IsPositionBlocked(entity, entity.Position);
    void CreateTeleportFog(in Vec3D pos);
    void CreateTeleportFog(Entity entity);
    Entity? SpawnEntity(EntityDefinition definition, in Vec3D pos, int tid, double angle, in SpecialArgs args, bool teleportFog);
    void ActivateCheat(Player player, ICheat cheat);
    bool IsSectorIdValid(int sectorId) => sectorId >= 0 && sectorId < Sectors.Count;
    bool IsLineIdValid(int lineId) => lineId >= 0 && lineId < Lines.Count;
    bool IsSideIdValid(int sideId) => sideId >= 0 && sideId < Sides.Count;
    int EntityCount(int entityDefinitionId);
    int EntityAliveCount(int entityDefinitionId, int tid, int sectorTag, Entity? ignoreEntity = null);
    bool AnyEntityAlive(int entityDefinitionId, int tid, int sectorTag, Entity? ignoreEntity = null);
    void NoiseAlert(Entity target, Entity source);
    void BossDeath(Entity entity);
    Player? GetLineOfSightPlayer(Entity entity, bool allAround);
    Player? GetFirstAlivePlayer();
    Entity? GetLineOfSightEnemy(Entity entity, bool allAround);
    bool HealChase(Entity entity, EntityFrame healState, string healSound);
    void TracerSeek(Entity entity, double threshold, double maxTurnAngle, SetTracerAngle setTracerAngle, GetTracerVelocityZ velocityZ);
    void SetNewTracerTarget(Entity entity, double fieldOfView, double radius);
    void SetSideTexture(Side side, WallLocation location, int textureHandle);
    void SetPlaneTexture(SectorPlane plane, int textureHandle);
    void SetSectorLightLevel(Sector sector, short lightLevel);
    void SetSectorFloorLightLevel(Sector sector, short lightLevel);
    void SetSectorCeilingLightLevel(Sector sector, short lightLevel);
    void SetSectorEffect(Sector sector, SectorEffect effect);
    void SetSectorKillEffect(Sector sector, InstantKillEffect effect);
    void SetSectorDamageSpecial(Sector sector, SectorDamageSpecial? special);
    void SetSectorColorMap(Sector sector, Colormap? colormap);
    void SetSectorFogColor(Sector sector, Color color, float density);
    void SetSectorPlaneAngle(SectorPlane plane, double angleRadians);
    void SetSectorPlaneScale(SectorPlane plane, Vec2D scale);
    void SetSectorGravity(Sector sector, double gravity);
    void SetSectorFriction(Sector sector, double friction);
    void SetSectorSound(Sector sector, ReadOnlySpan<char> sound, float volume);
    void SetEntityPosition(Entity entity, Vec3D pos);
    void SetEntitySound(Entity entity, ReadOnlySpan<char> sound, float volume);
    void PlayStaticSound(Player? player, ReadOnlySpan<char> sound, float volume);
    void SetLineBlockFlags(int lineId, ZDoomLineBlockFlags setFlags, ZDoomLineBlockFlags clearFlags);
    void SetLineBlockFlags(Line line, in LineBlockFlags flags);
    void SetLineSpecial(Line line, ZDoomLineSpecialType type, in SpecialArgs args);
    void ToggleFreeCamMode();
    void SectorInstantKillEffect(Entity entity, InstantKillEffect effect);
    void ResetGametick();
    void EntityTeleported(Entity entity);
    bool PlayLevelMusic(string name, MusicFlags flags = MusicFlags.Loop, Entity? activator = null);
    void FindKeys();
    void FindKeyLines(FindKeyLineOptions options);
    void FindExits();
    bool SetSkillLevel(SkillLevel skill);
    void SetGravity(double gravity);

    Subsector ToSubsector(double x, double y);
    bool GetPickupPlayer(Entity entity, [NotNullWhen(true)] out Player? player);
    bool ShouldSpawn(IThing thing);
    bool ShouldItemStay(Entity entity);
    Player? RespawnPlayer(Player player);
    int KillAllMonsters(int sectorTag);
    Entity? Summon(Entity source, EntityDefinition definition, SummonOptions options);
    void AddEntityScrollAccumulator(Entity entity, double x, double y);
    bool UseAverageScrollCarry();
    bool SectorReturnStop();
    bool CrusherCompat();
    IEnumerable<string> GetPreCacheTextureNames();
    IEnumerable<string> GetPreCacheSoundNames();
    IBspHeuristics? GetBspHeuristics();

    WorldModel ToWorldModel();
    GameFilesModel GetGameFilesModel();
    Player GetCameraPlayer();
    ListenerParams GetListener();
}
