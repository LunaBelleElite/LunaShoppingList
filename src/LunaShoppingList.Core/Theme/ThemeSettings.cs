using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.Serialization;

namespace LunaShoppingList.Core.Theme;

/// <summary>
/// The stored theme choice: a preset plus per-slot colour overrides. Plain and mutable so the host's loader can fill it.
/// The loader reads through the data members below, which take any value: a wrong-typed one is dropped on its own
/// instead of failing the whole settings file.
/// </summary>
[DataContract]
[TypeConverter(typeof(FromPlainValue))]
public sealed class ThemeSettings
{
    /// <summary>The id of the preset the look starts from.</summary>
    public string PresetId { get; set; } = ThemePresets.DefaultId;

    /// <summary>Colours that replace the preset's, keyed by slot name, each a packed 0xAABBGGRR value.</summary>
    public Dictionary<string, uint> Overrides { get; set; } = new();

    /// <summary>A fresh default each time (the host loader populates existing objects, so this must never be shared).</summary>
    public static ThemeSettings Default => new();

    // While loading, the getters below hand back nothing: given a value, the loader would fill it in place (or insist on
    // its type) instead of calling the setter.
    private bool loading;

    [OnDeserializing]
    private void StartLoading(StreamingContext context) => loading = true;

    [OnDeserialized]
    private void FinishLoading(StreamingContext context) => loading = false;

    [DataMember(Name = nameof(PresetId))]
    private object? StoredPresetId
    {
        get => loading ? null : PresetId;
        set => PresetId = value as string ?? ThemePresets.DefaultId;
    }

    // Written as a table of objects, so that a "$type" marker on it never makes the loader insist on numbers.
    [DataMember(Name = nameof(Overrides))]
    private object? StoredOverrides
    {
        get => loading ? null : Overrides?.ToDictionary(kv => kv.Key, kv => (object)kv.Value);
        set => Overrides = ReadColours(value);
    }

    // The loader hands over a dictionary (a "$type" was written) or its own object type (none was), which describes
    // itself through TypeDescriptor. Anything else has no colours in it.
    private static Dictionary<string, uint> ReadColours(object? stored)
    {
        var entries = stored switch
        {
            IDictionary table => table.Keys.Cast<object>().Select(k => (Name: k.ToString()!, Value: table[k])),
            ICustomTypeDescriptor node => TypeDescriptor.GetProperties(node).Cast<PropertyDescriptor>()
                .Select(p => (p.Name, Value: p.GetValue(node))),
            _ => [],
        };

        var colours = new Dictionary<string, uint>();
        foreach (var (name, value) in entries)
        {
            if (TryReadColour(value, out var colour))
                colours[name] = colour;
        }

        return colours;
    }

    private static bool TryReadColour(object? value, out uint colour)
    {
        colour = 0;
        if (value is not IConvertible number || number.GetTypeCode() is < TypeCode.SByte or > TypeCode.UInt64)
            return false;
        var wide = number.ToDecimal(CultureInfo.InvariantCulture);
        if (wide < 0 || wide > uint.MaxValue)
            return false;
        colour = (uint)wide;
        return true;
    }

    // Lets the loader turn a bare string, number or true/false where the theme should be into the default theme.
    private sealed class FromPlainValue : TypeConverter
    {
        public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) => true;

        // False for strings, or the loader would treat the whole theme as one string.
        public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) => false;

        public override object ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
            new ThemeSettings();
    }
}
