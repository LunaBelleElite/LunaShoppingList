using LunaPluginsLibrary.Theme;
using ThemeSettings = LunaShoppingList.Core.Theme.ThemeSettings;
using LunaShoppingList.Core.Theme;
using Newtonsoft.Json;
using static LunaShoppingList.Core.Tests.Theme.ThemeTestHelpers;

namespace LunaShoppingList.Core.Tests.Theme;

/// <summary>
/// Whatever colours a player picks, what is drawn must stay readable. Sweeps every preset with every slot set to hostile
/// colours, plus seeded random themes, and checks each colour on each surface it is drawn on.
/// </summary>
public class ThemeCustomColourSweepTests
{
    private static uint On(uint top, uint bottom)
    {
        var a = (top >> 24) / 255.0;
        byte C(int shift) => (byte)Math.Round((((top >> shift) & 0xFF) * a) + (((bottom >> shift) & 0xFF) * (1 - a)), MidpointRounding.AwayFromZero);
        return ThemeColour.FromRgb(C(0), C(8), C(16));
    }

    private static uint Alpha(uint colour, double factor) => (colour & 0x00FFFFFF) | ((uint)Math.Round(255 * factor) << 24);

    private static IEnumerable<(string Name, LslTheme Theme)> Themes()
    {
        string[] hostile = ["#000000", "#ffffff", "#f0f0f0", "#202020", "#777777", "#808080", "#ffff00", "#0000ff", "#c9a24a"];
        foreach (var id in PresetIds)
        {
            var preset = Preset(id);
            yield return (id, preset);
            foreach (var slot in ThemeSlots.All)
            {
                foreach (var hex in hostile)
                    yield return ($"{id} {slot}={hex}", preset.With(slot, Rgb(hex)));
                foreach (var other in new[] { ThemeSlot.Page, ThemeSlot.Panel, ThemeSlot.Text, ThemeSlot.Accent })
                    yield return ($"{id} {slot}={other}", preset.With(slot, preset[other]));
            }

            // Page and panel at opposite ends, which no single text colour can read on.
            foreach (var text in hostile)
            {
                yield return ($"{id} split text={text}", preset with { Page = Rgb("#000000"), Panel = Rgb("#ffffff"), Text = Rgb(text) });
                yield return ($"{id} split2 text={text}", preset with { Page = Rgb("#ffffff"), Panel = Rgb("#000000"), PanelAlt = Rgb("#ffffff"), Text = Rgb(text) });
                yield return ($"{id} mid text={text}", preset with { Page = Rgb("#777777"), Panel = Rgb("#777777"), Text = Rgb(text) });
            }
        }

        var random = new Random(1234);
        for (var i = 0; i < 4000; i++)
        {
            var theme = Preset("dark-ledger");
            foreach (var slot in ThemeSlots.All)
                theme = theme.With(slot, 0xFF000000u | (uint)random.Next(0x1000000));
            yield return ($"random {i}", theme);
        }
    }

    private static void Sweep(Func<LslPalette, IEnumerable<(string What, uint Fg, uint Surface, double Min)>> checks)
    {
        var bad = new List<string>();
        var count = 0;
        foreach (var (name, theme) in Themes())
        {
            var palette = LslPalette.From(theme);
            foreach (var (what, fg, surface, min) in checks(palette))
            {
                var ratio = Contrast(On(fg, surface), surface);
                if (ratio >= min)
                    continue;
                count++;
                if (bad.Count < 8)
                    bad.Add($"{name}: {what} {ratio:F2} < {min}");
            }
        }

        Assert.True(count == 0, $"{count} failures, for example: {string.Join("; ", bad)}");
    }

    private static uint OptionHover(LslPalette p) => On(Alpha(p.HeaderHovered, 0.5), p.Child);

    private static (string Name, uint Colour)[] Plain(LslPalette p) =>
    [
        ("Body", p.Body), ("Child", p.Child), ("Popup", p.Popup), ("RowAlt on body", On(p.RowAlt, p.Body)),
        ("RowAlt on child", On(p.RowAlt, p.Child)), ("RowAlt on popup", On(p.RowAlt, p.Popup)),
    ];

    private static (string Name, uint Colour)[] Headers(LslPalette p) =>
        [("Header", p.Header), ("HeaderHovered", p.HeaderHovered), ("HeaderActive", p.HeaderActive)];

    private static (string Name, uint Colour)[] Frames(LslPalette p) =>
        [("Frame", p.Frame), ("FrameHovered", p.FrameHovered), ("FrameActive", p.FrameActive)];

    [Fact]
    public void AnyColours_BodyText_IsReadableOnEverySurfaceItSitsOn() => Sweep(p =>
        Plain(p).Concat(Headers(p)).Concat(Frames(p)).Concat(
        [
            ("Band", p.Band), ("TabHovered", p.TabHovered), ("TabActive", p.TabActive), ("TabUnfocusedActive", p.TabUnfocusedActive),
            // Over Frame only: the presets themselves are under 4.5 for a selection in a hovered or focused box.
            ("Selected text", On(p.TextSelected, p.Frame)),
            ("Good box on body", On(p.GoodBoxFill, p.Body)), ("Good box on child", On(p.GoodBoxFill, p.Child)),
        ]).Select(s => ("Text on " + s.Item1, p.Text, s.Item2, 4.5)));

