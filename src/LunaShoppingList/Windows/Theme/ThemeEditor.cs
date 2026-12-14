using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using LunaShoppingList.Core;
using LunaShoppingList.Core.Theme;

namespace LunaShoppingList.Windows.Theme;

/// <summary>
/// The Appearance section of the Settings tab. An edit applies at once; the save waits until the mouse button is up,
/// so dragging a colour does not write the settings file every frame. "My themes" below it saves named themes as files.
/// </summary>
internal sealed class ThemeEditor(Configuration config, IPluginLog log, string themesFolder)
{
    // The list is read every frame the section is drawn, so a folder that cannot be read writes one line a minute.
    private static readonly LogThrottle ListFailures = new(60_000);
    private const long NamesRefreshMs = 2000;
    private const int NameBoxMaxBytes = ThemeLibrary.MaxNameLength * 4;
    private const string PasteFailedText = "That isn't a theme. Copy one from this window.";
    private const string AdjustedText = "Where a colour would make text or marks hard to see, what is drawn is adjusted. Your own colours are kept.";

    private static readonly ThemeSlot[] PreviewSlots =
        [ThemeSlot.Page, ThemeSlot.Panel, ThemeSlot.Accent, ThemeSlot.Text, ThemeSlot.Gain, ThemeSlot.Loss, ThemeSlot.Warning];

    private readonly PendingSave pending = new();
    private bool pasteFailed;

    private readonly ThemeLibrary library = new(themesFolder, (operation, ex) =>
    {
        if (operation != "list" || ListFailures.Allow(operation, Environment.TickCount64))
            log.Warning("Themes: the {Operation} step failed ({Kind})", operation, ex.GetType().Name);
    });

    // My themes: what the folder held when last read, what is typed and picked, and the line under the buttons.
    private IReadOnlyList<string> themeNames = [];
    private long themeNamesAt = long.MinValue;
    private string themeName = string.Empty;
    private string themeChosen = string.Empty;
    private readonly DeleteConfirm deleteConfirm = new();
    private string themeNote = string.Empty;

    /// <summary>Saves a finished edit. Call every frame, whether or not the section is drawn.</summary>
    public void SaveWhenSettled()
    {
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
            pending.SaveIfDue(Environment.TickCount64, Save);
    }

    /// <summary>Saves a pending edit now.</summary>
    public void Flush() => pending.SaveNow(Save);

    private void Save()
    {
        config.Save();
        log.Information("Theme changed: preset {Preset}, {Count} custom colours", config.Theme.PresetId, config.Theme.Overrides.Count);
    }

    public void Draw(LslPalette palette)
    {
        if (!ImGui.CollapsingHeader("Appearance##lslAppearance"))
            return;

        var stored = config.Theme;
        var effective = ThemeResolver.Resolve(stored);

        var presets = ThemePresets.All;
        var names = presets.Select(p => p.DisplayName).ToArray();
        var index = 0;
        for (var i = 0; i < presets.Count; i++)
            if (presets[i].Id == stored.PresetId)
                index = i;

        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.Combo("Preset##lslAppearance", ref index, names, names.Length))
        {
            // The custom colours stay when the preset changes.
            Apply(new ThemeSettings { PresetId = presets[index].Id, Overrides = new Dictionary<string, uint>(stored.Overrides) });
        }
        Tip("Picks the colours everything starts from. Your own colours stay on top.");

        var size = new Vector2(26 * ImGuiHelpers.GlobalScale, 26 * ImGuiHelpers.GlobalScale);
        foreach (var slot in PreviewSlots)
        {
            ImGui.ColorButton("##preview" + slot, LslStyle.ToVector(effective[slot]),
                ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.NoPicker | ImGuiColorEditFlags.NoTooltip, size);
            Tip(ThemeSlots.DisplayName(slot));
            ImGui.SameLine();
        }
        ImGui.TextDisabled("Preview");

        foreach (var group in ThemeSlots.Groups)
        {
            ImGui.TextUnformatted(GroupTitle(group));
            foreach (var slot in ThemeSlots.InGroup(group))
            {
                var colour = LslStyle.ToVector(effective[slot]);
                if (ImGui.ColorEdit4("##theme" + slot, ref colour,
                        ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.Uint8 | ImGuiColorEditFlags.NoInputs))
                    Apply(ThemeResolver.SetOverride(config.Theme, slot, ToPacked(colour)));
                Tip(SlotTip(slot));
                ImGui.SameLine();
                ImGui.TextUnformatted(ThemeSlots.DisplayName(slot));
                Tip(SlotTip(slot));
                if (config.Theme.Overrides.ContainsKey(slot.ToString()))
                {
                    ImGui.SameLine();
                    if (ImGui.SmallButton("Reset##theme" + slot))
                        Apply(ThemeResolver.ResetSlot(config.Theme, slot));
                    Tip("Puts this colour back to the preset's.");
                }
            }
        }

