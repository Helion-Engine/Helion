using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Helion.Layer.Consoles;
using Helion.Layer.Images;
using Helion.Layer.IwadSelection;
using Helion.Resources.Archives;
using Helion.Resources.Definitions;
using Helion.Resources.Definitions.Compatibility;
using Helion.Resources.Definitions.Id24;
using Helion.Resources.Definitions.MapInfo;
using Helion.Resources.IWad;
using Helion.Util;
using Helion.Util.CommandLine;
using Helion.Util.Configs.Components;
using Helion.Util.Consoles;
using Helion.World;
using Helion.World.Util;

namespace Helion.Client;

public partial class Client
{
    private readonly List<IWadPath> m_installedIwads = [];
    private string? m_iwad;
    private List<string> m_pwads = [];
    private bool m_wadListTransformed;

    private async Task Initialize()
    {
        try
        {
            m_archiveCollection.Load([]);
            m_layerManager.Remove(m_layerManager.LoadingLayer);
            LoadingLayer loadingLayer = new(m_archiveCollection, m_config, "Loading files...");
            m_layerManager.Add(loadingLayer);

            // pull iwad from command line, or if there's only one installed, fall back to that
            if (m_iwad == null && m_installedIwads.Count == 0)
                await Task.Run(FindInstalledIWads);
            m_iwad ??= GetIwad(m_installedIwads);

            // transform WAD list per GAMECONF spec
            if (!m_wadListTransformed)
            {
                var (iwad, pwads) = m_archiveCollection.GetWadsFromGameConfs(m_iwad, m_commandLineArgs.Files);
                m_iwad = iwad;
                m_pwads = pwads;
                m_wadListTransformed = true;
            }

            if (m_iwad == null)
            {
                ShowIWadSelection();
                return;
            }

            var status = await Task.Run(LoadFiles);
            if (status == LoadFileStatus.IWadFail)
            {
                m_archiveCollection.Load([]);
                ShowIWadSelection();
                return;
            }

            m_layerManager.Remove(m_layerManager.LoadingLayer);
            if (status != LoadFileStatus.Success)
            {
                ShowConsole();
                return;
            }

            if (m_commandLineArgs.Skill.HasValue)
                SetSkill(m_commandLineArgs.Skill.Value);

            m_config.Game.NoMonsters.Set(m_commandLineArgs.NoMonsters);
            m_config.Game.LevelStat.Set(m_commandLineArgs.LevelStat);
            m_config.Game.FastMonsters.Set(m_commandLineArgs.SV_FastMonsters);
            m_config.Game.PistolStart.Set(m_commandLineArgs.PistolStart);
            m_config.Game.SoloNet.Set(m_commandLineArgs.SoloNet);
            m_config.Audio.ExtraSoundTrack.OptionDisabled = m_archiveCollection.Definitions.Id24TrackInfoDefinition.TrackInfoData.Count == 0;

            ApplyFeatureSet();

            if (m_commandLineArgs.LevelStat)
                ClearStatsFile();

            m_window.Renderer.StatusBarRenderer.Init();

            HandleDiscord(m_config.Game.DiscordIntegration);
            m_config.Game.DiscordIntegration.OnChanged += (s, enabled) => HandleDiscord(enabled);

            if (m_commandLineArgs.LoadGame != null)
            {
                ConsoleCommandEventArgs args = new($"load \"{m_commandLineArgs.LoadGame}\"");
                CommandLoadGame(args);
            }
            else
            {
                var loadedMap = CheckLoadMap();
                if (!loadedMap)
                {
                    m_layerManager.Remove(m_layerManager.IwadSelectionLayer);
                    m_layerManager.Add(new TitlepicLayer(m_layerManager, m_archiveCollection, m_audioSystem));
                }
            }
        }
        catch (Exception e)
        {
            HandleFatalException(e);
        }
    }

    private void ShowIWadSelection()
    {
        IwadSelectionLayer selectionlayer = new(m_config, m_installedIwads);
        selectionlayer.OnIwadSelected += IwadSelection_OnIwadSelected;
        m_layerManager.Add(selectionlayer);
        m_layerManager.Remove(m_layerManager.LoadingLayer);
    }

    private void FindInstalledIWads()
    {
        var iwadLocator = IWadLocator.CreateDefault(m_pathsManager, m_config);
        m_installedIwads.AddRange(iwadLocator.Locate());
    }

