using Helion.Audio.Sounds;
using Helion.Geometry;
using Helion.Geometry.Boxes;
using Helion.Geometry.Vectors;
using Helion.Graphics;
using Helion.Layer.Options.Dialogs;
using Helion.Render.Common.Enums;
using Helion.Render.Common.Renderers;
using Helion.Util;
using Helion.Util.Configs;
using Helion.Util.Configs.Components;
using Helion.Util.Configs.Extensions;
using Helion.Util.Configs.Options;
using Helion.Util.Configs.Values;
using Helion.Util.Extensions;
using Helion.Window;
using Helion.Window.Input;
using NLog;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using static Helion.Util.Constants;

namespace Helion.Layer.Options.Sections;

public class ListedConfigSection : IOptionSection
{
    private const string Font = Fonts.Options;
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    public event EventHandler<LockEvent>? OnLockChanged;
    public event EventHandler<RowEvent>? OnRowChanged;
    public event EventHandler<ConfigInfoAttribute>? OnAttributeChanged;
    public event EventHandler<string>? OnError;
    public int OffsetY { get; set; }

    public OptionSectionType OptionType { get; }
    public string Title { get; private set; }
    private readonly List<(IConfigValue CfgValue, OptionMenuAttribute Attr, ConfigInfoAttribute ConfigAttr)> m_configValues = [];
    private readonly BoxList m_menuPositionList = new();
    private readonly IConfig m_config;
    private readonly PathsManager m_pathsManager;
    private readonly SoundManager m_soundManager;
    private readonly IInputManager m_inputManager;
    private readonly Stopwatch m_stopwatch = new();
    private readonly StringBuilder m_rowEditText = new();
    private Vec2I m_mousePos;
    private int m_renderHeight;
    private (int, int) m_selectedRender;
    private int m_currentRowIndex;
    private int? m_currentEnumIndex;
    private int m_lastY;
    private bool m_rowIsSelected;
    private bool m_updateRow;
    private bool m_updateMouse;
    private IConfigValue? m_currentEditValue;
    private IDialog? m_dialog;

    public Func<string, IReadOnlyList<string>?>? DynamicOptionProvider { get; set; }

    public ListedConfigSection(IConfig config,
        OptionSectionType optionType,
        PathsManager pathsManager,
        SoundManager soundManager,
        IInputManager inputManager)
    {
        m_config = config;
        OptionType = optionType;
        m_pathsManager = pathsManager;
        m_soundManager = soundManager;
        m_inputManager = inputManager;
        Title = OptionType.ToString();

        SetDisableStates();
        m_config.Window.State.OnChanged += WindowState_OnChanged;
    }

    private void WindowState_OnChanged(object? sender, RenderWindowState windowState) =>
        SetDisableStates();

    private void SetDisableStates()
    {
        m_config.Game.RotatingAutoSaves.OptionDisabled = !m_config.Game.AutoSave;
        m_config.Game.QuickSaveConfirm.OptionDisabled = m_config.Game.RotatingQuickSaves > 0;
        m_config.Game.DisplayCustomEndoomOnly.OptionDisabled = !m_config.Game.DisplayEndoom;

        m_config.Window.Dimension.OptionDisabled = m_config.Window.State != RenderWindowState.Normal;
        m_config.Window.PaletteTrueColorOverlay.OptionDisabled = m_config.Window.ColorMode.Value != RenderColorMode.Palette;

        bool paletteMode = m_config.Window.ColorMode.Value == RenderColorMode.Palette;
        m_config.Render.Filter.Texture.OptionDisabled = paletteMode;
        m_config.Render.Anisotropy.OptionDisabled = paletteMode;
        m_config.Render.LightMode.OptionDisabled = paletteMode;
        m_config.Render.EmulateInvulnerabilityColorMap.OptionDisabled = paletteMode;
        m_config.Render.DownScaleVanillaRenderSampleBuffer.OptionDisabled = m_config.Render.VanillaRender.Value == false;
        
        m_config.Render.AlternativeInvulnerabilityColor.OptionDisabled = m_config.Render.AlternativeInvulnerabilityOverlay.Value == false;

        m_config.Mouse.ForwardBackwardSpeed.OptionDisabled = m_config.Mouse.Look.Value == true;

        m_config.Hud.Scale.OptionDisabled = m_config.Hud.AutoScale.Value == true;
    }

