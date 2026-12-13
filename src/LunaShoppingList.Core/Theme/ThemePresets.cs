namespace LunaShoppingList.Core.Theme;

/// <summary>A named, built-in theme.</summary>
/// <param name="Id">The stable id stored in settings.</param>
/// <param name="DisplayName">The name shown to people.</param>
/// <param name="Theme">The colours.</param>
public sealed record ThemePreset(string Id, string DisplayName, LslTheme Theme);

/// <summary>The built-in presets.</summary>
public static class ThemePresets
{
    /// <summary>The id of the default preset.</summary>
    public const string DefaultId = "dark-ledger";

    /// <summary>Every preset, default first.</summary>
    // 2026-12-11: four colours were nudged from the brief (hue kept) to reach 4.5:1 against their Panel:
    // dark-ledger Loss #c4584a -> #c86457 (was 4.04), parchment Gain #3d7a38 -> #3c7937 (was 4.49),
    // forest-banker Loss #d9685a -> #da6d5f (was 4.38), burgundy-leather Gain #3a7a3c -> #38763a (was 4.28).
    // 2026-12-12: the last colour of each row is Warning (owner's decision): orange, so it stays apart from the red Loss.
    public static IReadOnlyList<ThemePreset> All { get; } = new[]
    {
        Make("dark-ledger", "Dark ledger", "#14120f", "#1c1914", "#3a3226", "#c9a24a", "#e8dcc0", "#9a8c70", "#6fae6a", "#c86457", "#241f17", "#e8dcc0", "#e08a3c"),
        Make("parchment", "Parchment", "#e9dcb8", "#f6eed6", "#c4b27c", "#8a2a2a", "#33261a", "#7a6a4c", "#3c7937", "#a8322c", "#5a4630", "#f6eed6", "#8a4b00"),
        Make("ink-blue", "Ink blue", "#0e1729", "#15213a", "#2a3d60", "#7fb5d8", "#dfe6f2", "#8496b6", "#5fc08f", "#e0736b", "#1b2a4a", "#dfe6f2", "#e8a04c"),
        Make("forest-banker", "Forest banker", "#0f1d17", "#162a21", "#2f4a3c", "#d8b45a", "#ece4cc", "#8fa596", "#7cc47f", "#da6d5f", "#1c3328", "#ece4cc", "#e89a4e"),
        Make("burgundy-leather", "Burgundy leather", "#3a1418", "#f3e8cf", "#c9b68a", "#d9b55a", "#33241a", "#7c6a4c", "#38763a", "#a3282b", "#521c22", "#f3e8cf", "#8f4a00"),
        Make("moonlit-plum", "Moonlit plum", "#17121f", "#201a2d", "#3b3052", "#c9b6ee", "#ebe6f5", "#9a90b4", "#78c9a4", "#e07a8c", "#2a2140", "#ebe6f5", "#e8a85c"),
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
        var panelAlt = Blend(panelC, Lightness(panelC) > 0.5 ? pageC : textC, 0.06);

        var theme = new LslTheme(
            Page: pageC, Panel: panelC, PanelAlt: panelAlt, Rule: ruleC, Accent: accentC, Text: textC,
            TextMuted: Hex(muted), HeaderBg: Hex(headerBg), HeaderText: Hex(headerText), Gain: Hex(gain), Loss: Hex(loss),
            Border: ruleC, ButtonHover: Scale(accentC, 0.8), ButtonActive: Scale(accentC, 0.6), ScrollGrab: ruleC,
            ScrollGrabHover: accentC, Selection: accentC, Warning: Hex(warning));
        return new ThemePreset(id, name, theme);
    }

    private static uint Hex(string hex) =>
        ThemeColour.TryParseHex(hex, out var c) ? c : throw new ArgumentException("bad preset colour " + hex);

    private static byte Ch(uint c, int shift) => (byte)((c >> shift) & 0xFF);

    private static uint Blend(uint from, uint to, double t)
    {
        byte Mix(int shift) => (byte)Math.Round(Ch(from, shift) + (Ch(to, shift) - Ch(from, shift)) * t, MidpointRounding.AwayFromZero);
        return ThemeColour.FromRgb(Mix(0), Mix(8), Mix(16));
    }

    private static uint Scale(uint c, double f)
    {
        byte S(int shift) => (byte)Math.Round(Ch(c, shift) * f, MidpointRounding.AwayFromZero);
        return ThemeColour.FromRgb(S(0), S(8), S(16));
    }

    private static double Lightness(uint c)
    {
        static double L(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * L(Ch(c, 0)) + 0.7152 * L(Ch(c, 8)) + 0.0722 * L(Ch(c, 16));
    }
}
