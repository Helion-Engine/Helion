using Helion.Geometry.Boxes;
using Helion.Layer.EndGame;
using Helion.Layer.Transition;
using Helion.Layer.Worlds;
using Helion.Maps;
using Helion.Maps.Bsp.Zdbsp;
using Helion.Models;
using Helion.Render.OpenGL.Shared;
using Helion.Resources.Archives.Collection;
using Helion.Resources.Definitions;
using Helion.Resources.Definitions.MapInfo;
using Helion.Util;
using Helion.Util.Configs.Components;
using Helion.Util.Configs.Impl;
using Helion.Util.Configs.Values;
using Helion.Util.Consoles;
using Helion.Util.Consoles.Commands;
using Helion.Util.Extensions;
using Helion.Util.Loggers;
using Helion.Util.Parser;
using Helion.Util.Profiling.Timers;
using Helion.Util.RandomGenerators;
using Helion.World;
using Helion.World.Cheats;
using Helion.World.Entities.Definition;
using Helion.World.Entities.Inventories;
using Helion.World.Entities.Players;
using Helion.World.Save;
using Helion.World.Util;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Helion.Client;

public partial class Client
{
    private const string StatFile = "levelstat.txt";

    private readonly List<Tuple<Action<ConsoleCommandEventArgs>, ConsoleCommandEventArgs>> m_tickCommands = [];
    private GlobalData m_globalData = new();
    private readonly Zdbsp m_zdbsp = new();
    private WorldModel? m_lastWorldModel;
    private bool m_isSecretExit;
    private IConfigValue? m_configValueFromConsole;
    private LevelChangeEvent m_levelChangeEvent = LevelChangeEvent.Default;

    private string m_lastMapName = string.Empty;
    private IMap? m_lastLoadedMap;

    [ConsoleCommand("summon", "Summon entity by name")]
    private void Summon(ConsoleCommandEventArgs args)
    {
        if (args.Args.Count < 1)
            return;

        Summon(args.Args[0], SummonOptions.Default);
    }

    [ConsoleCommand("summonfriend", "Summon friendly entity by name")]
    private void SummonFriend(ConsoleCommandEventArgs args)
    {
        if (args.Args.Count < 1)
            return;

        Summon(args.Args[0], SummonOptions.Friend);
    }

    [ConsoleCommand("summonmbf", "Summon friendly entity by name")]
    private void SummonMbf(ConsoleCommandEventArgs args)
    {
        SummonFriend(args);
    }

    [ConsoleCommand("summonfoe", "Summon enemy entity by name")]
    private void SummonFoe(ConsoleCommandEventArgs args)
    {
        if (args.Args.Count < 1)
            return;

        Summon(args.Args[0], SummonOptions.Foe);
    }

    [ConsoleCommand("summonstatic", "Summon entity by name. Projectiles float.")]
    private void SummonStatic(ConsoleCommandEventArgs args)
    {
        if (args.Args.Count < 1)
            return;

        Summon(args.Args[0], SummonOptions.Static);
    }

    private void Summon(string name, SummonOptions options)
    {
        if (m_layerManager.WorldLayer == null)
            return;

        var world = m_layerManager.WorldLayer.World;
        var def = world.EntityManager.DefinitionComposer.GetByName(name);
        if (def == null)
        {
            Log.Info($"No entity named '{name}'");
            return;
        }

        world.Summon(world.Player, def, options);
    }

    [ConsoleCommand("setpos", "Sets the player's position (x y z). Ex setpos 100 100 0")]
    private void SetPosition(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer == null)
            return;

        if (args.Args.Count < 3)
            return;

        if (!Parsing.TryParseDouble(args.Args[0], out var x) || !Parsing.TryParseDouble(args.Args[1], out var y) || !Parsing.TryParseDouble(args.Args[2], out var z))
            return;

