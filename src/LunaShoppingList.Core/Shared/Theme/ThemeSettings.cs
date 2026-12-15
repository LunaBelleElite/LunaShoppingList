// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Shopping List (same author, AGPL-3.0).
using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.Serialization;

namespace LunaPluginsLibrary.Theme;

/// <summary>
/// The stored theme choice: a preset plus per-slot colour overrides. Plain and mutable so the host's loader can fill it.
/// The loader reads through the data members below, which take any value: a wrong-typed one is dropped on its own
/// instead of failing the whole settings file.
/// A plugin may derive an empty class from this one to keep the type name already written in its settings file. Only
/// the two data members here are saved, so a derived class must not add any of its own.
/// </summary>
[DataContract]
[TypeConverter(typeof(ThemeSettings.FromPlainValue))]
public class ThemeSettings
{
    /// <summary>The id of the preset the look starts from.</summary>
    public string PresetId { get; set; } = ThemePresets.DefaultId;

    /// <summary>Colours that replace the preset's, keyed by slot name, each a packed 0xAABBGGRR value.</summary>
    public Dictionary<string, uint> Overrides { get; set; } = new();

    /// <summary>A number that rises when <see cref="CopyFrom"/> changes this object in place or the
    /// <see cref="ColourVisionSetting"/> changes; never saved. A plugin that caches something worked out from a theme keys it
    /// by the object and this number. Setting <see cref="PresetId"/> or <see cref="Overrides"/>, or writing into the table,
    /// does not raise it.</summary>
    public int Revision => copies + ColourVisionSetting.Generation;

    private int copies;

    /// <summary>A fresh default each time (the host loader populates existing objects, so this must never be shared).</summary>
    public static ThemeSettings Default => new();

    /// <summary>Takes on another's preset and a copy of its overrides, keeping this object (and so its type).</summary>
    /// <param name="other">What to copy; null means the defaults.</param>
    public void CopyFrom(ThemeSettings? other)
    {
        var preset = other?.PresetId ?? ThemePresets.DefaultId;
        var colours = other?.Overrides is null ? new Dictionary<string, uint>() : new Dictionary<string, uint>(other.Overrides);
        PresetId = preset;
        Overrides = colours;
        copies++;
    }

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

    /// <summary>
    /// Lets the loader turn a bare string, number or true/false where the theme should be into the default theme, of the
    /// settings type that was being read.
    /// </summary>
    public sealed class FromPlainValue : TypeConverter
    {
        private readonly Type type;

        /// <summary>Made by <see cref="TypeDescriptor"/> for the type it is asked about.</summary>
        /// <param name="type">The settings type, possibly a derived one.</param>
        public FromPlainValue(Type type) => this.type = type;

        /// <summary>Anything is accepted.</summary>
        /// <param name="context">Not used.</param>
        /// <param name="sourceType">Not used.</param>
        /// <returns>True.</returns>
        public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) => true;

        /// <summary>Nothing is converted to: saying yes for strings would make the loader treat the whole theme as one
        /// string.</summary>
        /// <param name="context">Not used.</param>
        /// <param name="destinationType">Not used.</param>
        /// <returns>False.</returns>
        public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) => false;

        /// <summary>A default theme of the right type, whatever the value was.</summary>
        /// <param name="context">Not used.</param>
        /// <param name="culture">Not used.</param>
        /// <param name="value">Not used.</param>
        /// <returns>A new settings object.</returns>
        public override object ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
            Activator.CreateInstance(type)!;
    }
}
