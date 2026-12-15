using LunaPluginsLibrary.Theme;
using ThemeSettings = LunaShoppingList.Core.Theme.ThemeSettings;
using LunaShoppingList.Core.Theme;
using static LunaShoppingList.Core.Tests.Theme.ThemeTestHelpers;

namespace LunaShoppingList.Core.Tests.Theme;

/// <summary>
/// The library picks gain, loss and warning colours that stay apart for each colour-vision choice; LslPalette then moves a
/// colour toward the text colour wherever it could not be read. These hold that second step to leaving the three apart.
/// The measure is CIE76 distance in Lab after a Machado, Oliveira and Fernandes (2009) simulation at full severity (the
/// library's own measure, and its own bar is 30). A just-noticeable difference is about 2.3, so 25 is a plain difference;
/// the bar sits below 30 because making a colour readable on a page darker than its panel may cost a few points (it costs
/// 4 for parchment under red-green today).
/// </summary>
[Collection(ColourVisionCollection.Name)]
public sealed class ColourVisionAdjustmentTests : IDisposable
{
    private const double Apart = 25;
    // The most the readability step may cost, measured on the presets: 4.1 (parchment, red-green), with room.
    private const double MostLost = 6;

    private static readonly double[] Normal = [1, 0, 0, 0, 1, 0, 0, 0, 1];
    private static readonly double[] Protan = [0.152286, 1.052583, -0.204868, 0.114503, 0.786281, 0.099216, -0.003882, -0.048116, 1.051998];
    private static readonly double[] Deutan = [0.367322, 0.860646, -0.227968, 0.280085, 0.672501, 0.047413, -0.011820, 0.042940, 0.968881];
    private static readonly double[] Tritan = [1.255528, -0.076749, -0.178779, -0.078411, 0.930809, 0.147602, 0.004733, 0.691367, 0.303900];

