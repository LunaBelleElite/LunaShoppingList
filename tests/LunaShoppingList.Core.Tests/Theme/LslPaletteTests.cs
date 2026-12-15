using LunaPluginsLibrary.Theme;
using LunaShoppingList.Core.Theme;
using static LunaShoppingList.Core.Tests.Theme.ThemeTestHelpers;

namespace LunaShoppingList.Core.Tests.Theme;

/// <summary>The colours the windows actually use: every surface text sits on, checked for all six presets.</summary>
public class LslPaletteTests
{
    // Own alpha composite, so the test does not trust the code under test for what ends up on screen.
    private static uint On(uint top, uint bottom)
    {
        var a = (top >> 24) / 255.0;
        byte C(int shift) => (byte)Math.Round((((top >> shift) & 0xFF) * a) + (((bottom >> shift) & 0xFF) * (1 - a)), MidpointRounding.AwayFromZero);
        return ThemeColour.FromRgb(C(0), C(8), C(16));
    }

    private static uint Alpha(uint colour, double factor) => (colour & 0x00FFFFFF) | ((uint)Math.Round(255 * factor) << 24);

    // The window body, child boxes, striped table rows over both, and tooltips and combos.
    private static (string Name, uint Colour)[] Plain(LslPalette p) =>
    [
        ("Body", p.Body), ("Child", p.Child), ("RowAlt on body", On(p.RowAlt, p.Body)), ("RowAlt on child", On(p.RowAlt, p.Child)),
        ("Popup", p.Popup),
    ];

    private static (string Name, uint Colour)[] Selected(LslPalette p) =>
        [("Header", p.Header), ("HeaderHovered", p.HeaderHovered), ("HeaderActive", p.HeaderActive)];

