using Helion.Dehacked;
using Helion.Graphics;
using Helion.Graphics.Fonts;
using Helion.Graphics.Palettes;
using Helion.Maps;
using Helion.Render.OpenGL.Renderers.Legacy.World.Shader;
using Helion.Resources.Archives.Entries;
using Helion.Resources.Archives.Iterator;
using Helion.Resources.Archives.Locator;
using Helion.Resources.Data;
using Helion.Resources.Definitions;
using Helion.Resources.Definitions.Animdefs;
using Helion.Resources.Definitions.Boom;
using Helion.Resources.Definitions.Compatibility;
using Helion.Resources.Definitions.Decorate;
using Helion.Resources.Definitions.Fonts.Definition;
using Helion.Resources.Definitions.Id24;
using Helion.Resources.Definitions.Language;
using Helion.Resources.Definitions.Locks;
using Helion.Resources.Definitions.MapInfo;
using Helion.Resources.Definitions.SoundInfo;
using Helion.Resources.Definitions.Texture;
using Helion.Resources.Definitions.Zdoom;
using Helion.Resources.Definitions.ZDoom;
using Helion.Resources.Images;
using Helion.Resources.IWad;
using Helion.Resources.Textures;
using Helion.Util;
using Helion.Util.Bytes;
using Helion.Util.Configs;
using Helion.Util.Configs.Components;
using Helion.Util.Configs.Impl;
using Helion.Util.Extensions;
using Helion.Util.Loggers;
using Helion.World.Entities.Definition;
using Helion.World.Entities.Definition.Composer;
using Helion.World.Entities.Definition.States;
using NLog;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;

namespace Helion.Resources.Archives.Collection;