    private readonly string root = Path.Combine(Path.GetTempPath(), "lsl-vision-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        ColourVisionSetting.Use(null);
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    private void Choose(ColourVision vision)
    {
        ColourVisionSetting.Use(Path.Combine(root, "LunaThemes"));
        Assert.True(ColourVisionSetting.Set(vision));
    }

    private static double[][] Simulations(ColourVision vision) => vision switch
    {
        ColourVision.RedGreen => [Protan, Deutan],
        ColourVision.BlueYellow => [Tritan],
        _ => [Normal],
    };

    public static IEnumerable<object[]> PresetsByVision() =>
        from vision in new[] { ColourVision.Standard, ColourVision.RedGreen, ColourVision.BlueYellow }
        from id in PresetIds
        select new object[] { vision, id };

    // Own colours that leave the surfaces readable, so that it is only the colours' own readability being worked on.
    public static IEnumerable<object[]> OwnColoursByVision() =>
        from vision in new[] { ColourVision.Standard, ColourVision.RedGreen, ColourVision.BlueYellow }
        from own in new[]
        {
            ("dark-ledger", ThemeSlot.Text, "#ffffff"), ("dark-ledger", ThemeSlot.Page, "#202020"),
            ("parchment", ThemeSlot.Text, "#000000"), ("parchment", ThemeSlot.Page, "#ffffff"),
        }
        select new object[] { vision, own.Item1, own.Item2, own.Item3 };

    // The three colours as drawn, and as the library resolved them before this plugin's readability step.
    private static (uint[] Drawn, uint[] Resolved) Colours(ThemeSettings settings)
    {
        var palette = LslLook.PaletteFor(settings);
        var resolved = ThemeResolver.Resolve(settings, LslLook.Profile);
        return ([palette.Gain, palette.Loss, palette.Warning], [resolved[ThemeSlot.Gain], resolved[ThemeSlot.Loss], resolved[ThemeSlot.Warning]]);
    }

    private static double Closest(uint[] colours, ColourVision vision)
    {
        var closest = double.MaxValue;
        foreach (var matrix in Simulations(vision))
            for (var i = 0; i < colours.Length; i++)
                for (var j = i + 1; j < colours.Length; j++)
                    closest = Math.Min(closest, Distance(colours[i], colours[j], matrix));
        return closest;
    }

    private void AssertStaysApart(ColourVision vision, ThemeSettings settings, string what)
    {
        Choose(vision);
        var (drawn, resolved) = Colours(settings);
        var before = Closest(resolved, vision);
        var after = Closest(drawn, vision);

        Assert.True(after >= Apart, $"{what} {vision}: the drawn gain, loss and warning are only {after:F1} apart ({string.Join(" ", drawn.Select(ThemeColour.ToHex))})");
        Assert.True(before - after <= MostLost, $"{what} {vision}: readability moved them from {before:F1} to {after:F1} apart");
    }

    [Theory]
    [MemberData(nameof(PresetsByVision))]
    public void Preset_GainLossAndWarning_StayApartAfterTheReadabilityStep(ColourVision vision, string id)
        => AssertStaysApart(vision, new ThemeSettings { PresetId = id }, id);

    [Theory]
    [MemberData(nameof(OwnColoursByVision))]
    public void WithOwnColours_GainLossAndWarning_StayApartAfterTheReadabilityStep(ColourVision vision, string id, ThemeSlot slot, string hex)
    {
        var settings = new ThemeSettings { PresetId = id };
        settings.Overrides[slot.ToString()] = Rgb(hex);

        AssertStaysApart(vision, settings, $"{id} {slot}={hex}");
    }

    // The measure must be able to fail: without the safe colours the preset's own green and red are close to a deuteranope.
    [Fact]
    public void TheMeasure_SeesTheStandardColoursAsCloseUnderRedGreen()
    {
        Choose(ColourVision.Standard);
        var (drawn, _) = Colours(new ThemeSettings());

        Assert.True(Distance(drawn[0], drawn[1], Deutan) < Apart, $"{Distance(drawn[0], drawn[1], Deutan):F1}");
    }

    [Theory]
    [InlineData(ColourVision.RedGreen)]
    [InlineData(ColourVision.BlueYellow)]
    public void ChoosingAVision_ChangesWhatIsDrawn_AndOnlyTheSignalColoursAndWhatFollowsGain(ColourVision vision)
    {
        Choose(ColourVision.Standard);
        var standard = LslLook.PaletteFor(new ThemeSettings());
        Choose(vision);
        var safe = LslLook.PaletteFor(new ThemeSettings());

        Assert.NotEqual(standard.Gain, safe.Gain);
        Assert.NotEqual(standard.Loss, safe.Loss);
        // The good-news box is drawn from the gain colour, so it follows it.
        Assert.Equal(
            standard with { Gain = 0, Loss = 0, Warning = 0, GoodBoxFill = 0, GoodBoxBorder = 0 },
            safe with { Gain = 0, Loss = 0, Warning = 0, GoodBoxFill = 0, GoodBoxBorder = 0 });
    }

    private static double Distance(uint a, uint b, double[] matrix)
    {
        var x = Lab(a, matrix);
        var y = Lab(b, matrix);
        return Math.Sqrt(x.Zip(y, (p, q) => (p - q) * (p - q)).Sum());
    }

    private static double[] Lab(uint colour, double[] matrix)
    {
        double Linear(int shift)
        {
            var s = ((colour >> shift) & 0xFF) / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        double[] rgb = [Linear(0), Linear(8), Linear(16)];
        var seen = Enumerable.Range(0, 3)
            .Select(row => Math.Clamp((matrix[row * 3] * rgb[0]) + (matrix[(row * 3) + 1] * rgb[1]) + (matrix[(row * 3) + 2] * rgb[2]), 0, 1))
            .ToArray();

        // Linear sRGB to CIE XYZ, then to CIELAB against the D65 white.
        var x = F(((0.4124564 * seen[0]) + (0.3575761 * seen[1]) + (0.1804375 * seen[2])) / 0.95047);
        var y = F((0.2126729 * seen[0]) + (0.7151522 * seen[1]) + (0.0721750 * seen[2]));
        var z = F(((0.0193339 * seen[0]) + (0.1191920 * seen[1]) + (0.9503041 * seen[2])) / 1.08883);
        return [(116 * y) - 16, 500 * (x - y), 200 * (y - z)];

        static double F(double t) => t > 216.0 / 24389 ? Math.Cbrt(t) : (((24389.0 / 27) * t) + 16) / 116;
    }
}