    private static void AtLeast(double min, string id, uint fg, string what, IEnumerable<(string Name, uint Colour)> surfaces)
    {
        var bad = surfaces.Where(s => Contrast(On(fg, s.Colour), s.Colour) < min)
            .Select(s => $"{s.Name} {Contrast(On(fg, s.Colour), s.Colour):F2}").ToList();
        Assert.True(bad.Count == 0, $"{id} {what}: {string.Join(", ", bad)}");
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void Text_AtLeast4Point5_OnEverySurfaceItSitsOn(string id)
    {
        var p = LslPalette.From(Preset(id));
        var surfaces = Plain(p).Concat(Selected(p)).Concat(
        [
            ("Title and tab band", p.Band), ("Frame and button", p.Frame), ("Frame hovered", p.FrameHovered),
            ("Frame pressed", p.FrameActive), ("Tab hovered", p.TabHovered), ("Tab active", p.TabActive),
            ("Tab active unfocused", p.TabUnfocusedActive), ("Selected text", On(p.TextSelected, p.Frame)),
            ("Good box on body", On(p.GoodBoxFill, p.Body)),
        ]);
        AtLeast(4.5, id, p.Text, "Text", surfaces);
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void SoftenedText_AtLeast4Point5(string id)
    {
        var p = LslPalette.From(Preset(id));
        // The plan option rows draw unselected text at 0.8 alpha; the vendor column draws at 0.85.
        AtLeast(4.5, id, Alpha(p.Text, 0.8), "Text 0.8",
            [("Child", p.Child), ("Option hover", On(Alpha(p.HeaderHovered, 0.5), p.Child))]);
        AtLeast(4.5, id, Alpha(p.Text, 0.85), "Text 0.85", Plain(p));
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void MutedText_AtLeast3_OnEverySurfaceItSitsOn(string id)
    {
        var p = LslPalette.From(Preset(id));
        var surfaces = Plain(p).Concat(Selected(p)).Concat(
            // An input box keeps its grey hint while it is hovered or focused.
            [("Frame", p.Frame), ("Frame hovered", p.FrameHovered), ("Frame pressed", p.FrameActive)]);
        AtLeast(3.0, id, p.TextMuted, "TextMuted", surfaces);
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void EveryPreset_KeepsItsOwnMutedColour(string id)
    {
        var t = Preset(id);
        Assert.Equal(t.TextMuted, LslPalette.From(t).TextMuted);
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void GainLossAndWarningText_AtLeast4Point5(string id)
    {
        var p = LslPalette.From(Preset(id));
        AtLeast(4.5, id, p.Gain, "Gain", Plain(p));
        AtLeast(4.5, id, p.Loss, "Loss", Plain(p));
        AtLeast(4.5, id, p.Warning, "Warning", Plain(p));
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void LinkText_AtLeast4Point5_OnEverySurfaceItSitsOn(string id)
    {
        var p = LslPalette.From(Preset(id));
        // World links sit in child boxes, table rows and route headers; hovering or pressing one lays a wash under it.
        var rest = Plain(p).Concat(Selected(p)).ToList();
        var washed = Plain(p).Append((Name: "Header", Colour: p.Header))
            .SelectMany(s => new[] { (s.Name + " link hovered", On(p.LinkHovered, s.Colour)), (s.Name + " link pressed", On(p.LinkActive, s.Colour)) });
        AtLeast(4.5, id, p.Link, "Link", rest.Concat(washed));
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void TableHeaderText_AtLeast4Point5_AlsoWhenHoveredOrPressed(string id)
    {
        var p = LslPalette.From(Preset(id));
        AtLeast(4.5, id, p.TableHeaderText, "TableHeaderText",
            [("TableHeader", p.TableHeader), ("Hovered", p.TableHeaderHovered), ("Pressed", p.TableHeaderActive)]);
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void Hover_Press_And_Selection_AreVisiblyDifferentFromRest(string id)
    {
        var p = LslPalette.From(Preset(id));
        Assert.NotEqual(p.Frame, p.FrameHovered);
        Assert.NotEqual(p.FrameHovered, p.FrameActive);
        Assert.NotEqual(p.Child, p.Header);
        Assert.NotEqual(p.Header, p.HeaderHovered);
        Assert.NotEqual(p.HeaderHovered, p.HeaderActive);
        Assert.NotEqual(p.Band, p.TabHovered);
        Assert.NotEqual(p.Band, p.TabActive);
        Assert.NotEqual(p.TableHeader, p.TableHeaderHovered);
        Assert.NotEqual(p.Warning, p.Loss);
    }

    private static string Hex(uint c) => ThemeColour.ToHex(c);

    [Fact]
    public void DarkLedger_UsesThePresetColoursAsTheyAre()
    {
        var p = LslPalette.From(Preset("dark-ledger"));
        Assert.Equal("#14120f", Hex(p.Body));
        Assert.Equal("#1c1914", Hex(p.Child));
        Assert.Equal("#1c1914", Hex(p.Popup));
        Assert.Equal("#241f17", Hex(p.Band));
        Assert.Equal("#e8dcc0", Hex(p.Text));
        Assert.Equal("#9a8c70", Hex(p.TextMuted));
        Assert.Equal("#28251e", Hex(p.Frame));
        Assert.Equal("#6fae6a", Hex(p.Gain));
        // The preset Loss (#c86457) is 4.24 on a striped row, so its text form is lifted a step; the slot is unchanged.
        Assert.Equal("#cb7062", Hex(p.Loss));
        Assert.Equal("#e08a3c", Hex(p.Warning));
        Assert.Equal("#c9a24a", Hex(p.Accent));
        Assert.Equal("#241f17", Hex(p.TableHeader));
        Assert.Equal("#e8dcc0", Hex(p.TableHeaderText));
    }

    [Fact]
    public void DarkLedger_BlendsAreTheReadableOnes()
    {
        var p = LslPalette.From(Preset("dark-ledger"));
        // ButtonHover #a1823b and ButtonActive #79612c are too light to read on, so PanelAlt is blended toward Accent
        // at 12 and 20 percent.
        Assert.Equal("#3b3423", Hex(p.FrameHovered));
        Assert.Equal("#483e27", Hex(p.FrameActive));
        // Panel toward Selection at 12, 18 and 23 percent: any stronger and muted text on a pressed row drops under 3.0.
        Assert.Equal("#31291a", Hex(p.Header));
        Assert.Equal("#3b321e", Hex(p.HeaderHovered));
        Assert.Equal("#443920", Hex(p.HeaderActive));
        // Band toward Accent/Selection at 30, 20 and 15 percent.
        Assert.Equal("#564626", Hex(p.TabHovered));
        Assert.Equal("#453921", Hex(p.TabActive));
        Assert.Equal("#3d331f", Hex(p.TabUnfocusedActive));
    }

    [Fact]
    public void LightPresets_DropAHeaderBandTheTextCannotBeReadOn()
    {
        var parchment = Preset("parchment");
        var p = LslPalette.From(parchment);
        Assert.Equal(parchment.PanelAlt, p.Band);
        Assert.Equal(parchment.HeaderBg, p.TableHeader);
        Assert.Equal(parchment.HeaderText, p.TableHeaderText);
        // Gain is under 4.5 on the parchment page, so the text form is nudged toward Text; the slot itself is not changed.
        Assert.NotEqual(parchment.Gain, p.Gain);
    }

    [Fact]
    public void ReadableOverrides_AreKept_UnreadableOnesAreReplaced()
    {
        var dark = Preset("dark-ledger");
        var kept = LslPalette.From(dark with { ButtonHover = Rgb("#302010"), HeaderBg = Rgb("#101820"), Warning = Rgb("#ffff00") });
        Assert.Equal("#302010", Hex(kept.FrameHovered));
        Assert.Equal("#101820", Hex(kept.Band));
        Assert.Equal("#ffff00", Hex(kept.Warning));

        var replaced = LslPalette.From(dark with { HeaderBg = Rgb("#f0f0f0"), Warning = Rgb("#1c1914") });
        Assert.Equal("#28251e", Hex(replaced.Band));
        AtLeast(4.5, "override", replaced.Warning, "Warning", Plain(replaced));

        var muted = LslPalette.From(dark with { TextMuted = Rgb("#1c1914") });
        AtLeast(3.0, "override", muted.TextMuted, "TextMuted", Plain(muted).Concat(Selected(muted)));
    }

    [Fact]
    public void ChildStaysApartFromABodyThatFellBackToThePanel()
    {
        var t = Preset("burgundy-leather");
        var p = LslPalette.From(t);
        Assert.Equal(t.Panel, p.Body);
        Assert.Equal(t.PanelAlt, p.Child);
    }

    [Fact]
    public void Washes_AndAlphaColours_KeepTheirAlpha()
    {
        var p = LslPalette.From(Preset("dark-ledger"));
        Assert.Equal(128u, p.RowAlt >> 24);
        Assert.Equal(89u, p.TextSelected >> 24);
        Assert.Equal(15u, p.LinkHovered >> 24);
        Assert.Equal(26u, p.LinkActive >> 24);
        Assert.Equal(71u, p.GoodBoxFill >> 24);
        Assert.Equal(230u, p.GoodBoxBorder >> 24);
        Assert.Equal(89u, p.BarTrack >> 24);
    }
}