/// <summary>
/// A collection of archives along with the processed results of all their
/// data.
/// </summary>
public class ArchiveCollection : IResources, IPathResolver
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    public event EventHandler<Archive>? ArchiveLoaded;
    public event EventHandler<Archive>? ArchiveRead;

    public static readonly DataCache StaticDataCache = new();

    public IWadBaseType IWadType { get; private set; } = IWadBaseType.None;
    public Palette Palette => Data.Palette;
    public PaletteColorLookup PaletteColorLookup => Data.PaletteColorLookup;
    public Colormap Colormap => Data.Colormap;
    public IWadInfo IWadInfo => GetIWadInfo();
    public Archive? Assets => m_archives.FirstOrDefault(x => x.ArchiveType == ArchiveType.Assets);
    public Archive? IWad => m_archives.FirstOrDefault(x => x.ArchiveType == ArchiveType.IWAD);
    public IEnumerable<Archive> Archives => m_archives.Where(x => x.ArchiveType == ArchiveType.None);
    public IEnumerable<Archive> AllArchives => m_archives;
    public AnimatedDefinitions Animdefs => Definitions.Animdefs;
    public BoomAnimatedDefinition BoomAnimated => Definitions.BoomAnimated;
    public BoomSwitchDefinition BoomSwitches => Definitions.BoomSwitches;
    public CompatibilityDefinitions Compatibility => Definitions.Compatibility;
    public DecorateDefinitions Decorate => Definitions.Decorate;
    public FontManager Fonts { get; } = new();
    public IResourceTextureManager Textures { get; }
    public ResourceTracker<TextureDefinition> TextureDefinitions => Definitions.Textures;
    public SoundInfoDefinition SoundInfo => Definitions.SoundInfo;
    public LockDefinitions Locks => Definitions.LockDefinitions;
    public LanguageDefinition Language => Definitions.Language;
    public MapInfoDefinition MapInfo => Definitions.MapInfoDefinition;
    public GameInfoDef GameInfo => Definitions.MapInfoDefinition.GameDefinition;
    public EntityFrameTable EntityFrameTable => Definitions.EntityFrameTable;
    public EntityDefinitionComposer EntityDefinitionComposer { get; }
    public TextureManager TextureManager { get; private set; }
    public DataCache DataCache { get; }
    public IImageRetriever ImageRetriever { get; }
    public bool Loaded { get; private set; }
    public static bool StoreImageIndices => true;
    public static bool PaletteColorMode => ShaderVars.PaletteColorMode;
    public IConfig Config => m_config;
    public bool BrightMapFetched;

    public DehackedDefinition? Dehacked => Definitions.DehackedDefinition;
    public ArchiveCollectionEntries Entries = new();
    public DataEntries Data = new();
    public DefinitionEntries Definitions;
    private readonly IArchiveLocator m_archiveLocator;
    private readonly List<Archive> m_archives = new();
    private readonly Dictionary<string, Font?> m_fonts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Config m_config;
    private string? m_lastLoadedMapPath;
    private bool m_lastLoadedMapIsTemp;
    private bool m_initTextureManager;
    private readonly Dictionary<BrightmapLookupCacheKey, BrightmapDefinition?> m_brightmapLookupCache = [];

    public ArchiveCollection(IArchiveLocator archiveLocator, Config config, DataCache dataCache)
    {
        m_archiveLocator = archiveLocator;
        Definitions = new DefinitionEntries(this, config.Compatibility);
        Textures = new ResourceTextureManager(this, config);
        EntityDefinitionComposer = new EntityDefinitionComposer(this);
        ImageRetriever = new ArchiveImageRetriever(this, config.Window.ColorMode.Value == RenderColorMode.Palette);
        TextureManager = new TextureManager(this);
        DataCache = dataCache;
        m_config = config;
    }

    public void InitTextureManager(MapInfoDef mapInfo, bool unitTest = false)
    {
        if (unitTest)
        {
            TextureManager = new TextureManager(this, m_config.Render.CacheSprites, GetSkyTexture(mapInfo), mapInfo, unitTest);
            return;
        }

        if (m_initTextureManager)
        {
            TextureManager.SetSkyTexture(GetSkyTexture(mapInfo));
            TextureManager.MapInit(mapInfo);
            return;
        }

        TextureManager = new TextureManager(this, m_config.Render.CacheSprites, GetSkyTexture(mapInfo), mapInfo, unitTest);
        m_initTextureManager = true;
    }

    private static string GetSkyTexture(MapInfoDef mapInfo)
    {
        if (mapInfo.Sky1.Name != null && mapInfo.Sky1.Name.Length > 0)
            return mapInfo.Sky1.Name ?? Constants.DefaultSkyTextureName;

        return Constants.DefaultSkyTextureName;
    }

    public Entry? FindEntry(string name, ResourceNamespace? priorityNamespace = null)
    {
        return priorityNamespace == null ?
            Entries.FindByName(name) :
            Entries.FindByNamespace(name, priorityNamespace.Value);
    }

    public Entry? FindEntryByPath(string path)
    {
        return Entries.FindByPath(path);
    }

    public IEnumerable<Entry> GetEntriesByNamespace(ResourceNamespace resourceNamespace)
    {
        return Entries.GetAllByNamespace(resourceNamespace);
    }

    public MapEntryCollection? GetMapEntryCollection(string mapName)
    {
        for (int i = m_archives.Count - 1; i >= 0; i--)
        {
            Archive archive = m_archives[i];
            foreach (var mapEntryCollection in new ArchiveMapIterator(archive))
                if (mapEntryCollection.Name.EqualsIgnoreCase(mapName))
                    return mapEntryCollection;
        }

        return null;
    }

    public IMap? FindMap(string mapName, FindMapOptions options = FindMapOptions.Default)
    {
        ClearLastLoadedTempMap();

        string mapPathEquals = $"maps/{mapName}.wad";
        string mapPathEnds = $"/maps/{mapName}.wad";

        for (int i = m_archives.Count - 1; i >= 0; i--)
        {
            Archive archive = m_archives[i];
            Entry? mapEntry = archive.Entries.FirstOrDefault(x => x.Path.FullPath.EndsWithIgnoreCase(mapPathEnds) || x.Path.FullPath.EqualsIgnoreCase(mapPathEquals));

            if (mapEntry != null && ExtractAndLoadEmbeddedMapEntry(mapEntry, mapName, out IMap? map))
            {
                m_lastLoadedMapIsTemp = true;
                SetMapLoaded(map);
                return map;
            }

            foreach (var mapEntryCollection in new ArchiveMapIterator(archive))
            {
                if (!mapEntryCollection.Name.EqualsIgnoreCase(mapName))
                    continue;

                CompatibilityMapDefinition? compat = Definitions.Compatibility.Find(archive, mapName);

                // If we find a map that is corrupt, we want to exit early
                // instead of keep looking since the latest map we find is
                // supposed to override any earlier maps. It would be very
                // confusing to the user in the case where they ask for the
                // most recent map which is corrupt, but then get some
                // earlier map in the pack which is not corrupt.
                map = IMap.Read(archive, mapEntryCollection, compat, (options & FindMapOptions.LoadMapData) != 0);
                if (map != null)
                {
                    m_lastLoadedMapIsTemp = false;
                    SetMapLoaded(map);
                    return map;
                }

                HelionLog.Warn($"Unable to use map {mapName}, it is corrupt");
                return null;
            }
        }

        return null;
    }

    private void ClearLastLoadedTempMap()
    {
        if (!m_lastLoadedMapIsTemp || string.IsNullOrEmpty(m_lastLoadedMapPath))
            return;

        TempFileManager.DeleteFile(m_lastLoadedMapPath);
        m_lastLoadedMapPath = string.Empty;
        m_lastLoadedMapIsTemp = false;
    }

    private void SetMapLoaded(IMap? extractedMap)
    {
        m_lastLoadedMapPath = extractedMap?.ArchivePath ?? string.Empty;
    }

    private bool ExtractAndLoadEmbeddedMapEntry(Entry mapEntry, string mapName, [NotNullWhen(true)] out IMap? map)
    {
        map = null;
        string file = ExtractEmbeddedFile(mapEntry);
        Archive? mapArchive = LoadArchive(file, LoadArchiveOptions.Default);
        if (mapArchive == null)
            return false;

        var mapIterator = new ArchiveMapIterator(mapArchive);
        if (!mapIterator.Any())
        {
            mapArchive.Dispose();
            return false;
        }

        var mapEntryCollection = mapIterator.First();
        CompatibilityMapDefinition? compat = Definitions.Compatibility.Find(mapArchive, mapName);
        map = IMap.Read(mapArchive, mapEntryCollection, compat);
        mapArchive.Dispose();
        return map != null;
    }

    public Font? GetFont(string name)
    {
        if (m_fonts.TryGetValue(name, out Font? font))
            return font;

        FontDefinition? definition = Definitions.Fonts.Get(name);
        if (definition != null)
        {
            Font? bitmapFont = BitmapFont.From(definition, this, m_config.Hud.FontUpscalingFactor);
            m_fonts[name] = bitmapFont;
            return bitmapFont;
        }

        if (Data.TrueTypeFonts.TryGetValue(name, out Font? ttfFont))
        {
            m_fonts[name] = ttfFont;
            return ttfFont;
        }

        return null;
    }

    public Archive? GetArchiveByFileName(string fileName)
    {
        foreach (var archive in m_archives)
            if (Path.GetFileName(archive.FullPath).EqualsIgnoreCase(fileName))
                return archive;
        return null;
    }

    public bool IsDisposed { get; private set; }

    public void Dispose()
    {
        IsDisposed = true;
        foreach (var archive in m_archives)
            archive.Dispose();

        GC.SuppressFinalize(this);
    }

    public bool Load(IEnumerable<string> files, string? iwad = null, bool loadDefaultAssets = true, string? dehackedPatch = null, Archive? iwadOverride = null, bool checkGameConfArchives = false)
    {
        var skipAssetsEntryLoad = false;
        if (Loaded)
        {
            if (!files.Any() && iwad == null)
                return true;

            if (IsAssetsOnly())
                skipAssetsEntryLoad = true;
            else
                ClearArchivesAndData();
        }

        Loaded = true;
        var filePaths = new List<string>(files.Count());
        Archive? iwadArchive = null;

        // If we have nothing loaded, we want to make sure assets.pk3 is
        // loaded before anything else. We also do not want it to be loaded
        // if we have already loaded it.
        if (loadDefaultAssets && m_archives.Count == 0)
        {
            var loadAssets = LoadSpecial(Constants.AssetsFileName, ArchiveType.Assets, LoadArchiveOptions.CalculateMd5 | LoadArchiveOptions.IsBundled);
            if (loadAssets == null)
                return false;

            m_archives.Add(loadAssets);
        }

        if (checkGameConfArchives)
            m_archives.AddRange(LoadGameConfArchives(iwad, files));

        if (iwadOverride != null)
        {
            iwadArchive = iwadOverride;
            m_archives.Add(iwadArchive);
        }
        else if (iwad != null)
        {
            iwadArchive = LoadSpecial(iwad, ArchiveType.IWAD, LoadArchiveOptions.CalculateMd5);
            if (iwadArchive == null)
                return false;

            m_archives.Add(iwadArchive);
        }

        filePaths.AddRange(files);

        foreach (string filePath in filePaths)
        {
            var archive = LoadArchive(filePath, LoadArchiveOptions.CalculateMd5);
            if (archive == null)
                continue;

            m_archives.Add(archive);
        }

        m_archives.AddRange(LoadEmbeddedArchives(m_archives));

        var assetsArchive = m_archives.FirstOrDefault(x => x.ArchiveType == ArchiveType.Assets);
        if (!skipAssetsEntryLoad && assetsArchive != null)
            ProcessAndIndexEntries([assetsArchive]);

        LoadAssetsForIwad(iwadArchive, m_archives);
        ProcessAndIndexEntries(m_archives.Where(x => x.ArchiveType != ArchiveType.Assets));
        IWadType = GetIWadInfo().IWadBaseType;

        // Only apply assets when loading with IWAD/files.
        // This step needs to be skipped on the initial load since we are keeping the assets archive/entries.
        if (loadDefaultAssets && !IsAssetsOnly())
        {
            // Load all definitions - Even if a map doesn't load them there are cases where they are needed (backpack ammo etc)
            EntityDefinitionComposer.LoadAllDefinitions();       
            if (dehackedPatch != null && !LoadDehackedPatch(dehackedPatch))
                return false;            
            ApplyDehackedPatch();
            EntityFrameTable.AddCustomFrames();
            SetCustomKeyColors();

            if (iwad != null || files.Any())
                Definitions.BuildTranslationColorMaps(Data);
        }

        return true;
    }

    private void ClearArchivesAndData()
    {
        foreach (var archive in m_archives)
            archive.Dispose();
        m_archives.Clear();

        Entries = new();
        Data = new();
        Definitions = new(this, m_config.Compatibility);
    }

    private bool IsAssetsOnly() => m_archives.Count == 1 && m_archives[0].ArchiveType == ArchiveType.Assets;

    private bool LoadDehackedPatch(string dehackedPatch)
    {
        try
        {
            Definitions.ParseDehackedPatch(File.ReadAllText(dehackedPatch));
            return true;
        }
        catch (IOException)
        {
            HelionLog.Error($"Unable to open dehacked patch {dehackedPatch}");
            return false;
        }
    }

    private void SetCustomKeyColors()
    {
        var keyDefs = EntityDefinitionComposer.GetKeyDefinitions();
        for (int i = 0; i < keyDefs.Count; i++)
        {
            var keyDef = keyDefs[i];
            if (!Definitions.LockDefinitions.TryGetLockDef(keyDef.Name, out var lockDef))
                continue;

            var image = ImageRetriever.GetOnly(keyDef.Properties.Inventory.Icon, ResourceNamespace.Undefined);
            if (image == null)
                continue;

            lockDef.KeyImageColor = image.GetAverageColor();
        }
    }

    /// <summary>
    /// Adds required resource WADs to the WAD list
    /// if a GAMECONF is present in the specified WADs
    /// </summary>
    private List<Archive> LoadGameConfArchives(string? iwad, IEnumerable<string> pwads)
    {
        List<string> wads = [];
        if (iwad != null)
            wads.Add(iwad);
        wads.AddRange(pwads);

        // parse GAMECONFs in the specified WADs
        GameConfDefinition gameConfDef = new();
        foreach (string wad in wads)
        {
            Archive? archive = LoadArchive(wad, LoadArchiveOptions.IgnoreLoadEvent | LoadArchiveOptions.IgnoreError);
            var entry = archive?.GetEntryByName("GAMECONF");
            if (entry != null)
                gameConfDef.Parse(entry);
        }

        // add whichever archives are needed
        List<Archive> gameConfArchives = [];
        if (gameConfDef.Data?.Executable == GameConfConstants.Executable.Id24)
        {
            const string Id24ResName = "id24res.wad";
            Archive? id24ResArchive = LoadArchive(Id24ResName, LoadArchiveOptions.CalculateMd5);
            if (id24ResArchive == null)
                HelionLog.Error($"Unable to open {Id24ResName} for ID24 config");
            else
                gameConfArchives.Add(id24ResArchive);

            if (Assets != null)
            {
                Definitions.LoadDecorate(Assets, "Decorate/DoomDecorateId24.txt");
                Definitions.LoadMapInfo(Assets, "MapInfo/DoomId24.txt");
            }
        }
        return gameConfArchives;
    }

    private List<Archive> LoadEmbeddedArchives(List<Archive> archives)
    {
        // Loads all embedded wad files, with the exception of wads in a maps/ directory.
        List<string> files = new();
        List<Archive> embeddedArchives = new();
        foreach (var archive in archives)
        {
            if (archive is Wad)
                continue;

            var entries = archive.Entries.Where(x => ShouldExtractWadEntry(archives, x));
            if (!entries.Any())
                continue;

            ExtractEmbeddedFiles(files, entries);
            LoadEmbeddedFiles(files, embeddedArchives, archive);

            files.Clear();
        }

        return embeddedArchives;
    }

    private void LoadEmbeddedFiles(List<string> files, List<Archive> embeddedArchives, Archive archive)
    {
        foreach (string file in files)
        {
            Archive? newArchive = LoadArchive(file, LoadArchiveOptions.Default);
            if (newArchive == null)
                continue;

            newArchive.ExtractedFrom = archive;
            embeddedArchives.Add(newArchive);
        }
    }

    private static bool ShouldExtractWadEntry(List<Archive> archives, Entry entry)
    {
        if (!entry.Path.FullPath.EndsWithIgnoreCase(".wad"))
            return false;

        if (IsEntryInFolder(entry, "maps"))
            return false;

        if (IsEntryInFolder(entry, "autoload"))
        {
            foreach (var archive in archives)
            {
                if (IsEntryInFolder(entry, Path.GetFileName(archive.FullPath)))
                    return true;
            }

            return false;
        }

        return true;
    }

    private static bool IsEntryInFolder(Entry entry, string folder)
    {
        string folderPath = folder + "/";
        string path = entry.Path.FullPath;
        if (path.StartsWithIgnoreCase(folderPath))
            return true;

        if (!path.AsSpan().GetLastFolder(out var lastFolder))
            return false;

        return lastFolder.Equals(folder, StringComparison.OrdinalIgnoreCase);
    }

    private static void ExtractEmbeddedFiles(List<string> files, IEnumerable<Entry> entries)
    {
        foreach (var entry in entries)
            files.Add(ExtractEmbeddedFile(entry));
    }

    private static string ExtractEmbeddedFile(Entry entry)
    {
        if (entry.IsDirectFile())
            return entry.Path.FullPath;

        string file = TempFileManager.GetFile();
        entry.ExtractToFile(file);
        return file;
    }

    private IWadInfo GetIWadInfo()
    {
        return IWad?.IWadInfo ?? IWadInfo.DefaultIWadInfo;
    }

    public void ApplyDehackedPatch()
    {
        if (Definitions.DehackedDefinition != null)
        {
            Definitions.DehackedDefinition.LoadActorDefinitions(EntityDefinitionComposer);
            var dehackedApplier = new DehackedApplier(Definitions, Definitions.DehackedDefinition);
            dehackedApplier.Apply(Definitions.DehackedDefinition, Definitions, EntityDefinitionComposer);

            foreach (var ammo in Definitions.DehackedDefinition.AmmoNames)
                EntityDefinitionComposer.GetByName(ammo)?.Properties.Inventory.IgnoreAmmoDroppedModifier = true;
            foreach (var ammo in Definitions.DehackedDefinition.AmmoDoubleNames)
                EntityDefinitionComposer.GetByName(ammo)?.Properties.Inventory.IgnoreAmmoDroppedModifier = true;

            Definitions.DehackedDefinition.FinalizeData();
        }

        // Frame states need vanilla index mapped for weapon state mapping from the retro brightmaps definitions
        if (Definitions.RetroBrightmapsDefinition != null && Dehacked == null)
            DehackedApplier.ApplyVanillaIndex(new(), Definitions.EntityFrameTable);
    }

    private Archive? LoadSpecial(string file, ArchiveType archiveType, LoadArchiveOptions options)
    {
        Archive? archive = LoadArchive(file, options);
        if (archive == null)
            return null;

        archive.ArchiveType = archiveType;
        return archive;
    }

    private Archive? LoadArchive(string filePath, LoadArchiveOptions options)
    {
        var archive = m_archiveLocator.Locate(filePath, options.ToArchiveLocatorOptions());
        if (archive == null)
            return null;

        if ((options & LoadArchiveOptions.CalculateMd5) != 0)
        {
            string? md5 = Files.CalculateMD5(archive.Path.FullPath);
            if (md5 != null)
                archive.MD5 = md5;
        }

        if ((options & LoadArchiveOptions.IgnoreLoadEvent) == 0)
            ArchiveLoaded?.Invoke(this, archive);
        else
            ArchiveRead?.Invoke(this, archive);

        return archive;
    }

    private void ProcessAndIndexEntries(IEnumerable<Archive> archives)
    {
        foreach (var archive in archives)
        {
            foreach (var entry in archive.Entries)
            {
                Entries.Track(entry);
                Data.Read(entry);
            }

            Definitions.Track(archive);
        }

        Definitions.Finalize(this);
    }

    private void LoadAssetsForIwad(Archive? iwadArchive, List<Archive> archives)
    {
        if (iwadArchive == null)
            return;

        var assetsArchive = archives.FirstOrDefault(x => x.ArchiveType == ArchiveType.Assets);
        if (assetsArchive == null)
            return;

        if (assetsArchive.ArchiveType == ArchiveType.Assets && GetIWadInfo(iwadArchive, archives, out var iwadInfo))
        {
            Definitions.LoadMapInfo(assetsArchive, iwadInfo.MapInfoResource);
            Definitions.LoadDecorate(assetsArchive, iwadInfo.DecorateResource);
        }
    }

    private static bool GetIWadInfo(Archive? iwadArchive, List<Archive> archives, [NotNullWhen(true)] out IWadInfo? info)
    {
        // Check for special cases like NERVE.wad (No Rest for the Living)
        info = GetSpecialPwadInfo(iwadArchive, archives);
        if (info != null)
        {
            if (iwadArchive != null)
                iwadArchive.IWadInfo = info;
            return true;
        }

        if (iwadArchive != null)
        {
            iwadArchive.IWadInfo = IWadInfo.GetIWadInfo(iwadArchive.FullPath);
            // If check failed on file MD5/filename then try to determine by archive contents
            if (iwadArchive.IWadInfo == IWadInfo.DefaultIWadInfo)
                iwadArchive.IWadInfo = IWadInfo.GetIWadInfo(iwadArchive);
            info = iwadArchive.IWadInfo;
            return true;
        }

        info = null;
        return false;
    }

    private static IWadInfo? GetSpecialPwadInfo(Archive? iwadArchive, List<Archive> archives)
    {
        foreach (var archive in archives)
        {
            if (archive == iwadArchive)
                continue;

            var info = IWadInfo.GetIWadInfo(archive.FullPath, IWadInfoOptions.IncludePwadAddOn);
            if (info != IWadInfo.DefaultIWadInfo)
                return info;
        }

        return null;
    }

    /// <summary>
    /// ID24 GAMECONF is allowed to define an IWAD and additional PWADs.
    /// If an IWAD is specified, it will override any previously specified one.
    /// PWADs added by PWADs are placed before the PWAD that added them.
    /// </summary>
    public (string? iwad, List<string> pwads) GetWadsFromGameConfs(string? originalIwad, List<string> originalPwads)
    {
        string? iwad = originalIwad;
        List<string> pwads = [];

        GameConfDefinition parser = new();
        void ApplyWadsFromWadGameConf(string wad)
        {
            using var archive = LoadArchive(wad, LoadArchiveOptions.IgnoreError);
            var entry = archive?.GetEntryByName("GAMECONF");
            if (entry == null)
                return;
            parser.Data = null;
            parser.Parse(entry);
            if (parser.Data == null)
                return;
            // assume that referenced PWADs are in the same directory before
            // falling back to other search paths, the spec isn't clear here
            string? wadDir = Path.GetDirectoryName(wad);
            if (parser.Data.Iwad != null)
            {
                // don't replace an iwad by the same name, so that users can specify a version if they want
                string? previousIwadName = Path.GetFileName(iwad);
                if (previousIwadName == null || !parser.Data.Iwad.EqualsIgnoreCase(previousIwadName))
                {
                    string? locatedIwad = LocateReferencedWad(parser.Data.Iwad, wadDir);
                    if (locatedIwad != null)
                        iwad = locatedIwad;
                }
            }
            if (parser.Data.Pwads != null)
            {
                foreach (string pwad in parser.Data.Pwads)
                {
                    string? locatedPwad = LocateReferencedWad(pwad, wadDir);
                    if (locatedPwad != null)
                        pwads.Add(locatedPwad);
                }
            }
        }

        if (originalIwad != null)
        {
            ApplyWadsFromWadGameConf(originalIwad);
        }
        foreach (string pwad in originalPwads)
        {
            pwads.Add(pwad);
            ApplyWadsFromWadGameConf(pwad);
        }

        return (iwad, pwads);
    }

    string? LocateReferencedWad(string wadName, string? referencingWadPath)
    {
        // first check in the same folder
        var siblingPath = Path.Join(referencingWadPath, wadName);
        if (Path.Exists(siblingPath))
            return siblingPath;
        // check in other search paths
        else
        {
            string? otherPath = m_archiveLocator.LocateWithoutLoading(wadName, ArchiveLocatorOptions.Default);
            if (otherPath != null)
                return otherPath;
        }
        return null;
    }

    public BrightmapDefinition? GetBrightmapFor(string textureName, ResourceNamespace textureNamespace)
    {
        if (m_brightmapLookupCache.TryGetValue(new BrightmapLookupCacheKey(textureName, textureNamespace), out var cached))
        {
            BrightMapFetched = BrightMapFetched || cached != null;
            return cached;
        }

        var bmapsDef = Definitions.GldefsDefinition.BrightMaps;
        var brightmapsOfType = textureNamespace switch
        {
            ResourceNamespace.Flats => bmapsDef.Flats,
            ResourceNamespace.Sprites => bmapsDef.Sprites,
            ResourceNamespace.Textures => bmapsDef.Textures,
            _ => null
        };

        // brightmaps can optionally apply to only an IWAD or specific WAD
        var sourceWad = Entries.FindByNamespace(textureName, textureNamespace, noFallback: true)?.Parent;
        bool sourceIsIwad = sourceWad?.ArchiveType == ArchiveType.IWAD;
        string? sourceWadHash = sourceWad?.MD5;

        var brightmap = brightmapsOfType?.FirstOrDefault(x => (
            x.TargetTexture.EqualsIgnoreCase(textureName)
            && (
                (!x.IwadOnly && x.SpecificWadMd5 == null)
                || (x.IwadOnly && sourceIsIwad)
                || (x.SpecificWadMd5 == sourceWadHash)
            )
        ));
        if (brightmap == null && bmapsDef.Auto.TryGetValue(textureName, out var val))
            brightmap = val;

        BrightMapFetched = BrightMapFetched || brightmap != null;
        m_brightmapLookupCache[new BrightmapLookupCacheKey(textureName, textureNamespace)] = brightmap;
        return brightmap;
    }

    public BrightmapDefinition? CreateBrightmap(Image image, string name, ResourceNamespace resourceNamespace, bool[] fullBrightLookup, bool addToDictionary = true)
    {
        var key = new BrightmapLookupCacheKey(name, resourceNamespace);
        if (addToDictionary && m_brightmapLookupCache.TryGetValue(key, out var brightmapDefinition))
            return brightmapDefinition;

        var brightmapImage = BrightmapCreator.Create(image, fullBrightLookup);
        ImageRetriever.Add(name, ResourceNamespace.Brightmaps, brightmapImage);

        var brightmap = new BrightmapDefinition()
        {
            TargetTexture = name,
            BrightmapName = name,
            IsFullPath = false
        };

        if (addToDictionary)
            m_brightmapLookupCache[key] = brightmap;
        return brightmap;
    }

    public bool TryGetWeaponFullBrightLookup(EntityFrame frame, string spriteName, [NotNullWhen(true)] out BrightmapDefinition? brightmap)
    {
        if (Definitions.RetroBrightmapsDefinition == null)
        {
            brightmap = null;
            return false;
        }

        return Definitions.RetroBrightmapsDefinition.TryGetWeaponFullBrightDefinition(this, frame.VanillaIndex, spriteName, out brightmap);
    }
}