    [Fact]
    public void AnyColours_SoftenedText_IsStillReadable() => Sweep(p =>
        Plain(p).Select(s => ("Text 0.85 on " + s.Name, Alpha(p.Text, 0.85), s.Colour, 4.5)).Concat(
        [
            ("Text 0.8 on Child", Alpha(p.Text, 0.8), p.Child, 4.5),
            ("Text 0.8 on option hover", Alpha(p.Text, 0.8), OptionHover(p), 4.5),
        ]));

    [Fact]
    public void AnyColours_MutedText_AtLeast3() => Sweep(p =>
        Plain(p).Concat(Headers(p)).Concat(Frames(p)).Select(s => ("Muted on " + s.Item1, p.TextMuted, s.Item2, 3.0)));

    [Fact]
    public void AnyColours_TableHeaderText_IsReadable() => Sweep(p =>
        new[] { ("TableHeader", p.TableHeader), ("Hovered", p.TableHeaderHovered), ("Pressed", p.TableHeaderActive) }
            .Select(s => ("TableHeaderText on " + s.Item1, p.TableHeaderText, s.Item2, 4.5)));

    [Fact]
    public void AnyColours_StatusText_IsReadable() => Sweep(p =>
        Plain(p).SelectMany(s => new[]
        {
            ("Gain on " + s.Name, p.Gain, s.Colour, 4.5), ("Loss on " + s.Name, p.Loss, s.Colour, 4.5),
            ("Warning on " + s.Name, p.Warning, s.Colour, 4.5),
        }));

    [Fact]
    public void AnyColours_LinkText_IsReadable_AlsoHoveredAndPressed() => Sweep(p =>
        Plain(p).Concat(Headers(p))
            .Concat(Plain(p).Append((Name: "Header", Colour: p.Header)).SelectMany(s => new[]
            {
                (s.Item1 + " link hovered", On(p.LinkHovered, s.Item2)), (s.Item1 + " link pressed", On(p.LinkActive, s.Item2)),
            }))
            .Select(s => ("Link on " + s.Item1, p.Link, s.Item2, 4.5)));

    [Fact]
    public void AnyColours_MarksAndPlanBars_CanBeSeen() => Sweep(p =>
        Frames(p).Concat(
        [
            ("Child", p.Child), ("Selected option", p.Header), ("Option hover", OptionHover(p)),
            ("Bar track", On(p.BarTrack, p.Child)), ("Bar track on selected", On(p.BarTrack, p.Header)),
            ("Bar track on hover", On(p.BarTrack, OptionHover(p))),
        ]).Select(s => ("Mark on " + s.Item1, p.Accent, s.Item2, 3.0)));

    [Fact]
    public void ColoursThatCanBeRead_AreDrawnAsThePlayerSetThem()
    {
        var p = LslPalette.From(Preset("dark-ledger") with
        {
            Text = Rgb("#ffffff"), Page = Rgb("#000000"), Panel = Rgb("#101020"), PanelAlt = Rgb("#181830"),
            HeaderBg = Rgb("#002040"), HeaderText = Rgb("#ffff80"), Accent = Rgb("#40ff40"),
        });
        Assert.Equal("#ffffff", ThemeColour.ToHex(p.Text));
        Assert.Equal("#000000", ThemeColour.ToHex(p.Body));
        Assert.Equal("#101020", ThemeColour.ToHex(p.Child));
        Assert.Equal("#101020", ThemeColour.ToHex(p.Popup));
        Assert.Equal("#181830", ThemeColour.ToHex(p.Frame));
        Assert.Equal("#002040", ThemeColour.ToHex(p.TableHeader));
        Assert.Equal("#ffff80", ThemeColour.ToHex(p.TableHeaderText));
        Assert.Equal("#40ff40", ThemeColour.ToHex(p.Accent));
    }

    // A text colour that reads on neither the page nor the panel is what gets adjusted, not the preset's surfaces.
    [Fact]
    public void TextThatReadsOnNeitherPageNorPanel_IsAdjusted_AndThePresetSurfacesStay()
    {
        var parchment = Preset("parchment");
        var p = LslPalette.From(parchment with { Text = Rgb("#f4ecd8") });
        Assert.NotEqual("#f4ecd8", ThemeColour.ToHex(p.Text));
        Assert.Equal(parchment.Page, p.Body);
        Assert.Equal(parchment.Panel, p.Popup);
        Assert.Equal(parchment.Panel, p.Child);
    }