    public void ResetSelection() => m_currentRowIndex = 0;

    public bool OnClickableItem(Vec2I mousePosition)
    {
        if (m_dialog != null)
            return m_dialog.OnClickableItem(mousePosition);

        return m_menuPositionList.GetIndex(mousePosition, out _);
    }

    public void Add(IConfigValue value, OptionMenuAttribute attr, ConfigInfoAttribute configAttr)
    {
        if (attr.WindowsPlatform && !RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return;

        m_configValues.Add((value, attr, configAttr));
    }

    public void ResetSelectedRowDefaults()
    {
        var configValue = m_configValues[m_currentRowIndex];
        configValue.CfgValue.Set(configValue.CfgValue.ObjectDefaultValue);
    }

    public void ResetSectionDefaults()
    {
        foreach (var configValue in m_configValues)
        {
            // Some settings are pretty disruptive to the user, like which monitor we're displaying on
            // or which color mode we are rendering in (requires restart), so we won't auto-default those.
            if (!configValue.Attr.AllowBulkReset)
                continue;

            configValue.CfgValue.Set(configValue.CfgValue.ObjectDefaultValue);
        }
    }

    public void HandleInput(IConsumableInput input)
    {
        if (m_rowIsSelected)
        {
            if (m_dialog != null)
            {
                m_mousePos = input.Manager.MousePosition;
                m_dialog.HandleInput(input);
                return;
            }

            UpdateSelectedRow(input);
        }
        else
        {
            int lastRow = m_currentRowIndex;

            if (m_mousePos != input.Manager.MousePosition || m_updateMouse)
            {
                m_updateMouse = false;
                m_mousePos = input.Manager.MousePosition;
                if (m_menuPositionList.GetIndex(m_mousePos, out int rowIndex))
                    m_currentRowIndex = rowIndex;
            }

            if (input.ConsumePressOrContinuousHold(Key.Up) || input.ConsumePressOrContinuousHold(Key.DPadUp))
                AdvanceToValidRow(-1);
            if (input.ConsumePressOrContinuousHold(Key.Down) || input.ConsumePressOrContinuousHold(Key.DPadDown))
                AdvanceToValidRow(1);

            if ((input.ConsumeKeyPressed(Key.R) || input.ConsumeKeyPressed(Key.Delete)) &&
                m_currentRowIndex < m_configValues.Count)
            {
                ResetSelectedRowDefaults();
                return;
            }

            bool mousePress = input.ConsumeKeyPressed(Key.MouseLeft);
            bool controllerButton = input.ConsumeKeyPressed(Key.ButtonA);
            if (mousePress || input.ConsumeKeyPressed(Key.Enter) || controllerButton)
            {
                if (mousePress)
                {
                    if (!m_menuPositionList.GetIndex(input.Manager.MousePosition, out int rowIndex))
                        return;
                    m_currentRowIndex = rowIndex;
                }

                if (m_currentRowIndex >= m_configValues.Count)
                {
                    ResetSectionDefaults();
                    return;
                }

                if (IsConfigDisabled(m_currentRowIndex))
                    return;

                var configData = m_configValues[m_currentRowIndex];
                m_soundManager.PlayStaticSound(MenuSounds.Choose);
                m_rowIsSelected = true;
                m_currentEnumIndex = null;
                m_currentEditValue = configData.CfgValue.Clone();
                m_stopwatch.Restart();

                var lockOptions = LockOptions.None;
                if (IsColor(configData.CfgValue, out var color))
                {
                    m_dialog = new ColorDialog(m_config.Window, configData.CfgValue, configData.Attr, color);
                }
                else if (configData.Attr.DialogType != DialogType.Default)
                {
                    switch (configData.Attr.DialogType)
                    {
                        case DialogType.TexturePicker:
                            m_dialog = new TexturePickerDialog(m_config.Window, configData.CfgValue, configData.Attr);
                            break;
                        case DialogType.SoundFontPicker:
                            string fileFilter = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                                ? ".SF2,.SF3"
                                : ".SF2";
                            m_dialog = new FileListDialog(m_config.Window, m_pathsManager, configData.CfgValue, configData.Attr, fileFilter);
                            break;
                        case DialogType.GyroCalibrationDialog:
                            m_dialog = new GyroCalibrationDialog(m_config.Window, m_config.Controller, m_inputManager);
                            break;
                        default:
                            throw new NotImplementedException($"Unimplemented dialog type: {configData.Attr.DialogType}");
                    }
                }
                else if (controllerButton)
                {
                    // If the user is trying to set a numeric value using a gamepad, give them a slider instead of text input.
                    if (m_currentEditValue is ConfigValue<int>)
                    {
                        m_dialog = new SingleSliderDialog(m_config.Window, configData.CfgValue, configData.Attr, (m_currentEditValue as ConfigValue<int>)!.Value);
                    }
                    if (m_currentEditValue is ConfigValue<double>)
                    {
                        m_dialog = new SingleSliderDialog(m_config.Window, configData.CfgValue, configData.Attr, (decimal)(m_currentEditValue as ConfigValue<double>)!.Value);
                    }
                }

                if (m_dialog != null)
                {
                    lockOptions |= LockOptions.AllowMouse;
                    m_dialog.OnClose += Dialog_OnClose;
                }

                if (m_currentEditValue is ConfigValue<bool> boolCfgValue)
                    UpdateBoolOption(input, boolCfgValue, true);

                m_rowEditText.Clear();
                bool isCycleValue = m_currentEditValue is ConfigValue<bool>
                                    || m_currentEditValue.ValueType.BaseType == typeof(Enum)
                                    || configData.Attr.IsDynamicStringCycle;
                if (isCycleValue)
                {
                    m_rowEditText.Append(GetDisplayStringForCurrentValue(m_currentEditValue));
                    OnLockChanged?.Invoke(this,
                        new LockEvent(Lock.Locked, "Press left/right or mouse wheel to change values. Enter to confirm.", lockOptions));
                }
                else
                {
                    OnLockChanged?.Invoke(this, new(Lock.Locked, "Type a new value. Enter to confirm.", lockOptions));
                }
            }

            if (lastRow != m_currentRowIndex)
                m_updateRow = true;
        }
    }

    private void Dialog_OnClose(object? sender, DialogCloseArgs e)
    {
        if (m_dialog == null)
            return;

        if (e.Accepted)
        {
            if (sender is ColorDialog colorDialog)
            {
                m_rowEditText.Clear();
                m_rowEditText.Append(colorDialog.SelectedColor.ToString());
            }
            if (sender is FileListDialog fileDialog)
            {
                string? selectedFilePath = fileDialog.GetSelectedFilePath();
                if (selectedFilePath != null)
                {
                    m_rowEditText.Clear();
                    m_rowEditText.Append(selectedFilePath);
                }
            }
            if (sender is TexturePickerDialog textureDialog)
            {
                m_rowEditText.Clear();
                m_rowEditText.Append(textureDialog.SelectedTexture);
            }
            if (sender is SingleSliderDialog sliderDialog)
            {
                m_rowEditText.Clear();
                m_rowEditText.Append(sliderDialog.SliderValue.ToString(CultureInfo.InvariantCulture));
            }
            SubmitEditRow();
        }
        else
        {
            if (sender is GyroCalibrationDialog gyroDialog)
            {
                // If the user canceled out of gyro calibration, treat that as "clear all gyro calibration".
                gyroDialog.ClearCalibration();
            }
            ReleaseEditRow();
        }

        m_dialog.OnClose -= Dialog_OnClose;
        m_dialog.Dispose();
        m_dialog = null;
    }

    private bool CurrentRowAllowsTextInput()
    {
        var configData = m_configValues[m_currentRowIndex];
        IConfigValue cfgValue = configData.CfgValue;
        bool isBool = cfgValue.ValueType == typeof(bool);
        bool isEnum = cfgValue.ValueType.BaseType != null && cfgValue.ValueType.BaseType == typeof(Enum);
        bool isDynamic = configData.Attr.IsDynamicStringCycle;
        return !(isBool || isEnum || isDynamic);
    }

    private void UpdateBoolOption(IConsumableInput input, ConfigValue<bool> cfgValue, bool force)
    {
        int scroll = input.ConsumeScroll();
        if (!force && !input.ConsumeKeyPressed(Key.Left) && !input.ConsumeKeyPressed(Key.Right)
            && !input.ConsumeKeyPressed(Key.DPadLeft) && !input.ConsumeKeyPressed(Key.DPadRight) && scroll == 0)
            return;

        m_soundManager.PlayStaticSound(MenuSounds.Change);
        bool newValue = !cfgValue.Value;
        cfgValue.Set(newValue);
        m_rowEditText.Clear();
        m_rowEditText.Append(newValue ? ConfigConstants.Yes : ConfigConstants.No);
    }

    private void UpdateEnumOption(IConsumableInput input, IConfigValue cfgValue)
    {
        bool left = input.ConsumeKeyPressed(Key.Left) || input.ConsumeKeyPressed(Key.DPadLeft);
        bool right = input.ConsumeKeyPressed(Key.Right) || input.ConsumeKeyPressed(Key.DPadRight);
        int scroll = input.ConsumeScroll();
        if (m_currentEnumIndex.HasValue && !left && !right && scroll == 0)
            return;

        object currentEnumValue = cfgValue.ObjectValue;
        if (!ConfigEnums.KnownEnumValues.TryGetValue(cfgValue.ValueType, out Array? enumValues))
        {
            return;
        }

        int enumIndex = 0;
        if (m_currentEnumIndex.HasValue)
        {
            enumIndex = m_currentEnumIndex.Value;
        }
        else
        {
            for (; enumIndex < enumValues.Length; enumIndex++)
            {
                var enumVal = enumValues.GetValue(enumIndex);
                if (enumVal?.Equals(currentEnumValue) ?? false)
                    break;
            }
        }

        if (enumIndex >= enumValues.Length)
            return;

        if (scroll != 0)
        {
            enumIndex -= scroll;
            enumIndex %= enumValues.Length;
            if (enumIndex < 0)
                enumIndex = Math.Clamp(enumValues.Length - enumIndex, 0, enumValues.Length - 1);
        }

        if (right)
            enumIndex = (enumIndex + 1) % enumValues.Length;

        if (left)
        {
            if (enumIndex == 0)
                enumIndex = enumValues.Length - 1;
            else
                enumIndex--;
        }

        object nextEnumValue = GetEnumDescription(enumValues.GetValue(enumIndex) ?? "");
        m_rowEditText.Clear();
        m_rowEditText.Append(nextEnumValue);
        m_currentEnumIndex = enumIndex;
        m_soundManager.PlayStaticSound(MenuSounds.Change);
    }

    private void UpdateDynamicStringCycleOption(IConsumableInput input, OptionMenuAttribute attr)
    {
        bool left = input.ConsumeKeyPressed(Key.Left) || input.ConsumeKeyPressed(Key.DPadLeft);
        bool right = input.ConsumeKeyPressed(Key.Right) || input.ConsumeKeyPressed(Key.DPadRight);
        int scroll = input.ConsumeScroll();
        
        if (!left && !right && scroll == 0) return;

        var options = DynamicOptionProvider?.Invoke(attr.Name);
        if (options is not { Count: > 0 }) return;

        string current = m_rowEditText.ToString();
        int index = 0;
        
        for (int i = 0; i < options.Count; i++)
        {
            if (!string.Equals(options[i], current, StringComparison.OrdinalIgnoreCase)) continue;
            index = i;
            break;
        }

        if (scroll != 0)
        {
            index = (index - scroll) % options.Count;
            if (index < 0) index += options.Count;
        }
        else if (right) index = (index + 1) % options.Count;
        else if (left) index = (index == 0) ? options.Count - 1 : index - 1;

        string nextValue = options[index];
        m_rowEditText.Clear();
        m_rowEditText.Append(nextValue);
        m_soundManager.PlayStaticSound(MenuSounds.Change);
    }

    private static string GetDisplayStringForCurrentValue(IConfigValue configValue)
    {
        if (configValue.ValueType == typeof(bool))
            return ((bool)configValue.ObjectValue) ? ConfigConstants.Yes : ConfigConstants.No;

        if (configValue.ValueType == typeof(string))
            return configValue.ObjectValue?.ToString() ?? string.Empty;

        if (!configValue.ValueType.IsAssignableFrom(typeof(double)))
            return GetEnumDescription(configValue.ObjectValue).ToString() ?? "??";

        var doubleValue = Convert.ToDouble(configValue.ObjectValue, CultureInfo.CurrentCulture);
        if (configValue.ValueType == typeof(double) && doubleValue - Math.Truncate(doubleValue) == 0)
            return doubleValue.ToString(CultureInfo.CurrentCulture) + Parsing.DecimalFormat.NumberDecimalSeparator + "0";

        return doubleValue.ToString(CultureInfo.CurrentCulture);
    }

    private static string GetDisplayStringForUserValue(IConfigValue configValue)
    {
        if (configValue.ValueType == typeof(string))
            return configValue.ObjectUserValue?.ToString() ?? string.Empty;

        if (!configValue.ValueType.IsAssignableFrom(typeof(double)))
            return GetEnumDescription(configValue.ObjectUserValue).ToString() ?? "??";

        var doubleValue = Convert.ToDouble(configValue.ObjectUserValue, CultureInfo.CurrentCulture);
        if (configValue.ValueType == typeof(double) && doubleValue - Math.Truncate(doubleValue) == 0)
            return doubleValue.ToString(CultureInfo.CurrentCulture) + Parsing.DecimalFormat.NumberDecimalSeparator + "0";

        return doubleValue.ToString(CultureInfo.CurrentCulture);
    }

    private static string GetDisplayStringForDefaultValue(IConfigValue configValue)
    {
        if (configValue.ValueType == typeof(bool))
            return ((bool)configValue.ObjectDefaultValue) ? ConfigConstants.Yes : ConfigConstants.No;

        if (configValue.ValueType == typeof(string))
            return configValue.ObjectDefaultValue?.ToString() ?? string.Empty;

        if (!configValue.ValueType.IsAssignableFrom(typeof(double)))
            return GetEnumDescription(configValue.ObjectDefaultValue).ToString()
                   ?? configValue.ObjectDefaultValue?.ToString()
                   ?? string.Empty;

        var doubleValue = Convert.ToDouble(configValue.ObjectDefaultValue, CultureInfo.CurrentCulture);
        if (configValue.ValueType == typeof(double) && doubleValue - Math.Truncate(doubleValue) == 0)
            return doubleValue.ToString(CultureInfo.CurrentCulture) + Parsing.DecimalFormat.NumberDecimalSeparator + "0";

        return doubleValue.ToString(CultureInfo.CurrentCulture);
    }

    private static object GetEnumDescription(object value)
    {
        var type = value.GetType();
        if (type.BaseType != typeof(Enum))
            return value;

        if (ConfigEnums.KnownEnumLabels.TryGetValue(type, out Dictionary<Enum, string>? labels)
            && labels.TryGetValue((Enum)value, out string? label))
        {
            return label;
        }

        return value;
    }

    private void UpdateTextEditableOption(IConsumableInput input)
    {
        m_rowEditText.Append(input.ConsumeTypedCharacters());

        if (input.ConsumePressOrContinuousHold(Key.Backspace) && m_rowEditText.Length > 0)
            m_rowEditText.Remove(m_rowEditText.Length - 1, 1);
    }

    private void UpdateSelectedRow(IConsumableInput input)
    {
        if (m_currentEditValue == null)
            return;

        IConfigValue cfgValue = m_currentEditValue;

        if (cfgValue is ConfigValue<bool> boolCfgValue)
            UpdateBoolOption(input, boolCfgValue, false);
        else if (cfgValue.ValueType.BaseType == typeof(Enum))
            UpdateEnumOption(input, cfgValue);
        else if (m_configValues[m_currentRowIndex].Attr.IsDynamicStringCycle)
            UpdateDynamicStringCycleOption(input, m_configValues[m_currentRowIndex].Attr);
        else
            UpdateTextEditableOption(input);

        bool mousePress = input.ConsumeKeyPressed(Key.MouseLeft);
        if (mousePress || input.ConsumeKeyPressed(Key.Enter) || input.ConsumeKeyPressed(Key.ButtonA))
            SubmitEditRow();

        if (input.ConsumeKeyPressed(Key.Escape) || input.ConsumeKeyPressed(Key.MouseRight) || input.ConsumeKeyPressed(Key.ButtonB))
            ReleaseEditRow();

        // Everything should be consumed by the row.
        input.ConsumeAll();
    }

    private void ReleaseEditRow()
    {
        m_soundManager.PlayStaticSound(MenuSounds.Clear);
        m_rowIsSelected = false;
        OnLockChanged?.Invoke(this, new(Lock.Unlocked));
    }

    private void SubmitEditRow()
    {
        m_soundManager.PlayStaticSound(MenuSounds.Choose);
        SubmitRowChanges();
        m_rowIsSelected = false;
        OnLockChanged?.Invoke(this, new(Lock.Unlocked));
    }

    private void SubmitRowChanges()
    {
        if (m_currentEditValue == null)
            return;

        string newValue = m_rowEditText.ToString();

        // If we erase it and submit an empty field, we will treat this the
        // same as exiting, since it could have unintended side effects like
        // an empty string being converted into something "falsey".
        if (newValue == "")
            return;

        (IConfigValue cfgValue, _, ConfigInfoAttribute configAttr) = m_configValues[m_currentRowIndex];
        ConfigSetResult result;

        // This is a hack for enums. The string we render for the user may
        // not be a valid enum when setting, so we use the index instead.
        if (m_currentEnumIndex.HasValue)
        {
            if (ConfigEnums.KnownEnumValues.TryGetValue(cfgValue.ValueType, out Array? enumValues))
            {
                var enumValue = enumValues.GetValue(m_currentEnumIndex.Value);
                result = enumValue == null ? ConfigSetResult.NotSetByBadConversion : cfgValue.Set(enumValue);
            }
            else
            {
                result = ConfigSetResult.NotSetByBadConversion;
            }
        }
        else
        {
            result = cfgValue.Set(newValue);
        }

        if (result == ConfigSetResult.Set)
            OnAttributeChanged?.Invoke(this, configAttr);
        else if (result != ConfigSetResult.Unchanged)
            OnError?.Invoke(this, "Enter a valid value");

        Log.ConditionalTrace($"Config value with '{newValue}'for update result: {result}");
        m_currentEditValue = null;
        SetDisableStates();
    }

    private void AdvanceToValidRow(int direction)
    {
        SetValidRowIndex(direction);

        if (m_currentRowIndex > 0 && m_currentRowIndex < m_configValues.Count && m_configValues[m_currentRowIndex].Attr.Disabled)
            AdvanceToValidRow(direction);

        m_soundManager.PlayStaticSound(MenuSounds.Cursor);
    }

    private void SetValidRowIndex(int direction)
    {
        m_currentRowIndex += direction;
        if (m_currentRowIndex < 0)
            m_currentRowIndex += m_configValues.Count + 1;
        m_currentRowIndex %= m_configValues.Count + 1;
    }

    private bool Flash()
    {
        const long Duration = 400;
        const long HalfDuration = Duration / 2;
        return m_stopwatch.ElapsedMilliseconds % Duration < HalfDuration;
    }

    private void RenderEditAndUnderscore(IHudRenderContext hud, int fontSize, Vec2I pos, out Dimension renderArea, Color textColor)
    {
        hud.Text(m_rowEditText.ToString(), Font, fontSize, (pos.X, pos.Y), out renderArea, window: Align.TopMiddle,
            anchor: Align.TopLeft, color: textColor);

        if (Flash())
        {
            int x = pos.X + renderArea.Width + 1;
            hud.Text("_", Font, fontSize, (x, pos.Y), out _, window: Align.TopMiddle, anchor: Align.TopLeft, color: Color.Yellow);
        }
    }

    private void RenderEditAndSelectionArrows(IHudRenderContext hud, int fontSize, Vec2I pos, out Dimension renderArea, Color textColor)
    {
        if (Flash())
        {
            // To prevent the word from moving, the left arrow needs to be drawn to the
            // left of the word. We have to calculate this.
            Dimension leftArrowArea = hud.MeasureText("<", Font, fontSize);

            hud.Text("<", Font, fontSize, (pos.X - leftArrowArea.Width - 4, pos.Y), out _, window: Align.TopMiddle,
                anchor: Align.TopLeft, color: Color.Yellow);

            hud.Text(m_rowEditText.ToString(), Font, fontSize, (pos.X, pos.Y), out Dimension textArea, window: Align.TopMiddle,
                anchor: Align.TopLeft, color: textColor);
            int accumulatedWidth = textArea.Width + 4;

            hud.Text(">", Font, fontSize, (pos.X + accumulatedWidth, pos.Y), out Dimension rightArrowArea, window: Align.TopMiddle,
                anchor: Align.TopLeft, color: Color.Yellow);
            accumulatedWidth += rightArrowArea.Width;

            int maxHeight = Math.Max(Math.Max(leftArrowArea.Height, textArea.Height), rightArrowArea.Height);
            renderArea = (accumulatedWidth, maxHeight);
        }
        else
        {
            hud.Text(m_rowEditText.ToString(), Font, fontSize, pos, out renderArea, window: Align.TopMiddle,
                anchor: Align.TopLeft, color: textColor);
        }
    }

    protected virtual string GetExtendedHeaderText(out Color desiredColor)
    {
        desiredColor = Color.Firebrick;
        return string.Empty;
    }

    public virtual void Render(IRenderableSurfaceContext ctx, IHudRenderContext hud, int startY, bool didMouseWheelScroll)
    {
        m_menuPositionList.Clear();
        if (m_configValues.Empty())
            return;

        if (didMouseWheelScroll && startY != m_lastY)
        {
            m_lastY = startY;
            m_updateMouse = true;
        }

        int fontSize = m_config.Window.GetMenuSmallFontSize();
        int smallPad = m_config.Window.GetMenuScaled(1);
        int largePad = m_config.Window.GetMenuScaled(8);
        int y = startY;

        hud.Text("Press enter to modify the selected setting", Font, fontSize, (0, y), out Dimension textDimension,
            both: Align.TopMiddle, color: Color.Firebrick);
        y += textDimension.Height + smallPad;

        hud.Text("Press R to reset the selected setting to its default", Font, fontSize, (0, y), out textDimension,
            both: Align.TopMiddle, color: Color.Firebrick);

        var additionalHeader = GetExtendedHeaderText(out Color additionalHeaderColor);
        if (!string.IsNullOrEmpty(additionalHeader))
        {
            y += largePad;
            y += textDimension.Height + smallPad;
            hud.Text(additionalHeader, Font, fontSize, (0, y), out textDimension,
                both: Align.TopMiddle, color: additionalHeaderColor);
        }

        y += largePad;
        y += textDimension.Height;

        int offsetX = m_config.Window.GetMenuScaled(8);
        int spacerY = m_config.Window.GetMenuScaled(8);
        int smallSpacer = m_config.Window.GetMenuScaled(2);
        int colorBoxHeight = hud.MeasureText("I", Font, fontSize).Height;

        for (int i = 0; i < m_configValues.Count; i++)
        {
            (IConfigValue cfgValue, OptionMenuAttribute attr, _) = m_configValues[i];
            (Color attrColor, Color valueColorDefault, Color valueColorCustomized, Color valueColorOverridden) = IsConfigDisabled(i)
                ? (Color.Gray, Color.Gray, Color.Gray, Color.Gray)
                : (Color.Red, Color.White, Color.Yellow, Color.Orange);

            if (attr.Spacer)
                y += spacerY;

            if (i == m_currentRowIndex && m_rowIsSelected)
                attrColor = Color.Yellow;

            string name = attr.Name;
            if (cfgValue is ConfigValueHeader header)
            {
                attrColor = Color.White;
                name = header.HeaderText;
            }

            name = hud.GetEllipsesText(name, Font, fontSize, hud.Dimension.Width / 2 - offsetX);
            hud.Text(name, Font, fontSize, (-offsetX, y), out Dimension attrArea, window: Align.TopMiddle,
                anchor: Align.TopRight, color: attrColor);

            int valueOffsetX = offsetX;
            if (IsColor(cfgValue, out _))
            {
                RenderColorBox(hud, cfgValue, offsetX, y, colorBoxHeight);
                valueOffsetX += colorBoxHeight + smallSpacer;
            }

            Dimension valueArea;
            string displayValue = GetDisplayStringForCurrentValue(cfgValue);
            string displayDefaultValue = GetDisplayStringForDefaultValue(cfgValue);

            Color valueColor = displayValue == displayDefaultValue ? valueColorDefault : valueColorCustomized;
            valueColor = cfgValue.HasTemporaryValue ? valueColorOverridden : valueColor;

            if (i == m_currentRowIndex && m_rowIsSelected)
            {
                if (CurrentRowAllowsTextInput())
                    RenderEditAndUnderscore(hud, fontSize, (valueOffsetX, y), out valueArea, valueColor);
                else
                    RenderEditAndSelectionArrows(hud, fontSize, (valueOffsetX, y), out valueArea, valueColor);
            }
            else
            {
                hud.Text(displayValue, Font, fontSize, (valueOffsetX, y), out valueArea, window: Align.TopMiddle,
                    anchor: Align.TopLeft, color: valueColor);
            }

            if (i == m_currentRowIndex)
                m_selectedRender = (y - startY, y + valueArea.Height - startY);

            if (i == m_currentRowIndex && !m_rowIsSelected)
            {
                var arrowSize = hud.MeasureText("<", Font, fontSize);
                Vec2I arrowLeft = (-offsetX - attrArea.Width - m_config.Window.GetMenuScaled(2), y);
                hud.Text(">", Font, fontSize, arrowLeft, window: Align.TopMiddle, anchor: Align.TopRight, color: Color.White);
                Vec2I arrowRight = (-offsetX + arrowSize.Width + m_config.Window.GetMenuScaled(2), y);
                hud.Text("<", Font, fontSize, arrowRight, window: Align.TopMiddle, anchor: Align.TopRight, color: Color.White);
            }

            int maxHeight = Math.Max(attrArea.Height, valueArea.Height);
            var rowDimensions = new Box2I((0, y + OffsetY), (hud.Dimension.Width, y + maxHeight + OffsetY));
            if (!attr.Disabled)
                m_menuPositionList.Add(rowDimensions, i);

            y += maxHeight + m_config.Window.GetMenuScaled(3);
        }

        string resetText = m_currentRowIndex != m_configValues.Count
            ? "Reload All Defaults"
            : "> Reload All Defaults <";
        hud.Text(resetText, Font, fontSize, (0, y), out Dimension area, window: Align.TopMiddle, anchor: Align.TopMiddle, color: Color.Yellow);
        m_menuPositionList.Add(new Box2I((0, y), (hud.Dimension.Width, y + area.Height)), m_configValues.Count);
        y += area.Height + m_config.Window.GetMenuScaled(3);

        // Handle case where the "Reset" row is selected; this affects auto-scrolling.
        if (m_currentRowIndex == m_configValues.Count)
            m_selectedRender = (y - startY, y + area.Height - startY);

        m_renderHeight = y - startY;

        if (m_updateRow)
        {
            InvokeRowChange();
            m_updateRow = false;
        }

        m_dialog?.Render(ctx, hud);
    }

    public void InvokeRowChange()
    {
        string message = string.Empty;
        if (m_currentRowIndex >= m_configValues.Count)
        {
            message = "Reset all configuration options in this section to their default values.";
        }
        else if (!string.IsNullOrEmpty(m_configValues[m_currentRowIndex].ConfigAttr.Description))
        {
            message = $"{m_configValues[m_currentRowIndex].ConfigAttr.Description} (Default: {GetDisplayStringForDefaultValue(m_configValues[m_currentRowIndex].CfgValue)})";
        }

        OnRowChanged?.Invoke(this, new(m_currentRowIndex, message));
    }

    private static bool IsColor(IConfigValue cfgValue, out Vec3I value)
    {
        if (cfgValue.ObjectValue.GetType() == typeof(Vec3I))
        {
            value = (Vec3I)cfgValue.ObjectValue;
            return true;
        }

        value = default;
        return false;
    }

    private static void RenderColorBox(IHudRenderContext hud, IConfigValue cfgValue, int x, int y, int boxSize)
    {
        var boxColor = new Color((Vec3I)cfgValue.ObjectValue);
        hud.FillBox((x, y, x + boxSize, y + boxSize), Color.White, window: Align.TopMiddle,
            anchor: Align.TopLeft);
        hud.FillBox((x + 1, y + 1, x + boxSize - 1, y + boxSize - 1), boxColor, window: Align.TopMiddle,
            anchor: Align.TopLeft);
    }

    private bool IsConfigDisabled(int rowIndex)
    {
        (IConfigValue cfgValue, OptionMenuAttribute attr, _) = m_configValues[rowIndex];
        return cfgValue.OptionDisabled || attr.Disabled;
    }

    public void OnShow()
    {
        InvokeRowChange();
    }

    public int GetRenderHeight() => m_renderHeight;
    public (int, int) GetSelectedRenderY() => m_selectedRender;
    public void SetToFirstSelection() => m_currentRowIndex = 0;
    public void SetToLastSelection() => m_currentRowIndex = m_configValues.Count - 1;
}