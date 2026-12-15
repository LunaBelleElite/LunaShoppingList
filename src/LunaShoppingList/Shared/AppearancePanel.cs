// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Shopping List (same author, AGPL-3.0).
using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using LunaPluginsLibrary.Theme;

namespace LunaPluginsLibrary.Ui;

/// <summary>
/// The contents of the Appearance tab. An edit goes into the plugin's theme object at once; the save waits until the mouse
/// button is up, so dragging a colour does not write the settings file every frame. "My themes" below it saves named themes
/// as files.
/// </summary>
public sealed class AppearancePanel
{
    private const long NamesRefreshMs = 2000;
    private const long ListLogEveryMs = 60_000;
    private const int NameBoxMaxBytes = ThemeLibrary.MaxNameLength * 4;

    private readonly PluginLook look;
    private readonly IPluginLog log;
    private readonly ThemeLibrary library;
    private readonly PendingSave pending = new();
    private bool pasteFailed;

    // My themes: what the folder held when last read, what is typed and picked, and the line under the buttons.
    private IReadOnlyList<string> themeNames = [];
    private long themeNamesAt = long.MinValue;
    private string themeName = string.Empty;
    private string themeChosen = string.Empty;
    private readonly DeleteConfirm deleteConfirm = new();
    private string themeNote = string.Empty;
    private long nextListLogAt = long.MinValue;

    /// <summary>Draws the Appearance tab of one plugin.</summary>
    /// <param name="look">The plugin's description.</param>
    /// <param name="log">The plugin's log.</param>
    public AppearancePanel(PluginLook look, IPluginLog log)
    {
        ArgumentNullException.ThrowIfNull(look);
        ArgumentNullException.ThrowIfNull(log);
        this.look = look;
        this.log = log;
        library = new ThemeLibrary(look.ThemesFolder, LogLibraryFailure);
        ColourVisionSetting.Use(look.ThemesFolder, LogLibraryFailure);
    }

    /// <summary>Draws the preset picker, colour-vision picker, preview, colour editors, reset, copy, paste and My themes.</summary>
    public void Draw()
    {
        var theme = look.GetTheme();
        if (theme is null)
        {
            ImGui.TextUnformatted(AppearanceText.NoTheme);
            return;
        }

        var colours = ThemeResolver.Resolve(theme, look.Profile);

        DrawPreset(theme);
        DrawColourVision(theme);
        DrawPreview(colours);
        DrawColours(theme, colours);
        DrawNote();
        DrawThemeButtons(theme);
        DrawMyThemes(theme);
    }