    private async void IwadSelection_OnIwadSelected(object? sender, IwadSelection selection)
    {
        m_iwad = selection.IWad;
        if (!string.IsNullOrEmpty(selection.PWad))
            m_pwads.Add(selection.PWad);
        m_layerManager.Remove(m_layerManager.IwadSelectionLayer);
        await Initialize();
    }

    private LoadFileStatus LoadFiles()
    {
        m_archiveCollection.ArchiveLoaded += ArchiveCollection_ArchiveLoaded;
        m_archiveCollection.ArchiveRead += ArchiveCollection_ArchiveRead;
        var status = HandleArchiveLoad();
        m_archiveCollection.ArchiveLoaded -= ArchiveCollection_ArchiveLoaded;
        m_archiveCollection.ArchiveRead -= ArchiveCollection_ArchiveRead;
        m_filesLoaded = status == LoadFileStatus.Success;
        return status;
    }

    private LoadFileStatus HandleArchiveLoad()
    {
        if (!m_archiveCollection.Load(m_pwads, m_iwad, dehackedPatch: m_commandLineArgs.DehackedPatch, checkGameConfArchives: true))
        {
            if (m_archiveCollection.Assets == null)
                ShowFatalError($"Failed to load {Constants.AssetsFileName}.");
            else if (m_archiveCollection.IWad == null)
                return LoadFileStatus.IWadFail;
            else
                ShowFatalError("Failed to load files.");
            return LoadFileStatus.Fail;
        }

        return LoadFileStatus.Success;
    }

    private void ArchiveCollection_ArchiveRead(object? sender, Archive archive)
    {
        Log.Info($"Reading {archive.FullPath}");
    }

    private void ArchiveCollection_ArchiveLoaded(object? sender, Archive archive)
    {
        Log.Info($"Loaded {archive.FullPath} [{archive.MD5}]");
    }

    private bool CheckLoadMap()
    {
        bool loadedMap = false;
        bool tryLoadMap = m_commandLineArgs.Map != null || m_commandLineArgs.Warp != null;

        if (m_commandLineArgs.PlayDemo != null &&
            TryCreateDemoPlayer(m_commandLineArgs.PlayDemo, out m_demoPlayer))
        {
            // Check if a specific map was loaded. If not load the first map in the demo file.
            if (!tryLoadMap && m_demoModel != null && m_demoModel.Maps.Count > 0)
            {
                loadedMap = true;
                LoadMap(m_demoModel.Maps[0].Map);
            }
        }

        if (m_commandLineArgs.Map != null)
        {
            loadedMap = true;
            LoadMap(m_commandLineArgs.Map, m_commandLineArgs);
        }
        else if (m_commandLineArgs.Warp != null &&
            MapWarp.GetMap(m_commandLineArgs.Warp, m_archiveCollection, out MapInfoDef? mapInfoDef))
        {
            loadedMap = true;
            LoadMap(mapInfoDef.MapName, m_commandLineArgs);
        }

        return loadedMap;
    }

    private string? GetIwad(List<IWadPath> iwads)
    {
        if (m_commandLineArgs.Iwad != null)
            return m_commandLineArgs.Iwad;

        // Only return if one is found, otherwise show the iwad selector
        if (iwads.Count == 1)
            return iwads[0].Path;

        return null;
    }