    [Fact]
    public void UnreadableHeaderText_KeepsTheChosenHeaderBackground()
    {
        var p = LslPalette.From(Preset("dark-ledger") with { HeaderBg = Rgb("#f0f0f0") });
        Assert.Equal("#f0f0f0", ThemeColour.ToHex(p.TableHeader));
        Assert.NotEqual("#e8dcc0", ThemeColour.ToHex(p.TableHeaderText));
    }

    [Theory]
    [InlineData("dark-ledger", "#c9a24a")]
    [InlineData("parchment", "#8a2a2a")]
    [InlineData("ink-blue", "#7fb5d8")]
    [InlineData("forest-banker", "#d8b45a")]
    [InlineData("burgundy-leather", "#755e34")]
    [InlineData("moonlit-plum", "#c9b6ee")]
    public void Presets_DrawMarksInTheirAccent_ExceptBurgundyWhereItCouldNotBeSeen(string id, string mark)
    {
        Assert.Equal(mark, ThemeColour.ToHex(LslPalette.From(Preset(id)).Accent));
    }

    // ---- stored settings with wrong-typed values ----

    private sealed class Stored
    {
        public int MaxListingAgeHours { get; set; }

        public ThemeSettings Theme { get; set; } = new();
    }

    private static readonly JsonSerializerSettings DalamudLike = new() { TypeNameHandling = TypeNameHandling.Objects };

    private static (Stored Stored, ThemeSettings Theme) Load(string json)
    {
        var stored = JsonConvert.DeserializeObject<Stored>(json, DalamudLike)!;
        return (stored, ThemeResolver.Repair(stored.Theme, out _));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("null")]
    [InlineData("\"#ffffff\"")]
    [InlineData("true")]
    [InlineData("1.5")]
    [InlineData("4294967296")]
    [InlineData("99999999999999999999999")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void OneBadColour_IsDropped_AndEverythingElseIsKept(string bad)
    {
        var (stored, theme) = Load(
            $$$$"""{"MaxListingAgeHours":7,"Theme":{"PresetId":"parchment","Overrides":{"Text":{{{{bad}}}},"Gain":4278255360}}}""");

        Assert.Equal(7, stored.MaxListingAgeHours);
        Assert.Equal("parchment", theme.PresetId);
        var only = Assert.Single(theme.Overrides);
        Assert.Equal("Gain", only.Key);
        Assert.Equal(4278255360u, only.Value);
    }

    [Theory]
    [InlineData("\"parchment\"")]
    [InlineData("5")]
    [InlineData("1.5")]
    [InlineData("true")]
    public void ThemeThatIsNotAnObject_LoadsAsTheDefault(string bad)
    {
        var (stored, theme) = Load($$$$"""{"Theme":{{{{bad}}}},"MaxListingAgeHours":7}""");

        Assert.Equal(7, stored.MaxListingAgeHours);
        Assert.Equal(ThemePresets.DefaultId, theme.PresetId);
        Assert.Empty(theme.Overrides);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("5")]
    public void WrongTypedPresetId_KeepsTheColours(string bad)
    {
        var (_, theme) = Load($$$$"""{"Theme":{"PresetId":{{{{bad}}}},"Overrides":{"Gain":4278255360}}}""");

        Assert.Equal(ThemePresets.DefaultId, theme.PresetId);
        Assert.Equal(4278255360u, Assert.Single(theme.Overrides).Value);
    }

    // The shape the previous development build saved: the table carries its own $type.
    [Fact]
    public void SettingsSavedWithATypedColourTable_StillLoad()
    {
        const string Json = """
            {"Theme":{"$type":"LunaShoppingList.Core.Theme.ThemeSettings, LunaShoppingList.Core","PresetId":"ink-blue",
            "Overrides":{"$type":"System.Collections.Generic.Dictionary`2[[System.String, System.Private.CoreLib],[System.UInt32, System.Private.CoreLib]], System.Private.CoreLib","Text":4294967295}}}
            """;

        var (_, theme) = Load(Json);

        Assert.Equal("ink-blue", theme.PresetId);
        Assert.Equal(4294967295u, Assert.Single(theme.Overrides).Value);
    }

    // What is written now must survive a hand edit, "$type" markers and all.
    [Fact]
    public void SettingsSavedNow_SurviveAHandEditedColour()
    {
        var saved = new Stored { MaxListingAgeHours = 7, Theme = new ThemeSettings { PresetId = "ink-blue" } };
        saved.Theme.Overrides["Text"] = 4294967295u;
        saved.Theme.Overrides["Gain"] = 4278255360u;
        var json = JsonConvert.SerializeObject(saved, DalamudLike);
        Assert.Contains("4294967295", json, StringComparison.Ordinal);

        var (stored, theme) = Load(json.Replace("4294967295", "\"white\"", StringComparison.Ordinal));

        Assert.Equal(7, stored.MaxListingAgeHours);
        Assert.Equal("ink-blue", theme.PresetId);
        Assert.Equal("Gain", Assert.Single(theme.Overrides).Key);
    }
}
