using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using LunaShoppingList.Core.Theme;

namespace LunaShoppingList.Windows.Theme;

/// <summary>
/// The Appearance section of the Settings tab. An edit applies at once; the save waits until the mouse button is up,
/// so dragging a colour does not write the settings file every frame.
/// </summary>
internal sealed class ThemeEditor(Configuration config, IPluginLog log)
{
    private const string PasteFailedText = "That isn't a theme. Copy one from this window.";
    private const string AdjustedText = "Where a colour would make text or marks hard to see, what is drawn is adjusted. Your own colours are kept.";

    private static readonly ThemeSlot[] PreviewSlots =
        [ThemeSlot.Page, ThemeSlot.Panel, ThemeSlot.Accent, ThemeSlot.Text, ThemeSlot.Gain, ThemeSlot.Loss, ThemeSlot.Warning];

    private readonly PendingSave pending = new();
    private bool pasteFailed;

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
    }

    private void Apply(ThemeSettings next)
    {
        config.Theme = next;
        pasteFailed = false;
        pending.Mark();
    }

    private static void Tip(string text)
    {
        if (ImGui.IsItemHovered())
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