        m_layerManager.WorldLayer.World.SetEntityPosition(m_layerManager.WorldLayer.World.Player, (x, y, z));
        m_layerManager.Remove(m_layerManager.ConsoleLayer);
    }

    [ConsoleCommand("restart", "Restarts the application.")]
    private void Restart(ConsoleCommandEventArgs args)
    {
        ExecuteRestart();
    }

    private void ExecuteRestart()
    {
        // Note:  We might also want to use the current working directory when restarting, in case it
        // is not the same directory the executable is in.  That seems like a less likely case because
        // the single-file published version of this application doesn't really like being run from
        // a different working directory.
        string executablePath = Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;

        if (!File.Exists(executablePath))
        {
            Log.Error("Application not found.");
            return;
        }

        if (m_config is FileConfig fileConfig)
            fileConfig.Write();

        m_commandLineArgs.OriginalArgs = [.. m_commandLineArgs.OriginalArgs, "+restarted"];

        Process.Start(executablePath, m_commandLineArgs.OriginalArgs);
        Environment.Exit(0);
    }

    [ConsoleCommand(Constants.ConsoleCommands.Commands, "Lists all available commands.")]
    private void CommandListCommands(ConsoleCommandEventArgs args)
    {
        var commands = GetAllCommands();
        foreach (var command in commands)
            HelionLog.Info(command);
    }

    [ConsoleCommand("search", "Lists all available commands.")]
    private void SearchCommands(ConsoleCommandEventArgs args)
    {
        if (args.Args.Count == 0)
            return;

        var commands = GetAllCommands().Where(x => x.Contains(args.Args[0], StringComparison.OrdinalIgnoreCase));
        if (!commands.Any())
        {
            Log.Warn("No commands found");
            return;
        }

        foreach (var command in commands)
            HelionLog.Info(command);
    }

    private IEnumerable<string> GetAllCommands()
    {
        foreach ((string command, _) in m_consoleCommands
            .Where(cmd => cmd.data.Action.Method.Name != nameof(ConsoleCommands.NotImplemented))
            .OrderBy(x => x.command))
            yield return command;

        foreach (ICheat cheat in CheatManager.Cheats.OrderBy(x => x.ConsoleCommand))
            if (cheat.ConsoleCommand != null)
                yield return cheat.ConsoleCommand;

        foreach (string path in m_config.GetComponents().Keys.OrderBy(x => x))
            yield return path;
    }

    [ConsoleCommand("demo.stop", "Stops the current demo.")]
    private void DemoStop(ConsoleCommandEventArgs args)
    {
        if (m_demoPlayer == null)
            return;

        m_demoPlayer.Stop();

        if (m_layerManager.WorldLayer == null)
            return;

        m_layerManager.WorldLayer.StopPlaying();
        m_demoPlayer.Dispose();
        m_demoPlayer = null;
    }

    [ConsoleCommand("demo.advanceticks", "Advances the demo forward.")]
    [ConsoleCommandArg("ticks", "The number of seconds to advance the demo.")]
    private void DemoAdvanceTicks(ConsoleCommandEventArgs args)
    {
        if (args.Args.Count == 0 || !int.TryParse(args.Args[0], out int advanceAmount))
            return;

        AdvanceDemo(advanceAmount);
    }

    [ConsoleCommand("demo.advance", "Advances the demo forward.")]
    [ConsoleCommandArg("seconds", "The number of seconds to advance the demo.")]
    private void DemoAdvance(ConsoleCommandEventArgs args)
    {
        if (args.Args.Count == 0 || !int.TryParse(args.Args[0], out int advanceAmount))
            return;

        AdvanceDemo(advanceAmount * (int)Constants.TicksPerSecond);
    }


    [ConsoleCommand("mark.add", "Mark current spot in automap.")]
    private void CommandMark(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer == null)
            return;

        var world = m_layerManager.WorldLayer.World;
        world.EntityManager.Create("MapMarker", m_layerManager.WorldLayer.World.GetCameraPlayer().Position + RenderInfo.LastAutomapOffset.Double.To3D(0));
        HelionLog.Info($"Added a map marker.");
    }

    [ConsoleCommand("mark.remove", "Removes map markers within a 128 radius.")]
    private void CommandRemoveMark(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer == null)
            return;

        int removedCount = 0;
        var world = m_layerManager.WorldLayer.World;
        var box = new Box2D(world.GetCameraPlayer().Position.XY + RenderInfo.LastAutomapOffset.Double, 128);
        var entity = world.EntityManager.Head;
        while (entity != null)
        {
            var nextEntity = entity.Next;
            if (entity.Definition.EditorId == (int)EditorId.MapMarker && entity.Overlaps2D(box))
            {
                world.EntityManager.Destroy(entity);
                removedCount++;
            }
            entity = nextEntity;
        }
        if (removedCount > 0)
            HelionLog.Info($"Removed {removedCount} nearby map marker{(removedCount > 1 ? "s" : "")}.");
        else
            HelionLog.Info($"No nearby map markers to remove.");

    }

    [ConsoleCommand("mark.clear", "Removes all map markers.")]
    private void CommandClearMarks(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer == null)
            return;

        int removedCount = 0;
        var world = m_layerManager.WorldLayer.World;
        var entity = world.EntityManager.Head;
        while (entity != null)
        {
            var nextEntity = entity.Next;
            if (entity.Definition.EditorId == (int)EditorId.MapMarker)
            {
                world.EntityManager.Destroy(entity);
                removedCount++;
            }
            entity = nextEntity;
        }
        if (removedCount > 0)
            HelionLog.Info($"Removed all {removedCount} map markers.");
        else
            HelionLog.Info($"No map markers to remove.");
    }

    [ConsoleCommand("findkeys", "Finds all keys in the automap.")]
    private void CommandFindKey(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer == null)
            return;

        m_layerManager.WorldLayer.World.FindKeys();
    }

    [ConsoleCommand("findkeylines", "Marks all key lines the automap.")]
    private void CommandFindKeyLine(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer == null)
            return;

        m_layerManager.WorldLayer.World.FindKeyLines(FindKeyLineOptions.None);
    }

    [ConsoleCommand("findinactivekeylines", "Marks all the key lines in the automap that haven't been activated.")]
    private void CommandFindInactiveKeyLine(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer == null)
            return;

        m_layerManager.WorldLayer.World.FindKeyLines(FindKeyLineOptions.Inactive);
    }

    [ConsoleCommand("findexits", "Marks all exit lines/sectors in the automap.")]
    private void CommandFindExit(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer == null)
            return;

        m_layerManager.WorldLayer.World.FindExits();
    }

    [ConsoleCommand("listdisplays", "Lists all available displays.")]
    private void CommandListDisplays(ConsoleCommandEventArgs args)
    {
        var monitors = m_window.GetMonitors(out var currentMonitor);
        foreach (var monitor in monitors)
        {
            string current = (currentMonitor != null && monitor.Index == currentMonitor.Index ? "[Current]" : string.Empty);
            HelionLog.Info($"{monitor.Index + 1}: {monitor.HorizontalResolution}, {monitor.VerticalResolution}{current}");
        }
    }

    [ConsoleCommand("audio.device", "The current audio device")]
    private void CommandAudioDevice(ConsoleCommandEventArgs args)
    {
        HelionLog.Info(m_config.Audio.Device.Value);
    }

    [ConsoleCommand("audio.setdevice", "Sets a new audio device; can list devices with 'audioDevices'")]
    [ConsoleCommandArg("deviceIndex", "The device number from 'audio.devices' command")]
    private void CommandSetAudioDevice(ConsoleCommandEventArgs args)
    {
        if (!int.TryParse(args.Args[0], out int deviceIndex))
        {
            Log.Warn($"Unable to read audio device number from {args.Args[0]}");
            return;
        }

        // The user provides something in the range of [1, n] when we want
        // it in [0, n).
        deviceIndex--;

        List<string> deviceNames = m_audioSystem.GetDeviceNames().ToList();
        if (deviceIndex < 0 || deviceIndex >= deviceNames.Count)
        {
            HelionLog.Warn($"Audio device index out of range, must be between 1 and {deviceNames.Count} inclusive");
            return;
        }

        string deviceName = deviceNames[deviceIndex];
        HelionLog.Info($"Setting audio device to {deviceName}");

        // TODO: We should poll the device after setting it, and if SetDevice == true, set the config value.
        m_config.Audio.Device.Set(deviceName);
        m_audioSystem.SetDevice(deviceName);
    }

    [ConsoleCommand("audio.devices", "Prints all available audio devices")]
    private void CommandPrintAudioDevices(ConsoleCommandEventArgs args)
    {
        int num = 1;
        foreach (string device in m_audioSystem.GetDeviceNames())
            HelionLog.Info($"{num++}. {device}");
    }

    [ConsoleCommand("exit", "Exits Helion")]
    private void CommandExit(ConsoleCommandEventArgs args)
    {
        var showEndoom = m_config.Game.DisplayEndoom.Value;
        if (showEndoom && m_config.Game.DisplayCustomEndoomOnly)
        {
            var endoomLump = m_archiveCollection.FindEntry(Constants.Endoom);
            if (endoomLump == null || endoomLump.Parent == m_archiveCollection.IWad)
                showEndoom = false;
        }

        if (showEndoom)
        {
            m_audioSystem.Music.Stop();
            m_audioSystem.Music.Enabled = false;
            m_layerManager.ShowEndoom(m_window.Close);
        }
        else
        {
            m_window.Close();
        }
    }

    [ConsoleCommand("forceload", "Loads a save game file into a new world with no compatibility hash checking")]
    [ConsoleCommandArg("fileName", "The name of the file")]
    private void CommandLoadGameUnchecked(ConsoleCommandEventArgs args)
    {
        DoLoadGame(args, false);
    }

    [ConsoleCommand("load", "Loads a save game file into a new world")]
    [ConsoleCommandArg("fileName", "The name of the file")]
    private void CommandLoadGame(ConsoleCommandEventArgs args)
    {
        DoLoadGame(args, true);
    }

    private void DoLoadGame(ConsoleCommandEventArgs args, bool verifyFiles)
    {
        string fileName = args.Args[0];
        HelionLog.Info($"Loading save file {fileName}");
        if (!m_saveGameManager.SaveFileExists(fileName))
        {
            LogError($"Save file {fileName} not found.");
            return;
        }

        SaveGame saveGame = m_saveGameManager.ReadSaveGame(fileName);
        if (saveGame.Model == null)
        {
            LogError("Corrupt save game.");
            return;
        }

        WorldModel? worldModel = saveGame.ReadWorldModel();
        if (worldModel == null)
        {
            LogError("Corrupt world.");
            return;
        }

        // Always log the verification result
        var result = ModelVerification.VerifyModelFiles(worldModel.Files, m_archiveCollection, Log);
        if (verifyFiles && result != SaveVerificationResult.Success)
        {
            ShowConsole();
            return;
        }

        m_layerManager.LastSave = new(saveGame, worldModel, string.Empty, true);
        QueueLoadMap(GetMapInfo(worldModel.MapName), worldModel, null, LevelChangeEvent.Default);
    }

    [ConsoleCommand("map", "Starts a new world with the map provided")]
    [ConsoleCommandArg("mapName", "The name of the map")]
    private void CommandHandleMap(ConsoleCommandEventArgs args)
    {
        try
        {
            var mapName = args.Args[0];
            if (mapName == "*" && m_layerManager.WorldLayer != null)
            {
                NewGame(m_layerManager.WorldLayer.CurrentMap);
                return;
            }

            if (MapInfo.IsWarpTrans(mapName))
            {
                NewGame(m_archiveCollection.Definitions.MapInfoDefinition.MapInfo.GetStartMapOrDefault(m_archiveCollection, mapName));
                return;
            }
            
            if (MapWarp.GetMap(mapName, m_archiveCollection, out var selectedMapInfo))
            {
                NewGame(selectedMapInfo);
                return;
            }

            MapInfoDef mapInfo = GetMapInfo(mapName);
            NewGame(mapInfo);
        }
        catch (Exception e)
        {
            HandleFatalException(e);
        }
    }

    [ConsoleCommand("nextmap", "Starts a new game on the next map")]
    private void CommandNextMap(ConsoleCommandEventArgs args)
    {
        var maps = m_archiveCollection.MapInfo.MapInfo.GetOrderedMaps();
        if (maps.Count == 0)
            return;
        int nextIndex = (m_layerManager.WorldLayer != null)
            ? (maps.IndexOf(m_layerManager.WorldLayer.CurrentMap) + 1) % maps.Count
            : 0;
        MapInfoDef map = maps[nextIndex];
        NewGame(map);
    }

    [ConsoleCommand("previousmap", "Starts a new game on the previous map")]
    private void CommandPreviousMap(ConsoleCommandEventArgs args)
    {
        var maps = m_archiveCollection.MapInfo.MapInfo.GetOrderedMaps();
        if (maps.Count == 0)
            return;
        int prevIndex = (m_layerManager.WorldLayer != null)
            ? (Math.Max(0, maps.IndexOf(m_layerManager.WorldLayer.CurrentMap)) - 1 + maps.Count) % maps.Count
            : maps.Count - 1;
        MapInfoDef map = maps[prevIndex];
        NewGame(map);
    }

    [ConsoleCommand("listmaps", "Lists all maps")]
    private void CommandListMaps(ConsoleCommandEventArgs args)
    {
        foreach (var map in m_archiveCollection.MapInfo.MapInfo.Maps)
        {
            string mapName = map.GetDisplayNameWithPrefix(m_archiveCollection.Language);
            // include actual map ID if the display name is different (e.g. KDIKDIZD MAP13 is "Z1M1")
            string idPrefix = $"{map.MapName}: ";
            if (!mapName.StartsWithIgnoreCase(idPrefix))
                mapName = idPrefix + mapName;
            string? mapWad = GetMapWad(map.MapName);
            HelionLog.Info((mapWad != null) ? $"{mapName} ({mapWad})" : mapName);
        }
    }

    [ConsoleCommand("printmap", "Prints the current map")]
    private void CommandPrintMap(ConsoleCommandEventArgs args)
    {
        HelionLog.Info(GetCurrentMapName() ?? "No map loaded");
    }

    [ConsoleCommand("printgame", "Prints the current game title (or WAD filename)")]
    private void CommandPrintGame(ConsoleCommandEventArgs args)
    {
        HelionLog.Info(GetCurrentGameName() ?? "No map loaded");
    }

    [ConsoleCommand("startGame", "Starts a new game")]
    private void CommandStartNewGame(ConsoleCommandEventArgs args)
    {
        try
        {
            MapInfoDef? mapInfoDef = GetDefaultMap();
            if (mapInfoDef == null)
            {
                LogError("Unable to find default map for game to start on");
                return;
            }

            NewGame(mapInfoDef);
        }
        catch (Exception e)
        {
            HandleFatalException(e);
        }
    }

    [ConsoleCommand("soundVolume", "Sets the sound volume")]
    [ConsoleCommandArg("value", "A decimal value between 0.0 and 1.0")]
    private void CommandSetSoundVolume(ConsoleCommandEventArgs args)
    {
        if (!NumberParser.TryParseFloat(args.Args[0], out float volume))
        {
            Log.Warn($"Unable to parse sound volume for input: {args.Args[0]}");
            return;
        }

        // TODO: The audio system should be listening to the config.
        m_config.Audio.SoundVolume.Set(volume);
        m_audioSystem.SetVolume(volume);
    }

    [ConsoleCommand("centerView", "Centers the players view")]
    private void CommandCenterView(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer != null)
            m_layerManager.WorldLayer.AddCommand(TickCommands.CenterView);
    }

    [ConsoleCommand("inventory.list", "Lists the players inventory")]
    private void CommandInventoryList(ConsoleCommandEventArgs args)
    {
        var player = m_layerManager.WorldLayer?.World.Player;
        if (player == null)
            return;

        foreach (var item in player.Inventory.GetInventoryItems().Concat(player.Inventory.Weapons.GetOwnedWeapons()))
            LogInventory(item.Definition.Name, item.Amount, item.Definition.Properties.Inventory.MaxAmount);
        if (player.ArmorDefinition != null)
            LogInventory(player.ArmorDefinition.Name, player.Armor, player.ArmorDefinition.Properties.Armor.SaveAmount);
    }

    private static void LogInventory(string name, int amount, int max)
    {
        Log.Info($"{name}: {amount}/{max}");
    }

    [ConsoleCommand("inventory.clear", "Clears the players inventory")]
    private void CommandInventoryClear(ConsoleCommandEventArgs args) =>
        AddWorldTickCommand(DoInventoryClear, args);

    [ConsoleCommand("inventory.remove", "Removes the item from the players inventory")]
    private void CommandInventoryRemove(ConsoleCommandEventArgs args) =>
        AddWorldTickCommand(DoInventoryRemove, args);

    [ConsoleCommand("inventory.add", "Adds the item to the players inventory")]
    private void CommandInventoryAdd(ConsoleCommandEventArgs args) =>
        AddWorldTickCommand(DoInventoryAdd, args);

    [ConsoleCommand("inventory.setamount", "Sets the item amount in the players inventory (player must own the item)")]
    private void CommandInventorySetAmount(ConsoleCommandEventArgs args) =>
        AddWorldTickCommand(DoInventorySetAmount, args);

    [ConsoleCommand("nojump", "Disables player jumping")]
    private void NoJump(ConsoleCommandEventArgs args) =>
        ToggleMapOption(MapOptions.NoJump, args);

    [ConsoleCommand("NoCrouch", "Disables player crouching")]
    private void NoCrouch(ConsoleCommandEventArgs args) =>
        ToggleMapOption(MapOptions.NoCrouch, args);

    [ConsoleCommand("NoFreelook", "Disables player freelook")]
    private void NoFreelook(ConsoleCommandEventArgs args) =>
        ToggleMapOption(MapOptions.NoFreelook, args);

    [ConsoleCommand("AllowMonsterTelefrags", "Allows monster telefrags")]
    private void AllowMonsterTelefrags(ConsoleCommandEventArgs args) =>
        ToggleMapOption(MapOptions.AllowMonsterTelefrags, args);

    private readonly List<string> m_compLevelNames = [];

    [ConsoleCommand("CompLvl", "Sets the complvl (vanilla, boom, mbf, or mbf21)")]
    private void CompLvl(ConsoleCommandEventArgs args)
    {
        var compLevel = m_archiveCollection.Definitions.CompLevelDefinition;
        if (args.Args.Count == 0)
        {
            HelionLog.Info($"CompLvl is {compLevel.CompLevel}");
            return;
        }

        string arg = args.Args[0];
        if (arg.EqualsIgnoreCase("none"))
        {
            compLevel.CompLevel = CompLevel.Undefined;
            m_config.Compatibility.ResetToUserValues();
            m_config.Compatibility.SessionCompatLevel.Set(CompLevel.Undefined);
            return;
        }

        if (Enum.TryParse(arg, ignoreCase: true, out CompLevel newLevel))
        {
            compLevel.CompLevel = newLevel;
            compLevel.Apply(m_config, reset: true);
            return;
        }

        HelionLog.Error("Invalid complvl");
    }

    [ConsoleCommand("Use", "Uses an item. Mainly used for binding specific weapons to keys.")]
    private void Use(ConsoleCommandEventArgs args) =>
        AddWorldTickCommand(DoUseCommand, args);

    [ConsoleCommand("gc", "Forces Garbage Collection.")]
    private static void GarbageCollect(ConsoleCommandEventArgs args) =>
        GCUtil.ForceGarbageCollection();

    [ConsoleCommand("drawcounts", "Logs the draw counts of the renderer.")]
    private void DrawCounts(ConsoleCommandEventArgs args)
    {
        LogDrawCounts(ref m_window.Renderer.LastDrawCounts);
    }

    [ConsoleCommand("vertexcounts", "Logs the vertex counts of the renderer.")]
    private void VertexCounts(ConsoleCommandEventArgs args)
    {
        LogDrawCounts(ref m_window.Renderer.LastVertexCounts);
    }

    private static void LogDrawCounts(ref DrawCounts counts)
    {
        HelionLog.Info($"GeometryStatic:   {counts.GeometryStatic:N0}");
        HelionLog.Info($"GeometryDynamic:  {counts.GeometryDynamic:N0}");
        HelionLog.Info($"FloodFillStatic:  {counts.FloodFillStatic:N0}");
        HelionLog.Info($"FloodFillDynamic: {counts.FloodFillDynamic:N0}");
        HelionLog.Info($"Skies:            {counts.Skies:N0}");
        HelionLog.Info($"Sprites:          {counts.Sprites:N0}");
        HelionLog.Info($"HudElements:      {counts.HudElements:N0}");
        HelionLog.Info($"Level Total:      {counts.LevelTotal():N0}");
        HelionLog.Info($"Total:            {counts.Total():N0}");
    }

    private void DoUseCommand(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer == null || args.Args.Count == 0)
            return;

        var world = m_layerManager.WorldLayer.World;
        var def = world.EntityManager.DefinitionComposer.GetByName(args.Args[0]);
        if (def == null)
            return;

        if (def.IsType(Inventory.WeaponClassName))
        {
            var weapon = world.Player.Inventory.Weapons.GetWeapon(def.Name);
            if (weapon != null)
                world.Player.ChangeWeapon(weapon);
        }
    }

    private void ToggleMapOption(MapOptions option, ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer == null)
            return;

        var mapInfo = m_layerManager.WorldLayer.World.MapInfo;
        if (args.Args.Count > 0 && int.TryParse(args.Args[0], out int set))
        {
            mapInfo.SetOption(option, set != 0);
            return;
        }

        HelionLog.Info($"{option} is {mapInfo.HasOption(option)}");
    }

    private void DoInventoryAdd(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer != null && args.Args.Count > 0)
        {
            var world = m_layerManager.WorldLayer.World;
            var def = world.EntityManager.DefinitionComposer.GetByName(args.Args[0]);
            if (def == null)
                return;

            m_layerManager.WorldLayer.World.Player.GiveItem(def, null, pickupFlash: false);
        }
    }

    private void DoInventoryRemove(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer != null && args.Args.Count > 0)
            m_layerManager.WorldLayer.World.Player.Inventory.Remove(args.Args[0], int.MaxValue);
    }

    private void DoInventoryClear(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer != null)
            m_layerManager.WorldLayer.World.Player.Inventory.Clear();
    }

    private void DoInventorySetAmount(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer != null && args.Args.Count > 1 && int.TryParse(args.Args[1], out int amount))
        {
            var world = m_layerManager.WorldLayer.World;
            var def = world.EntityManager.DefinitionComposer.GetByName(args.Args[0]);
            if (def == null)
                return;

            m_layerManager.WorldLayer.World.Player.Inventory.SetAmount(def, amount);
        }
    }

    private void AddWorldTickCommand(Action<ConsoleCommandEventArgs> action, ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer != null)
            m_tickCommands.Add(new Tuple<Action<ConsoleCommandEventArgs>, ConsoleCommandEventArgs>(action, args));
    }

    private void Console_OnCommand(object? sender, ConsoleCommandEventArgs args)
    {
        if (TryHandleCheatCommand(args))
            return;

        if (TryHandleConfigVariableCommand(args))
            return;

        // Console command list contains placeholders for various game actions, so check this last.
        if (TryHandleConsoleCommand(args))
            return;

        if (!Constants.BaseCommands.Contains(args.Command) && !Constants.InGameCommands.Contains(args.Command))
            HelionLog.Warn($"No such command or config variable: {args.Command}");
    }

    private bool TryHandleCheatCommand(ConsoleCommandEventArgs args)
    {
        if (m_layerManager.WorldLayer == null)
            return false;

        List<Player>? players = m_layerManager.WorldLayer.World.EntityManager.Players;
        if (players == null || players.Empty())
            return false;

        return m_layerManager.WorldLayer.World.CheatManager.HandleCommand(players[0], args.Command);
    }

    private bool TryHandleConsoleCommand(ConsoleCommandEventArgs args)
    {
        if (m_consoleCommands.Invoke(args))
            return true;

        if (!m_consoleCommands.TryGet(args.Command, out ConsoleCommandData? cmd))
            return false;

        string cmdArgs = cmd.Args.Select(arg => arg.Optional ? $"[{arg.Name}]" : $"<{arg.Name}>").Join(", ");
        Log.Warn($"Invalid number of arguments for command {cmd.Info.Command}");
        Log.Warn($"    Usage: {cmd.Info.Command} {cmdArgs}");
        return true;
    }

    private bool TryHandleConfigVariableCommand(ConsoleCommandEventArgs args)
    {
        if (!m_config.TryGetComponent(args.Command, out ConfigComponent? component))
            return false;

        if (component.Attribute.Legacy)
            return false;

        if (args.Args.Empty())
        {
            HelionLog.Info($"{component.Path} is {component.Value}");
            return true;
        }

        if (m_layerManager.WorldLayer != null && component.Attribute.Demo)
        {
            if (m_layerManager.WorldLayer.World.PlayingDemo)
            {
                HelionLog.Warn($"{args.Command} cannot be changed during demo playback");
                return true;
            }

            if (m_demoRecorder != null)
            {
                Log.Warn($"{args.Command} cannot be changed during recording");
                return true;
            }
        }

        m_configValueFromConsole = component.Value;
        bool success = true;
        ConfigSetResult result = component.Value.Set(args.Args[0]);
        switch (result)
        {
            case ConfigSetResult.Set:
                HelionLog.Info($"Set {args.Command} to {component.Value.ObjectValue}");
                break;
            case ConfigSetResult.Unchanged:
                HelionLog.Info($"{args.Command} set to the same value as before");
                break;
            case ConfigSetResult.Queued:
                break;
            case ConfigSetResult.NotSetByBadConversion:
                success = false;
                HelionLog.Warn($"{args.Command} could not be set, incompatible argument");
                break;
            case ConfigSetResult.NotSetByFilter:
                success = false;
                HelionLog.Warn($"{args.Command} could not be set, out of range or invalid argument");
                break;
            default:
                success = false;
                HelionLog.Error($"{args.Command} unexpected setting result");
                break;
        }

        if (success && component.Attribute.GetSetWarningString(out var warning))
            HelionLog.Warn(warning);

        m_configValueFromConsole = null;
        return true;
    }

    private void NewGame(MapInfoDef mapInfo)
    {
        // Must stop world. GlobalData disposes the global AcsExecutor.
        m_layerManager.WorldLayer?.Stop();
        m_globalData?.Dispose();
        m_globalData = new();
        QueueLoadMap(mapInfo, null, null, LevelChangeEvent.Default);
    }

    private MapInfoDef GetMapInfo(string mapName) =>
        m_archiveCollection.Definitions.MapInfoDefinition.MapInfo.GetMapInfoOrDefault(mapName);

    private IRandom GetLoadMapRandom(MapInfoDef mapInfoDef, WorldModel? worldModel, IWorld? previousWorld)
    {
        if (!m_invalidateRng && previousWorld != null)
            return previousWorld.Random;

        if (worldModel != null)
            return CreateRandom(worldModel.RandomIndex);

        var demoMap = GetDemoMap(mapInfoDef.MapName);
        if (m_demoPlayer != null && demoMap != null)
            return CreateRandom(demoMap.RandomIndex);

        return CreateRandom(null);
    }

    private IRandom CreateRandom(int? randomIndex = null)
    {
        var method = m_config.Game.Rng.Value;
        if (randomIndex == null)
        {
            return method switch
            {
                RngMethod.VanillaDoom => new DoomRandom(Random.Shared.Next(byte.MaxValue)),
                _ => new BoomRandom(),
            };
        }

        return method switch
        {
            RngMethod.VanillaDoom => new DoomRandom(randomIndex.Value),
            _ => new BoomRandom((uint)randomIndex.Value),
        };
    }

    private void QueueLoadMap(MapInfoDef mapInfoDef, WorldModel? worldModel, IWorld? previousWorld, Action<object?> onComplete, object? completeParam, LevelChangeEvent eventContext, bool transition = true)
    {
        m_onLoadMapComplete = new(onComplete, completeParam);
        m_queueMapLoad = new(mapInfoDef, worldModel, previousWorld, eventContext, transition);
    }

    private void QueueLoadMap(MapInfoDef mapInfoDef, WorldModel? worldModel, IWorld? previousWorld, LevelChangeEvent eventContext, bool transition = true)
    {
        m_queueMapLoad = new(mapInfoDef, worldModel, previousWorld, eventContext, transition);
    }

    private async Task LoadMapAsync(MapInfoDef mapInfoDef, WorldModel? worldModel, IWorld? previousWorld, LevelChangeEvent? eventContext)
    {
        m_loadMapResult = await Task.Run(() => LoadMap(mapInfoDef, worldModel, previousWorld, eventContext));

        // Signal the client to finalizing loading on the main thread. OpenGL can't do things outside of the main thread.
        m_loadComplete = true;
    }

    private LoadMapResult LoadMap(MapInfoDef mapInfoDef, WorldModel? worldModel, IWorld? previousWorld, LevelChangeEvent? eventContext = null)
    {
        IList<Player> players = Array.Empty<Player>();
        IRandom random = GetLoadMapRandom(mapInfoDef, worldModel, previousWorld);
        var startRandomIndex = random.RandomIndex;

        try
        {
            var result = new LoadMapResult(null, worldModel, eventContext, players, random, startRandomIndex);
            if (previousWorld != null)
                players = previousWorld.EntityManager.Players;

            m_lastWorldModel = worldModel;
            var sameMap = m_lastMapName.EqualsIgnoreCase(mapInfoDef.MapName) && m_lastLoadedMap != null;
            var map = sameMap ? m_lastLoadedMap : m_archiveCollection.FindMap(mapInfoDef.MapName, FindMapOptions.Default);

            if (map == null)
            {
                LogError($"Cannot load map '{mapInfoDef.MapName}', it cannot be found or is corrupt");
                return result;
            }

            if (!sameMap)
            {
                var mapCompat = map.CompatibilityDefinition;
                var behavior = map.Behavior;
                if (!m_zdbsp.RunZdbsp(map.ArchivePath, mapInfoDef.MapName, out var compiledMap))
                {
                    Log.Error("Failed to run zdbsp.");
                    return result;
                }

                // Large UDMF maps don't seem to free the memory without this.
                map.ClearAll();
                map.Reject = null;
                map = compiledMap;

                if (map != null)
                {
                    map.CompatibilityDefinition = mapCompat;
                    map.Behavior = behavior;
                }
            }

            m_config.ApplyQueuedChanges(ConfigSetFlags.OnNewWorld);
            var skillDef = GetSkillDefinition(worldModel);
            if (skillDef == null)
            {
                LogError($"Could not find skill definition for {m_config.Game.Skill}");
                return result;
            }

            m_config.Game.Skill.Set(m_archiveCollection.Definitions.MapInfoDefinition.MapInfo.GetSkillLevel(skillDef));
            m_config.Game.Skill.ApplyQueuedChange(ConfigSetFlags.OnNewWorld);
            m_config.Game.SelectedSkillDefinition = null;
            m_window.InputManager.Clear();
            m_tickCommands.Clear();

            if (map == null)
            {
                LogError($"Cannot load map '{mapInfoDef.MapName}', it cannot be found or is corrupt");
                return result;
            }

            m_lastMapName = mapInfoDef.MapName;
            m_lastLoadedMap = map;

            // Don't show the spinner here. The final steps requires OpenGL calls that are required to be executed on the main thread for now so the spinner can't update.
            m_layerManager.LoadingLayer?.ShowSpinner = false;

            m_config.Game.NoMonstersLevel.Set(false, writeToConfig: false);

            double? angle = null;
            bool preRaiseWeapon = false;
            int playerSpawnArg0 = 0;
            if (eventContext != null)
            {
                playerSpawnArg0 = eventContext.PlayerSpawnArg0;

                if (eventContext.Angle.HasValue)
                    angle = eventContext.Angle;

                if ((eventContext.Flags & LevelChangeFlags.PreRaiseWeapon) != 0)
                    preRaiseWeapon = true;

                if ((eventContext.Flags & LevelChangeFlags.NoMonsters) != 0)
                    m_config.Game.NoMonstersLevel.Set(true, writeToConfig: false);
            }

            var worldLayer = WorldLayer.Create(m_layerManager, m_globalData, m_config, m_console,
                m_audioSystem, m_archiveCollection, m_fpsTracker, m_profiler, mapInfoDef, skillDef, map,
                players.FirstOrDefault(), worldModel, random, sameAsPreviousMap: sameMap, playerSpawnArg0);

            if (worldLayer != null)
            {
                var player = worldLayer.World.Player;
                if (angle != null)
                    player.AngleRadians = angle.Value;
                if (preRaiseWeapon)
                    player.ForceWeaponTop();
            }

            // This isn't great but the map reference is everywhere and difficult to unwind.
            // This dumps all the map specific data that isn't needed instead of wasting the memory.
            map.ClearAllExceptThings();
            return new(worldLayer, worldModel, eventContext, players, random, startRandomIndex);
        }
        catch (Exception ex)
        {
            return new LoadMapResult(null, worldModel, eventContext, players, random, startRandomIndex, ex);
        }
    }

    private void FinalizeWorldLayerLoad(LoadMapResult result)
    {
        if (result.WorldLayer == null)
            return;

        var worldLayer = result.WorldLayer;
        var mapInfoDef = worldLayer.CurrentMap;
        if (!m_globalData.VisitedMaps.Contains(mapInfoDef))
            m_globalData.VisitedMaps.Add(mapInfoDef);
        RegisterWorldEvents(worldLayer);

        m_layerManager.Add(worldLayer);
        m_layerManager.ClearAllExcept(worldLayer, m_layerManager.LoadingLayer, m_layerManager.TransitionLayer);

        InitializeDemoRecorderFromCommandArgs(worldLayer);

        if (m_demoPlayer != null)
            SetWorldLayerToDemo(m_demoPlayer, mapInfoDef, worldLayer);

        if (m_demoRecorder != null)
        {
            var worldPlayer = worldLayer.World.Player;
            // Cheat events reset the player, do not serialize the player
            if (result.EventContext != null && result.EventContext.ChangeType == LevelChangeType.SpecificLevel)
                worldPlayer = null;

            AddDemoMap(m_demoRecorder, worldLayer.CurrentMap.MapName, result.StartRandomIndex, worldPlayer);
            worldLayer.StartRecording(m_demoRecorder);
        }
    }

    private SkillDef? GetSkillDefinition(WorldModel? worldModel)
    {
        var mapInfo = m_archiveCollection.Definitions.MapInfoDefinition.MapInfo;
        if (worldModel != null)
            return mapInfo.GetSkill(worldModel.Skill);

        if (m_config.Game.SelectedSkillDefinition != null)
            return m_config.Game.SelectedSkillDefinition;

        return mapInfo.GetSkill(m_config.Game.Skill.Value);
    }

    private void RegisterWorldEvents(WorldLayer newLayer)
    {
        newLayer.World.LevelExit += World_LevelExit;
        newLayer.World.OnTick += World_OnTick;
        newLayer.World.ClearConsole += World_ClearConsole;
    }

    private void World_ClearConsole(object? sender, EventArgs e)
    {
        m_layerManager.Remove(m_layerManager.ConsoleLayer);
    }

    private void UnRegisterWorldEvents()
    {
        if (m_layerManager.WorldLayer == null)
            return;

        m_layerManager.WorldLayer.World.LevelExit -= World_LevelExit;
        m_layerManager.WorldLayer.World.OnTick -= World_OnTick;
        m_layerManager.WorldLayer.World.ClearConsole -= World_ClearConsole;
    }

    private void World_OnTick(object? sender, EventArgs e)
    {
        foreach (var cmd in m_tickCommands)
            cmd.Item1(cmd.Item2);

        m_tickCommands.Clear();
    }

    private void World_LevelExit(object? sender, LevelChangeEvent e)
    {
        try
        {
            if (sender is not IWorld world || e.Cancel)
                return;

            if (m_config.Game.LevelStat && ShouldWriteStatsFile(e.ChangeType))
                WriteStatsFile(world);

            m_levelChangeEvent = e;
            m_isSecretExit = false;
            switch (e.ChangeType)
            {
                case LevelChangeType.Next:
                    Intermission(world, () => GetNextLevel(world.MapInfo));
                    break;

                case LevelChangeType.SecretNext:
                    m_isSecretExit = true;
                    Intermission(world, () => GetNextSecretLevel(world.MapInfo));
                    break;

                case LevelChangeType.SpecificLevel:
                    ChangeLevel(world, e);
                    break;

                case LevelChangeType.SpecificMapName:
                    if ((e.Flags & LevelChangeFlags.NoIntermission) == 0)
                        Intermission(world, () => m_archiveCollection.MapInfo.MapInfo.GetMap(e.MapName), onComplete: () => ChangeLevelMapName(e));
                    else
                        ChangeLevelMapName(e);
                    break;                

                case LevelChangeType.Reset:
                    QueueLoadMap(world.MapInfo, null, world, e);
                    break;

                case LevelChangeType.ResetOrLoadLast:
                    QueueLoadMap(world.MapInfo, m_lastWorldModel, world, e);
                    break;

                case LevelChangeType.LoadNewest:
                    m_lastWorldModel ??= LoadNewestSave();
                    var mapInfo = GetMapInfo(m_lastWorldModel, world.MapInfo, out var error);
                    if (mapInfo == null)
                        Log.Error(error);
                    else
                        QueueLoadMap(mapInfo, m_lastWorldModel, world, e);
                    break;

                case LevelChangeType.SpecificMap:
                    Intermission(world, () => GetSpecificMap(world, e));
                    break;

                case LevelChangeType.EndGame:
                    Intermission(world, () => GetEndGame(world));
                    break;
            }
        }
        catch (Exception ex)
        {
            HandleFatalException(ex);
        }
    }

    private MapInfoDef? GetMapInfo(WorldModel? m_lastWorldModel, MapInfoDef mapInfo, out string error)
    {
        error = string.Empty;
        if (m_lastWorldModel == null || m_lastWorldModel.MapName.EqualsIgnoreCase(mapInfo.MapName))
            return mapInfo;

        var result = m_archiveCollection.MapInfo.MapInfo.GetMap(m_lastWorldModel.MapName);
        error = result.Error;
        return result.MapInfo;
    }

    private WorldModel? LoadNewestSave()
    {
        var save = m_saveGameManager.GetSaveGames(compatibleOnly: true).FirstOrDefault();
        if (save != null)
            return save.ReadWorldModel();
        return null;
    }

    private static FindMapResult GetEndGame(IWorld world)
    {
        var mapInfo = world.ArchiveCollection.MapInfo.MapInfo;
        var map = mapInfo.GetEpisodeEndGame(world.MapInfo);
        if (map != null)
        {
            SetEndGame(world, map.Next, map);
            return FindMapResult.CreateEndGame(map.MapName);
        }

        return FindMapResult.CreateError("No EndGame");
    }

    private static void SetEndGame(IWorld world, string nextMapName, MapInfoDef mapInfoDef)
    {
        var mapInfo = (MapInfoDef)world.MapInfo.Clone();
        mapInfo.Next = nextMapName;
        mapInfo.Cluster = mapInfoDef.Cluster;
        mapInfo.ClusterDef = mapInfoDef.ClusterDef;
        world.MapInfo = mapInfo;
    }

    private FindMapResult GetSpecificMap(IWorld world, LevelChangeEvent e)
    {
        if (e.LevelNumber == 0)
            return GetNextLevel(world.MapInfo);

        if (world.ArchiveCollection.MapInfo.MapInfo.TryGetMapByLevelNumber(e.LevelNumber, out var map))
            return FindMapResult.Create(map, map.MapName);
        
        if (MapWarp.GetMap(e.LevelNumber, world.ArchiveCollection, out map))
            return FindMapResult.Create(map, map.MapName);

        return FindMapResult.CreateError($"No map found for level number {e.LevelNumber}");  
    }

    private static bool ShouldWriteStatsFile(LevelChangeType type) =>
        type == LevelChangeType.Next || type == LevelChangeType.SecretNext;

    private string GetStatFilePath() => Path.Combine(m_pathsManager.UserDataFolder, StatFile);

    private void ClearStatsFile()
    {
        var filePath = GetStatFilePath();
        try
        {
            File.WriteAllText(filePath, string.Empty);
        }
        catch (Exception e)
        {
            Log.Error(e, $"Failed to clear {filePath}");
        }
    }

    private void WriteStatsFile(IWorld world)
    {
        var filePath = GetStatFilePath();
        try
        {
            TimeSpan levelTime = TimeSpan.FromSeconds(world.LevelTime / Constants.TicksPerSecond);
            TimeSpan totalTime = TimeSpan.FromSeconds(world.GlobalData.TotalTime / Constants.TicksPerSecond);
            using StreamWriter sw = File.AppendText(filePath);
            sw.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0} - {1} ({2})  K: {3}/{4}  I: {5}/{6}  S: {7}/{8}", world.MapInfo.MapName,
                $"{levelTime.Minutes}:{levelTime.Seconds}.{levelTime.Milliseconds}", $"{totalTime.Minutes}:{totalTime.Seconds}",
                world.LevelStats.KillCount, world.LevelStats.TotalMonsters,
                world.LevelStats.ItemCount, world.LevelStats.TotalItems,
                world.LevelStats.SecretCount, world.LevelStats.TotalSecrets));
        }
        catch (Exception e)
        {
            Log.Error(e, $"Failed to write {filePath}");
        }
    }

    private void Intermission(IWorld world, Func<FindMapResult> getNextMapInfo, Action? onComplete = null)
    {
        if (world.MapInfo.HasOption(MapOptions.NoIntermission))
        {
            EndGame(world, world.MapInfo, getNextMapInfo);
        }
        else
        {
            PrepareTransition();
            PlayTransition();
            IntermissionLayer intermissionLayer = new(m_layerManager, world, m_config.Keys, m_soundManager,
                m_audioSystem.Music, world.MapInfo, getNextMapInfo, m_config.Hud.FontUpscalingFactor, onComplete: onComplete);
            intermissionLayer.Exited += IntermissionLayer_Exited;
            m_layerManager.Add(intermissionLayer);
        }
    }

    private void IntermissionLayer_Exited(object? sender, EventArgs e)
    {
        if (sender is not IntermissionLayer intermissionLayer)
            return;

        EndGame(intermissionLayer.World, intermissionLayer.World.MapInfo, intermissionLayer.GetNextMapInfo, intermissionLayer.OnComplete);
    }

    private void PrepareTransition()
    {
        m_layerManager.RemoveWithoutAnimation(m_layerManager.TransitionLayer);
        m_layerManager.Add(new TransitionLayer(m_config));
    }

    private void PlayTransition()
    {
        m_layerManager.TransitionLayer?.Start();
    }

    private void EndGame(IWorld world, MapInfoDef currentMap, Func<FindMapResult> getNextMapInfo, Action? onComplete = null)
    {
        try
        {

            var nextMapResult = getNextMapInfo();
            var nextMapInfo = nextMapResult.MapInfo;

            if (m_archiveCollection.MapInfo.MapInfo.IsChangingClusters(currentMap, nextMapResult, m_isSecretExit, out var cluster, out var nextCluster))
            {
                HandleZDoomTransition(world, cluster, nextCluster, nextMapInfo, onComplete);
                PrepareTransition();
                PlayTransition();
            }
            else if (onComplete != null)
            {  
                onComplete();
                return;
            }
            else if (nextMapInfo != null)
            {
                QueueLoadMap(nextMapInfo, null, world, m_levelChangeEvent);
            }

            if (!string.IsNullOrEmpty(nextMapResult.Error))
            {
                m_layerManager.ClearAllExcept();
                Log.Error(nextMapResult.Error);
                ShowConsole();
            }
        }
        catch (Exception e)
        {
            HandleFatalException(e);
        }
    }

    private void HandleZDoomTransition(IWorld world, ClusterDef? cluster, ClusterDef? nextCluster, MapInfoDef? nextMapInfo, Action? onComplete)
    {
        cluster ??= new(0);

        EndGameLayer endGameLayer = new(world, m_config.Keys, m_soundManager, m_audioSystem.Music, m_archiveCollection, cluster, nextCluster, nextMapInfo, m_isSecretExit, onComplete);
        endGameLayer.Exited += EndGameLayer_Exited;

        m_layerManager.Add(endGameLayer);
    }

    private void EndGameLayer_Exited(object? sender, EventArgs e)
    {
        try
        {
            if (sender is not EndGameLayer endGameLayer)
                return;

            if (endGameLayer.OnComplete != null)
            {
                endGameLayer.OnComplete();
                return;
            }

            if (endGameLayer.NextMapInfo != null)
            {
                var changeEvent = new LevelChangeEvent(m_isSecretExit ? LevelChangeType.SecretNext : LevelChangeType.Next, LevelChangeFlags.None);
                QueueLoadMap(endGameLayer.NextMapInfo, null, endGameLayer.World, eventContext: changeEvent);
            }
        }
        catch (Exception ex)
        {
            HandleFatalException(ex);
        }
    }

    private void ChangeLevelMapName(LevelChangeEvent e)
    {
        var result = m_archiveCollection.Definitions.MapInfoDefinition.MapInfo.GetMap(e.MapName);
        if (!string.IsNullOrEmpty(result.Error))
        {
            Log.Error(result.Error);
            return;
        }

        if (result.MapInfo != null)
            QueueLoadMap(result.MapInfo, null, null, e);
    }

    private void ChangeLevel(IWorld world, LevelChangeEvent e)
    {
        if (!MapWarp.GetMap(e.LevelNumber, m_archiveCollection, out MapInfoDef? mapInfoDef))
        {
            Log.Error($"Could not find map for {e.LevelNumber}");
            return;
        }

        if (e.IsCheat)
            world.DisplayMessage("$STSTR_CLEV");

        QueueLoadMap(mapInfoDef, null, null, e);
    }

    private FindMapResult GetNextLevel(MapInfoDef mapDef) =>
        m_archiveCollection.Definitions.MapInfoDefinition.MapInfo.GetNextMap(mapDef);

    private FindMapResult GetNextSecretLevel(MapInfoDef mapDef) =>
        m_archiveCollection.Definitions.MapInfoDefinition.MapInfo.GetNextSecretMap(mapDef);

    private void ShowConsole()
    {
        m_layerManager.ShowConsole();
    }

    private void LogError(string error)
    {
        Log.Error(error);
        ShowConsole();
    }
}
