// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Profit Board (same author, AGPL-3.0).
namespace LunaPluginsLibrary.Theme;

/// <summary>A named, built-in theme.</summary>
/// <param name="Id">The stable id stored in settings.</param>
/// <param name="DisplayName">The name shown to people.</param>
/// <param name="Colours">The colours.</param>
public sealed record ThemePreset(string Id, string DisplayName, ThemeColours Colours);

/// <summary>The built-in presets.</summary>
public static class ThemePresets
{
    /// <summary>The id of the default preset.</summary>
    public const string DefaultId = "dark-ledger";

    /// <summary>Every preset, default first.</summary>
    // 2026-12-11: four colours were nudged (hue kept) to reach 4.5:1 against their Panel:
    // dark-ledger Loss #c4584a to #c86457 (was 4.04), parchment Gain #3d7a38 to #3c7937 (was 4.49),
    // forest-banker Loss #d9685a to #da6d5f (was 4.38), burgundy-leather Gain #3a7a3c to #38763a (was 4.28).
    // The last colour of each row is Warning: amber on the dark panels, dark amber on the light ones.
    public static IReadOnlyList<ThemePreset> All { get; } = new[]
    {
        Make("dark-ledger", "Dark ledger", "#14120f", "#1c1914", "#3a3226", "#c9a24a", "#e8dcc0", "#9a8c70", "#6fae6a", "#c86457", "#241f17", "#e8dcc0", "#ffbf33"),
        Make("parchment", "Parchment", "#e9dcb8", "#f6eed6", "#c4b27c", "#8a2a2a", "#33261a", "#7a6a4c", "#3c7937", "#a8322c", "#5a4630", "#f6eed6", "#855300"),
        Make("ink-blue", "Ink blue", "#0e1729", "#15213a", "#2a3d60", "#7fb5d8", "#dfe6f2", "#8496b6", "#5fc08f", "#e0736b", "#1b2a4a", "#dfe6f2", "#ffbf33"),
        Make("forest-banker", "Forest banker", "#0f1d17", "#162a21", "#2f4a3c", "#d8b45a", "#ece4cc", "#8fa596", "#7cc47f", "#da6d5f", "#1c3328", "#ece4cc", "#ffbf33"),
        Make("burgundy-leather", "Burgundy leather", "#3a1418", "#f3e8cf", "#c9b68a", "#d9b55a", "#33241a", "#7c6a4c", "#38763a", "#a3282b", "#521c22", "#f3e8cf", "#855300"),
        Make("moonlit-plum", "Moonlit plum", "#17121f", "#201a2d", "#3b3052", "#c9b6ee", "#ebe6f5", "#9a90b4", "#78c9a4", "#e07a8c", "#2a2140", "#ebe6f5", "#ffbf33"),
    };

    /// <summary>The default preset.</summary>
    public static ThemePreset Default => All[0];

    /// <summary>Finds a preset by id (ordinal).</summary>
    /// <param name="id">The id.</param>
    /// <param name="preset">The preset when found.</param>
    /// <returns>True when found.</returns>
    public static bool TryGet(string? id, out ThemePreset preset)
    {
        foreach (var p in All)
        {
            if (string.Equals(p.Id, id, StringComparison.Ordinal))
            {
                preset = p;
                return true;
            }
        }

        preset = null!;
        return false;
    }

    private static ThemePreset Make(string id, string name, string page, string panel, string rule, string accent, string text,
        string muted, string gain, string loss, string headerBg, string headerText, string warning)
    {
        var pageC = Hex(page);
        var panelC = Hex(panel);
        var textC = Hex(text);
        var accentC = Hex(accent);
        var ruleC = Hex(rule);

        // A light panel is nudged toward the page, a dark one toward the text.
        var panelAlt = ThemeColour.Blend(panelC, ThemeColour.Luminance(panelC) > 0.5 ? pageC : textC, 0.06);

        var colours = new ThemeColours(new Dictionary<ThemeSlot, uint>
        {
            [ThemeSlot.Page] = pageC,
            [ThemeSlot.Panel] = panelC,
            [ThemeSlot.PanelAlt] = panelAlt,
            [ThemeSlot.Rule] = ruleC,
            [ThemeSlot.Accent] = accentC,
            [ThemeSlot.Text] = textC,
            [ThemeSlot.TextMuted] = Hex(muted),
            [ThemeSlot.HeaderBg] = Hex(headerBg),
            [ThemeSlot.HeaderText] = Hex(headerText),
            [ThemeSlot.Gain] = Hex(gain),
            [ThemeSlot.Loss] = Hex(loss),
            [ThemeSlot.Warning] = Hex(warning),
            [ThemeSlot.Border] = ruleC,
            [ThemeSlot.ButtonHover] = ThemeColour.Scale(accentC, 0.8),
            [ThemeSlot.ButtonActive] = ThemeColour.Scale(accentC, 0.6),
            [ThemeSlot.ScrollGrab] = ruleC,
            [ThemeSlot.ScrollGrabHover] = accentC,
            [ThemeSlot.Selection] = accentC,
        });
        return new ThemePreset(id, name, colours);
    }

    private static uint Hex(string hex) =>
        ThemeColour.TryParseHex(hex, out var c) ? c : throw new ArgumentException("bad preset colour " + hex);
}