        ImGui.PushTextWrapPos(0f);
        try
        {
            ImGui.TextDisabled(AdjustedText);
        }
        finally
        {
            ImGui.PopTextWrapPos();
        }

        if (ImGui.Button("Reset to preset##lslAppearance"))
            Apply(ThemeResolver.ResetAll(config.Theme));
        Tip("Removes all your own colours and keeps the preset.");

        if (ImGui.Button("Copy theme as text##lslAppearance"))
        {
            ImGui.SetClipboardText(ThemeText.Serialize(config.Theme));
            pasteFailed = false;
        }
        Tip("Copies the preset and your own colours so you can share them.");

        ImGui.SameLine();
        if (ImGui.Button("Paste theme##lslAppearance"))
        {
            if (ThemeText.TryParse(ImGui.GetClipboardText(), out var parsed))
                Apply(parsed);
            else
                pasteFailed = true;
        }
        Tip("Reads a theme copied from this window.");

        if (pasteFailed)
            ImGui.TextColored(LslStyle.ToVector(palette.Loss), PasteFailedText);

        DrawMyThemes(palette);
    }

    // Saved themes. The folder is read every two seconds at most, and again after a change made here.
    private void DrawMyThemes(LslPalette palette)
    {
        // A frame without this call (window closed or folded, other tab, section collapsed) takes back a first Delete press.
        deleteConfirm.Shown(ImGui.GetFrameCount());

        if (Environment.TickCount64 >= themeNamesAt)
            RefreshThemeNames();

        ImGui.TextUnformatted(ThemeLibraryText.Heading);
        Tip("Themes you have saved. Each one is a text file in the themes folder.");

        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##lslThemeName", "Theme name...", ref themeName, NameBoxMaxBytes);
        Tip("The name to save your current colours under.");

        var named = ThemeLibrary.TryCleanName(themeName, out var name);
        var typed = themeName.Trim().Length > 0;
        var existing = named && themeNames.Contains(name, StringComparer.OrdinalIgnoreCase);
        ImGui.SameLine();
        ImGui.BeginDisabled(!named);
        try
        {
            // ### keeps the button's id while its label changes.
            if (ImGui.Button((existing ? "Replace" : "Save") + "###lslThemeSave"))
                SaveTheme(name);
        }
        finally
        {
            ImGui.EndDisabled();
        }
        Tip(!named ? (typed ? "That name can't be used." : "Type a name first.")
            : existing ? "Replaces the saved theme of this name with your current colours."
            : "Saves the preset and your own colours under this name.", ImGuiHoveredFlags.AllowWhenDisabled);

        if (!named && typed)
        {
            ImGui.PushTextWrapPos(0f);
            try
            {
                ImGui.TextColored(LslStyle.ToVector(palette.Loss), ThemeLibraryText.BadName);
            }
            finally
            {
                ImGui.PopTextWrapPos();
            }
        }

        if (themeNames.Count == 0)
            ImGui.TextDisabled(ThemeLibraryText.NoneSaved);
        else
            DrawSavedThemes();

        if (ImGui.Button("Open themes folder###lslThemeFolder"))
            themeNote = OpenThemesFolder() ? string.Empty : ThemeLibraryText.FolderFailed;
        Tip("Opens the folder with your theme files, so you can copy or share them.");

        if (themeNote.Length > 0)
            ImGui.TextDisabled(themeNote);
    }

    private void DrawSavedThemes()
    {
        var names = themeNames.ToArray();
        var index = Math.Max(0, Array.FindIndex(names, n => string.Equals(n, themeChosen, StringComparison.OrdinalIgnoreCase)));
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.Combo("##lslThemeList", ref index, names, names.Length))
        {
            themeName = names[index];
            deleteConfirm.Disarm();
        }
        themeChosen = names[index];
        Tip("Picks one of your saved themes.");

        ImGui.SameLine();
        if (ImGui.Button("Load###lslThemeLoad"))
            LoadTheme(themeChosen);
        Tip("Applies the picked theme in place of your current colours.");

        // Deleting takes two presses.
        ImGui.SameLine();
        var armed = deleteConfirm.IsArmed(themeChosen);
        if (ImGui.Button((armed ? "Confirm delete" : "Delete") + "###lslThemeDelete"))
        {
            if (deleteConfirm.Press(themeChosen))
                DeleteTheme(themeChosen);
        }
        Tip(armed ? "Press to delete the picked theme's file for good." : "Deletes the picked theme. It asks once more first.");
    }

    private void SaveTheme(string name)
    {
        deleteConfirm.Disarm();
        var saved = library.Save(name, config.Theme);
        themeNote = saved ? ThemeLibraryText.Saved : ThemeLibraryText.SaveFailed;
        if (saved)
        {
            themeChosen = name;
            log.Information("Theme saved to the themes folder");
        }
        else
        {
            log.Warning("Saving a theme to the themes folder failed");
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
            log.Information("Theme loaded from the themes folder");
            // Applied and saved to the settings the same way a pasted theme is.
            Apply(loaded);
        }
        else
        {
            themeNote = ThemeLibraryText.LoadFailed;
            log.Warning("Loading a theme from the themes folder failed: the file is missing, unreadable or not a theme");
        }
    }

    private void DeleteTheme(string name)
    {
        if (library.Delete(name))
        {
            themeNote = ThemeLibraryText.Deleted;
            log.Information("Theme deleted from the themes folder");
        }
        else
        {
            themeNote = ThemeLibraryText.DeleteFailed;
            log.Warning("Deleting a theme from the themes folder failed");
        }
        themeNamesAt = long.MinValue;
    }

    private bool OpenThemesFolder()
    {
        if (!library.EnsureFolder())
            return false;
        try
        {
            using var process = Process.Start(new ProcessStartInfo { FileName = library.Folder, UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            log.Warning("Could not open the themes folder ({Kind})", ex.GetType().Name);
            return false;
        }
    }

    private void Apply(ThemeSettings next)
    {
        config.Theme = next;
        pasteFailed = false;
        pending.Mark();
    }

    private static void Tip(string text, ImGuiHoveredFlags flags = ImGuiHoveredFlags.None)
    {
        if (ImGui.IsItemHovered(flags))
            ImGui.SetTooltip(text);
    }

    private static uint ToPacked(Vector4 v) => ThemeColour.FromRgb(Channel(v.X), Channel(v.Y), Channel(v.Z));

    private static byte Channel(float f) => (byte)Math.Clamp((int)MathF.Round(f * 255f), 0, 255);

    private static string GroupTitle(ThemeSlotGroup group) => group switch
    {
        ThemeSlotGroup.Surfaces => "Surfaces",
        ThemeSlotGroup.Text => "Text",
        ThemeSlotGroup.Accents => "Accents",
        _ => "Good news, errors and warnings",
    };

    private static string SlotTip(ThemeSlot slot) => slot switch
    {
        ThemeSlot.Page => "Colours the backdrop behind each window.",
        ThemeSlot.Panel => "Colours boxes, popups and tooltips.",
        ThemeSlot.PanelAlt => "Colours buttons, input boxes and striped rows.",
        ThemeSlot.Rule => "Colours separator lines and table borders.",
        ThemeSlot.Border => "Colours the outlines of windows and boxes.",
        ThemeSlot.HeaderBg => "Colours table headers, and the title bar and tabs.",
        ThemeSlot.Text => "Colours body text.",
        ThemeSlot.TextMuted => "Colours secondary, dimmed text.",
        ThemeSlot.HeaderText => "Colours text on a table header.",
        ThemeSlot.Accent => "Colours world links, check marks and bars.",
        ThemeSlot.ButtonHover => "Colours a button under the pointer.",
        ThemeSlot.ButtonActive => "Colours a button while it is pressed.",
        ThemeSlot.ScrollGrab => "Colours the draggable part of a scrollbar.",
        ThemeSlot.ScrollGrabHover => "Colours the scrollbar grab under the pointer.",
        ThemeSlot.Selection => "Tints selected rows, section headings and tabs.",
        ThemeSlot.Gain => "Colours good news, such as having enough of an item.",
        ThemeSlot.Loss => "Colours errors and a loss of gil.",
        ThemeSlot.Warning => "Colours warnings, such as stale prices.",
        _ => "Colours part of the windows.",
    };
}