    /// <summary>Saves a finished edit, once the left mouse button is up.</summary>
    public void SaveWhenSettled()
    {
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            pending.SaveIfDue(Environment.TickCount64, Save);
        }
    }

    /// <summary>Saves a pending edit now.</summary>
    public void Flush() => pending.SaveNow(Save);

    private void Save()
    {
        look.Save();
        var theme = look.GetTheme();
        log.Information(look.LogLine("Theme changed: preset {Preset}, {Count} custom colours"), theme.PresetId, theme.Overrides.Count);
    }

    private void DrawPreset(ThemeSettings theme)
    {
        var presets = ThemePresets.All;
        var names = presets.Select(p => p.DisplayName).ToArray();
        var index = 0;
        for (var i = 0; i < presets.Count; i++)
        {
            if (presets[i].Id == theme.PresetId)
            {
                index = i;
            }
        }

        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.Combo(AppearanceText.PresetLabel + "##lplAppearancePreset", ref index, names, names.Length))
        {
            // The custom colours stay when the preset changes.
            Apply(ThemeResolver.WithPreset(theme, presets[index].Id));
        }

        Tip.Last(AppearanceText.PresetTip);
    }

    // One choice for every plugin, kept in the themes folder, so it is not part of the theme.
    private void DrawColourVision(ThemeSettings theme)
    {
        // With no themes folder the choice cannot be kept.
        if (string.IsNullOrWhiteSpace(look.ThemesFolder))
        {
            return;
        }

        // In the order of the ColourVision values.
        string[] names =
        [
            AppearanceText.ColourVisionStandard, AppearanceText.ColourVisionRedGreen, AppearanceText.ColourVisionBlueYellow,
        ];
        var index = (int)ColourVisionSetting.Current;
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.Combo(AppearanceText.ColourVisionLabel + "##lplAppearanceColourVision", ref index, names, names.Length))
        {
            ColourVisionSetting.Set((ColourVision)index);
        }

        Tip.Last(AppearanceText.ColourVisionTip);

        if (ColourVisionSetting.Current != ColourVision.Standard && ColourVisionSetting.HasOwnSignalColour(theme, look.Profile))
        {
            ImGui.PushTextWrapPos(0f);
            try
            {
                ImGui.TextDisabled(AppearanceText.ColourVisionOwnColours);
            }
            finally
            {
                ImGui.PopTextWrapPos();
            }
        }
    }

    private void DrawPreview(ThemeColours colours)
    {
        var size = new Vector2(26 * ImGuiHelpers.GlobalScale, 26 * ImGuiHelpers.GlobalScale);
        var slots = look.Profile.PreviewSlots;
        for (var i = 0; i < slots.Count; i++)
        {
            ImGui.ColorButton("##lplAppearancePreview" + i, ToVector(colours[slots[i]]),
                ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.NoPicker | ImGuiColorEditFlags.NoTooltip, size);
            Tip.Last(ThemeSlots.DisplayName(slots[i]));
            ImGui.SameLine();
        }

        ImGui.TextDisabled(AppearanceText.Preview);
    }

    private void DrawColours(ThemeSettings theme, ThemeColours colours)
    {
        foreach (var group in look.Profile.Groups)
        {
            ImGui.TextUnformatted(look.GroupTitle?.Invoke(group) ?? AppearanceText.GroupTitle(group));
            foreach (var slot in look.Profile.SlotsInGroup(group))
            {
                var tip = look.SlotTip?.Invoke(slot) ?? AppearanceText.SlotTip(slot);
                var colour = ToVector(colours[slot]);
                if (ImGui.ColorEdit4("##lplAppearanceColour" + slot, ref colour,
                        ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.Uint8 | ImGuiColorEditFlags.NoInputs
                        | ImGuiColorEditFlags.NoTooltip))
                {
                    Apply(ThemeResolver.SetOverride(theme, slot, ToPacked(colour)));
                }

                Tip.Last(tip);
                ImGui.SameLine();
                ImGui.TextUnformatted(ThemeSlots.DisplayName(slot));
                Tip.Last(tip);
                if (theme.Overrides.ContainsKey(slot.ToString()))
                {
                    ImGui.SameLine();
                    if (ImGui.SmallButton(AppearanceText.ResetSlotButton + "##lplAppearanceReset" + slot))
                    {
                        Apply(ThemeResolver.ResetSlot(theme, slot));
                    }

                    Tip.Last(look.ResetSlotTip ?? AppearanceText.ResetSlotTip);
                }
            }
        }
    }

    private void DrawNote()
    {
        if (string.IsNullOrWhiteSpace(look.AppearanceNote))
        {
            return;
        }

        ImGui.PushTextWrapPos(0f);
        try
        {
            ImGui.TextDisabled(look.AppearanceNote);
        }
        finally
        {
            ImGui.PopTextWrapPos();
        }
    }

    private void DrawThemeButtons(ThemeSettings theme)
    {
        if (ImGui.Button(AppearanceText.ResetAllButton + "##lplAppearanceResetAll"))
        {
            // Colours of slots this plugin does not show are another plugin's business and stay.
            Apply(ThemeResolver.ResetAll(theme, look.Profile));
        }

        Tip.Last(AppearanceText.ResetAllTip);

        if (ImGui.Button(AppearanceText.CopyButton + "##lplAppearanceCopy"))
        {
            ImGui.SetClipboardText(ThemeText.Serialize(theme));
            pasteFailed = false;
        }

        Tip.Last(AppearanceText.CopyTip);

        ImGui.SameLine();
        if (ImGui.Button(AppearanceText.PasteButton + "##lplAppearancePaste"))
        {
            if (ThemeText.TryParse(ImGui.GetClipboardText(), out var parsed))
            {
                Apply(parsed);
            }
            else
            {
                pasteFailed = true;
            }
        }

        Tip.Last(AppearanceText.PasteTip);

        if (pasteFailed)
        {
            DrawError(AppearanceText.PasteFailed);
        }
    }

    // Saved themes. The folder is read every two seconds at most, and again after a change made here.
    private void DrawMyThemes(ThemeSettings theme)
    {
        // A frame without this call (window closed or folded, other tab) takes back a first Delete press.
        deleteConfirm.Shown(ImGui.GetFrameCount());

        if (Environment.TickCount64 >= themeNamesAt)
        {
            RefreshThemeNames();
        }

        ImGui.TextUnformatted(ThemeLibraryText.Heading);
        Tip.Last(AppearanceText.MyThemesTip);

        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##lplAppearanceName", AppearanceText.NameHint, ref themeName, NameBoxMaxBytes);
        Tip.Last(AppearanceText.NameTip);

        var named = ThemeLibrary.TryCleanName(themeName, out var name);
        var typed = themeName.Trim().Length > 0;
        var existing = named && themeNames.Contains(name, StringComparer.OrdinalIgnoreCase);
        ImGui.SameLine();
        ImGui.BeginDisabled(!named);
        try
        {
            // ### keeps the button's id while its label changes.
            if (ImGui.Button((existing ? AppearanceText.ReplaceButton : AppearanceText.SaveButton) + "###lplAppearanceSave"))
            {
                SaveTheme(name, theme);
            }
        }
        finally
        {
            ImGui.EndDisabled();
        }

        Tip.Last(!named ? (typed ? AppearanceText.SaveBadNameTip : AppearanceText.SaveNoNameTip)
            : existing ? AppearanceText.ReplaceTip : AppearanceText.SaveTip);

        if (!named && typed)
        {
            DrawError(ThemeLibraryText.BadName);
        }

        if (themeNames.Count == 0)
        {
            ImGui.TextDisabled(ThemeLibraryText.NoneSaved);
        }
        else
        {
            DrawSavedThemes();
        }

        if (ImGui.Button(AppearanceText.OpenFolderButton + "###lplAppearanceFolder"))
        {
            themeNote = OpenThemesFolder() ? string.Empty : ThemeLibraryText.FolderFailed;
        }

        Tip.Last(AppearanceText.OpenFolderTip);

        if (themeNote.Length > 0)
        {
            ImGui.TextDisabled(themeNote);
        }
    }

    private void DrawSavedThemes()
    {
        var names = themeNames.ToArray();
        var index = Math.Max(0, Array.FindIndex(names, n => string.Equals(n, themeChosen, StringComparison.OrdinalIgnoreCase)));
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.Combo("##lplAppearanceList", ref index, names, names.Length))
        {
            themeName = names[index];
            deleteConfirm.Disarm();
        }

        themeChosen = names[index];
        Tip.Last(AppearanceText.PickTip);

        ImGui.SameLine();
        if (ImGui.Button(AppearanceText.LoadButton + "###lplAppearanceLoad"))
        {
            LoadTheme(themeChosen);
        }

        Tip.Last(AppearanceText.LoadTip);

        // Deleting takes two presses.
        ImGui.SameLine();
        var armed = deleteConfirm.IsArmed(themeChosen);
        if (ImGui.Button((armed ? ThemeLibraryText.ConfirmDeleteEverywhere : AppearanceText.DeleteButton) + "###lplAppearanceDelete")
            && deleteConfirm.Press(themeChosen))
        {
            DeleteTheme(themeChosen);
        }

        Tip.Last(armed ? AppearanceText.DeleteArmedTip : AppearanceText.DeleteTip);
    }

    private void DrawError(string text)
    {
        var theme = look.GetTheme();
        var colour = look.ErrorColour?.Invoke(theme) ?? ThemeResolver.Resolve(theme, look.Profile)[ThemeSlot.Loss];
        ImGui.PushTextWrapPos(0f);
        try
        {
            ImGui.TextColored(ToVector(colour), text);
        }
        finally
        {
            ImGui.PopTextWrapPos();
        }
    }

    private void SaveTheme(string name, ThemeSettings theme)
    {
        deleteConfirm.Disarm();
        var saved = library.Save(name, theme);
        themeNote = saved ? ThemeLibraryText.Saved : ThemeLibraryText.SaveFailed;
        if (saved)
        {
            themeChosen = name;
            log.Information(look.LogLine("Theme saved to the themes folder"));
        }
        else
        {
            log.Warning(look.LogLine("Saving a theme to the themes folder failed"));
        }

        // Read again now: the picker is drawn later in this frame and must find the saved name, or it picks another.
        RefreshThemeNames();
    }

    private void RefreshThemeNames()
    {
        themeNames = library.Names();
        themeNamesAt = Environment.TickCount64 + NamesRefreshMs;
    }

    private void LoadTheme(string name)
    {
        deleteConfirm.Disarm();
        if (library.TryLoad(name, out var loaded))
        {
            themeNote = ThemeLibraryText.Loaded;
            log.Information(look.LogLine("Theme loaded from the themes folder"));
            // Applied and saved to the settings the same way a pasted theme is.
            Apply(loaded);
        }
        else
        {
            themeNote = ThemeLibraryText.LoadFailed;
            log.Warning(look.LogLine("Loading a theme from the themes folder failed: the file is missing, unreadable or not a theme"));
        }
    }

    private void DeleteTheme(string name)
    {
        if (library.Delete(name))
        {
            themeNote = ThemeLibraryText.Deleted;
            log.Information(look.LogLine("Theme deleted from the themes folder"));
        }
        else
        {
            themeNote = ThemeLibraryText.DeleteFailed;
            log.Warning(look.LogLine("Deleting a theme from the themes folder failed"));
        }

        themeNamesAt = long.MinValue;
    }

    private bool OpenThemesFolder()
    {
        if (!library.EnsureFolder())
        {
            return false;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo { FileName = library.Folder, UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            log.Warning(look.LogLine("Could not open the themes folder ({Kind})"), ex.GetType().Name);
            return false;
        }
    }

    // The list is read every two seconds while the tab is shown, so a folder that cannot be read writes one line a minute.
    private void LogLibraryFailure(string operation, Exception ex)
    {
        if (operation == "list")
        {
            var now = Environment.TickCount64;
            if (now < nextListLogAt)
            {
                return;
            }

            nextListLogAt = now + ListLogEveryMs;
        }

        log.Warning(look.LogLine("Themes: the {Operation} step failed ({Kind})"), operation, ex.GetType().Name);
    }

    // The plugin keeps its theme object (which may be of its own derived type); only the contents change.
    private void Apply(ThemeSettings next)
    {
        look.GetTheme().CopyFrom(next);
        pasteFailed = false;
        pending.Mark();
    }

    private static Vector4 ToVector(uint colour) => new(
        (colour & 0xFF) / 255f, ((colour >> 8) & 0xFF) / 255f, ((colour >> 16) & 0xFF) / 255f, ((colour >> 24) & 0xFF) / 255f);

    private static uint ToPacked(Vector4 v) => ThemeColour.FromRgb(Channel(v.X), Channel(v.Y), Channel(v.Z));

    private static byte Channel(float f) => (byte)Math.Clamp((int)MathF.Round(f * 255f), 0, 255);
}
