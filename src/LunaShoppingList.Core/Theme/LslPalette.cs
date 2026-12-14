namespace LunaShoppingList.Core.Theme;

/// <summary>
/// The colours the windows draw with, worked out from a <see cref="LslTheme"/>: the same presets and slots as
/// Luna Gil Tracker, with softer blends for tabs, headers and hover states so that text stays readable on every surface.
/// A slot (including a player's own colour) is used as it is where the text on it can be read and the marks on it can be
/// seen, and adjusted only where they cannot. The stored colours are never changed. Colours are packed 0xAABBGGRR values.
/// </summary>
public sealed record LslPalette(
    uint Body, uint Child, uint Popup, uint Border, uint Band, uint Text, uint TextMuted, uint Frame, uint FrameHovered,
    uint FrameActive, uint Header, uint HeaderHovered, uint HeaderActive, uint TabHovered, uint TabActive, uint TabUnfocusedActive,
    uint TableHeader, uint TableHeaderText, uint TableHeaderHovered, uint TableHeaderActive, uint Rule, uint RowAlt,
    uint TextSelected, uint ScrollbarBg, uint ScrollGrab, uint ScrollGrabHover, uint Accent, uint Gain, uint Loss, uint Warning,
    uint Link, uint LinkHovered, uint LinkActive, uint GoodBoxFill, uint GoodBoxBorder, uint BarTrack, uint TableLine)
{
    private const double MinText = ThemeSurfaces.MinTextContrast;
    private const double MinMuted = 3.0;
    private const double MinMark = 3.0;
    // The lines between table columns are pulled toward the text so columns stand apart; ImGui cannot make them thicker.
    private const int TableLinePercent = 45;
    // Some text is drawn see-through: table rows and the vendor column at 0.85, unselected plan options at 0.8.
    private const double RowText = 0.85;
    private const double OptionText = 0.8;
    private const uint Black = 0xFF000000u;
    private const uint White = 0xFFFFFFFFu;

    /// <summary>Works out every colour for a theme. It allocates, so hold the result rather than calling it per widget.</summary>
    /// <param name="theme">The resolved theme.</param>
    /// <returns>The colours.</returns>
    public static LslPalette From(LslTheme theme)
    {
        // The text colour is settled first; every surface is then held to it.
        var t = theme with { Text = DrawnText(theme) };
        var ink = t.Text;
        var away = Extreme(ink);
        var near = away == Black ? White : Black;

        var body = Surface(ThemeSurfaces.BodyColour(t), RowText);
        // When the body had to fall back to the panel, boxes use the alternate panel so they stay distinct from it.
        var boxes = ThemeSurfaces.BodyColour(t) == t.Panel && t.Panel != t.Page && ThemeSurfaces.Contrast(ink, t.PanelAlt) >= MinText
            ? t.PanelAlt
            : t.Panel;
        var child = Surface(boxes, OptionText);
        var popup = Surface(t.Panel, RowText);
        var frame = Surface(t.PanelAlt);
        var rowAlt = Wash(WithAlpha(frame, 0.5), RowText, body, child, popup);
        var band = Or(t.HeaderBg, frame);
        var frameHovered = Surface(ForFrame(t.ButtonHover, Mix(frame, t.Accent, 0.12)));
        var frameActive = Surface(ForFrame(t.ButtonActive, Mix(frame, t.Accent, 0.20)));
        var header = Surface(Mix(popup, t.Selection, 0.12));
        // A hovered plan option is this at half strength over its box.
        var headerHovered = Until(Mix(popup, t.Selection, 0.18), away,
            c => Reads(ink, c) && Reads(ink, Over(WithAlpha(c, 0.5), child), OptionText));
        var headerActive = Surface(Mix(popup, t.Selection, 0.23));
        var optionHover = Over(WithAlpha(headerHovered, 0.5), child);

        // Where status text, muted text and links are drawn.
        uint[] plain = [body, child, Over(rowAlt, body), Over(rowAlt, child), popup, Over(rowAlt, popup)];
        uint[] muted = [.. plain, header, headerHovered, headerActive, frame, frameHovered, frameActive];
        uint[] rest = [.. plain, header, headerHovered, headerActive];

        // Hovering or pressing a link washes it toward the text colour, or away from it where that would hide the link.
        var linkHovered = WithAlpha(ink, 0.06);
        var linkActive = WithAlpha(ink, 0.10);
        var link = Readable(t.Accent, ink, MinText, Washed());
        if (Washed().Any(s => ThemeSurfaces.Contrast(link, s) < MinText))
        {
            linkHovered = WithAlpha(away, 0.06);
            linkActive = WithAlpha(away, 0.10);
            link = Readable(t.Accent, ink, MinText, Washed());
        }

        uint[] Washed() => [.. rest, .. plain.Append(header).SelectMany(s => new[] { Over(linkHovered, s), Over(linkActive, s) })];

        // The plan bar's track, then the mark colour (check marks, radio dots, slider grab, bars) that must show on it.
        uint[] barRows = [child, header, optionHover];
        var barTrack = Until(WithAlpha(t.TextMuted, 0.35), WithAlpha(away, 0.35),
            c => barRows.All(s => ThemeSurfaces.Contrast(near, Over(c, s)) >= MinMark));
        uint[] marked = [frame, frameHovered, frameActive, .. barRows, .. barRows.Select(s => Over(barTrack, s))];
        bool Shows(uint c) => marked.All(s => ThemeSurfaces.Contrast(c, s) >= MinMark);
        var mark = Until(t.Accent, ink, Shows);
        if (!Shows(mark))
            mark = Until(t.Accent, near, Shows);

        // A table header keeps the chosen background; its text moves until it can be read there.
        var headerText = Until(t.HeaderText, Extreme(t.HeaderBg), c => Reads(c, t.HeaderBg));
        uint HeaderState(double amount) =>
            Until(Mix(t.HeaderBg, t.Selection, amount), Extreme(headerText), c => Reads(headerText, c));

        return new LslPalette(
            Body: body, Child: child, Popup: popup, Border: t.Border, Band: band, Text: ink,
            TextMuted: Readable(t.TextMuted, ink, MinMuted, muted),
            Frame: frame, FrameHovered: frameHovered, FrameActive: frameActive,
            Header: header, HeaderHovered: headerHovered, HeaderActive: headerActive,
            TabHovered: Surface(Mix(band, t.Accent, 0.30)), TabActive: Surface(Mix(band, t.Selection, 0.20)),
            TabUnfocusedActive: Surface(Mix(band, t.Selection, 0.15)),
            TableHeader: t.HeaderBg, TableHeaderText: headerText,
            TableHeaderHovered: HeaderState(0.15), TableHeaderActive: HeaderState(0.25),
            Rule: t.Rule, RowAlt: rowAlt, TextSelected: Wash(WithAlpha(t.Selection, 0.35), 1.0, frame),
            ScrollbarBg: t.Panel, ScrollGrab: t.ScrollGrab, ScrollGrabHover: t.ScrollGrabHover, Accent: mark,
            Gain: Readable(t.Gain, ink, MinText, plain),
            Loss: Readable(t.Loss, ink, MinText, plain),
            Warning: Readable(t.Warning, ink, MinText, plain),
            Link: link,
            LinkHovered: linkHovered, LinkActive: linkActive,
            GoodBoxFill: Wash(WithAlpha(t.Gain, 0.28), 1.0, body, child), GoodBoxBorder: WithAlpha(t.Gain, 0.90),
            BarTrack: barTrack,
            TableLine: TableLineColour(t.Rule, ink, body, child, popup));

        // A surface as chosen when the text can be read on it, otherwise moved away from the text until it can.
        uint Surface(uint s, double textAlpha = 1.0) => Until(s, away, c => Reads(ink, c, textAlpha));
        // The same for a see-through colour, judged on what it is laid over.
        uint Wash(uint top, double textAlpha, params uint[] bases) =>
            Until(top, (away & 0x00FFFFFF) | (top & 0xFF000000), c => bases.All(b => Reads(ink, Over(c, b), textAlpha)));
        // The slot when body text can be read on it, otherwise the fallback.
        uint Or(uint slot, uint fallback) => ThemeSurfaces.Contrast(ink, slot) >= MinText ? slot : fallback;
        // Buttons and input boxes also carry grey text (an input box's hint), so a slot kept there must hold that too.
        uint ForFrame(uint slot, uint fallback) => ThemeSurfaces.Contrast(t.TextMuted, slot) >= MinMuted ? Or(slot, fallback) : fallback;
    }

    // The table line: Rule pulled toward the text, but never harder to see than plain Rule on any of the surfaces. Where the
    // full mix would be, the strongest weaker one that is not is used, down to Rule itself.
    internal static uint TableLineColour(uint rule, uint ink, params uint[] surfaces)
    {
        for (var percent = TableLinePercent; percent > 0; percent--)
        {
            var line = Mix(rule, ink, percent / 100.0);
            if (surfaces.All(s => ThemeSurfaces.Contrast(line, s) >= ThemeSurfaces.Contrast(rule, s)))
                return line;
        }

        return rule;
    }

    // The player's text colour when it can be read on the page or the panel; otherwise the nearest colour that can be.
    private static uint DrawnText(LslTheme t)
    {
        // Some surface must be able to carry it see-through too, or no surface could be fixed to suit it.
        static bool Usable(uint ink) => Reads(ink, Extreme(ink), OptionText);
        if (Usable(t.Text) && (Reads(t.Text, t.Page) || Reads(t.Text, t.Panel)))
            return t.Text;
        // Far enough that the see-through uses read too, on the page as well when one colour can serve both, so the
        // preset's own surfaces can stay as they are.
        var end = Extreme(t.Panel);
        var pageToo = Reads(end, t.Page, RowText);
        return Until(t.Text, end, c => Usable(c) && Reads(c, t.Panel, OptionText) && (!pageToo || Reads(c, t.Page, RowText)));
    }

    // Solid and at the given strength: with some hue pairs the see-through text stands out more than the solid one.
    private static bool Reads(uint text, uint surface, double textAlpha = 1.0) =>
        ThemeSurfaces.Contrast(text, surface) >= MinText &&
        ThemeSurfaces.Contrast(Over(WithAlpha(text, textAlpha), surface), surface) >= MinText;

    // Black or white, whichever stands out more against the colour.
    private static uint Extreme(uint colour) =>
        ThemeSurfaces.Contrast(colour, White) >= ThemeSurfaces.Contrast(colour, Black) ? White : Black;

    // The colour moved toward the text colour, only as far as needed to be readable on every surface.
    private static uint Readable(uint colour, uint toward, double min, uint[] surfaces) =>
        Until(colour, toward, c => surfaces.All(s => ThemeSurfaces.Contrast(c, s) >= min));

    // The colour itself if it will do, else moved toward the target in small steps and only as far as needed.
    private static uint Until(uint colour, uint toward, Func<uint, bool> good)
    {
        const int Steps = 20;
        for (var i = 0; i < Steps; i++)
        {
            var candidate = Mix(colour, toward, i / (double)Steps);
            if (good(candidate))
                return candidate;
        }

        return toward;
    }

    private static uint Mix(uint from, uint to, double t)
    {
        uint Channel(int shift)
        {
            var a = (from >> shift) & 0xFF;
            var b = (to >> shift) & 0xFF;
            return (uint)Math.Round(a + ((b - (double)a) * t), MidpointRounding.AwayFromZero) << shift;
        }

        return Channel(0) | Channel(8) | Channel(16) | Channel(24);
    }

    private static uint WithAlpha(uint colour, double factor) =>
        (colour & 0x00FFFFFF) | ((uint)Math.Round(((colour >> 24) & 0xFF) * factor, MidpointRounding.AwayFromZero) << 24);

    // A see-through colour laid over an opaque one.
    private static uint Over(uint top, uint bottom) => Mix(bottom, top | 0xFF000000u, (top >> 24) / 255.0) | 0xFF000000u;
}