    /// <summary>
    /// Sets features/compatibility from GAMECONF, COMPLVL, and OPTIONS
    /// </summary>
    private void ApplyFeatureSet()
    {
        var gameConfDef = m_archiveCollection.Definitions.GameConfDefinition;
        var compLevelDef = m_archiveCollection.Definitions.CompLevelDefinition;
        var optionsDef = m_archiveCollection.Definitions.OptionsDefinition;

        // proxy gameconf executable to complvl for now
        if (gameConfDef.Data?.Executable != null)
        {
            compLevelDef.CompLevel = gameConfDef.Data.Executable switch
            {
                GameConfConstants.Executable.Doom1_9 => CompLevel.Vanilla,
                GameConfConstants.Executable.LimitRemoving => CompLevel.Vanilla,
                GameConfConstants.Executable.BugFixed => CompLevel.Vanilla,
                GameConfConstants.Executable.Boom2_02 => CompLevel.Boom,
                GameConfConstants.Executable.Complevel9 => CompLevel.Boom,
                GameConfConstants.Executable.Mbf => CompLevel.Mbf,
                GameConfConstants.Executable.Mbf21 => CompLevel.Mbf21,
                GameConfConstants.Executable.Mbf21Ex => CompLevel.Mbf21,
                GameConfConstants.Executable.Id24 => CompLevel.Mbf21,
                _ => compLevelDef.CompLevel
            };
        }

        if (m_commandLineArgs.CompLevel != null)
        {
            m_config.Compatibility.SessionCompatLevel.Set(m_commandLineArgs.CompLevel, false, false);
            compLevelDef.CompLevel = m_config.Compatibility.SessionCompatLevel.Value;
        }

        // apply complevel
        compLevelDef.Apply(m_config);

        // apply any granular options - use gameconf's if present, otherwise use options lump
        // TODO: gameconf's options care about the executable level,
        // should a regular options lump care about the compatlvl?
        var compat = m_config.Compatibility;
        OptionsModel options = gameConfDef.Data?.Options ?? optionsDef.Data;
        if (options.OptionEnabled(OptionsConstants.Comp.Pain, compLevelDef.CompLevel))
            compat.PainElementalLostSoulLimit.Set(true, writeToConfig: false);
        if (options.OptionEnabled(OptionsConstants.Comp.Stairs, compLevelDef.CompLevel))
            compat.Stairs.Set(true, writeToConfig: false);
        if (options.OptionEnabled(OptionsConstants.Comp.Vile, compLevelDef.CompLevel))
            compat.VileGhosts.Set(true, writeToConfig: false);

        var id24skies = m_archiveCollection.Definitions.Id24SkyDefinition.Data.Skies ?? [];
        var id24mapping = m_archiveCollection.Definitions.Id24SkyDefinition.Data.FlatMapping ?? [];
        if ((id24skies.Count > 0 || id24mapping.Count > 0) && m_config.Render.SkyMode != SkyRenderMode.Vanilla)
        {
            m_config.Render.SkyMode.Set(SkyRenderMode.Vanilla, writeToConfig: false);
            Log.Info("SKYDEFS: Sky render mode set to vanilla");
        }
    }

    private MapInfoDef? GetDefaultMap()
    {
        if (m_archiveCollection.Definitions.MapInfoDefinition.MapInfo.Episodes.Count == 0)
        {
            Log.Error("No episodes defined.");
            return null;
        }

        var mapInfo = m_archiveCollection.Definitions.MapInfoDefinition.MapInfo;
        string startMapName = mapInfo.Episodes[0].StartMap;
        return mapInfo.GetStartMapOrDefault(m_archiveCollection, startMapName);
    }

    private void SetSkill(int value)
    {
        if (value > 0 && value < 6)
            m_config.Game.Skill.Set((Maps.Shared.SkillLevel)value);
        else
            Log.Info($"Invalid skill level: {value}");
    }

    private void LoadMap(string mapName, CommandLineArgs? args = null)
    {
        QueueLoadMap(GetMapInfo(mapName), null, null, OnLoadMapCommandComplete, args, LevelChangeEvent.Default);
    }

    private void OnLoadMapCommandComplete(object? value)
    {
        CommandLineArgs? args = value as CommandLineArgs;
        if (m_layerManager.WorldLayer == null && m_layerManager.ConsoleLayer != null)
        {
            ConsoleLayer layer = new(m_archiveCollection.GameInfo.TitlePage, m_config, m_console, m_consoleCommands, m_clipboard);
            m_layerManager.Add(layer);
        }

        if (args == null || m_layerManager.WorldLayer == null)
            return;

        var world = m_layerManager.WorldLayer.World;
        if (args.Cheats != null)
        {
            var player = m_layerManager.WorldLayer.World.Player;
            foreach (string cheatCmd in args.Cheats)
                world.CheatManager.HandleCommand(player, cheatCmd);
        }

        if (args.SetPosition != null)
            world.SetEntityPosition(world.Player, args.SetPosition.Value);

        if (args.SetAngle != null)
        {
            world.Player.AngleRadians = MathHelper.ToRadians(args.SetAngle.Value);
            world.Player.ResetInterpolation();
        }

        if (args.SetPitch != null)
        {
            world.Player.PitchRadians = MathHelper.ToRadians(args.SetPitch.Value);
            world.Player.ResetInterpolation();
        }
    }

    private void HandleDiscord(bool enabled)
    {
        m_discord.SetEnabled(enabled);
        if (enabled)
            m_discord.UpdateRichPresence(GetCurrentGameName(), GetCurrentMapName());
    }
}
