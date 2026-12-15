// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Shopping List (same author, AGPL-3.0).
using System.Globalization;
using System.Runtime.Serialization;

namespace LunaPluginsLibrary.Windows;

/// <summary>
/// A window size as kept in a plugin's settings file, before the UI scale. 0 by 0 means none is remembered. A plugin
/// may derive an empty class from it to keep a type name its settings file already holds, but the class must not add any
/// data members of its own. A value in the file that is not a number (null, text, true, a list) counts as no size, so a
/// hand-edited file never stops the plugin's settings from loading.
/// </summary>
[DataContract]
public class WindowSizeSetting
{
    /// <summary>Width before the UI scale.</summary>
    public float Width { get; set; }

    /// <summary>Height before the UI scale.</summary>
    public float Height { get; set; }

    // While loading, the getters below hand back nothing: given a number, the loader would insist on that type (or fill it
    // in place) instead of calling the setter, and fail on a value that is not a number.
    private bool loading;

    [OnDeserializing]
    private void StartLoading(StreamingContext context) => loading = true;

    [OnDeserialized]
    private void FinishLoading(StreamingContext context) => loading = false;

    // The two members below take whatever the file holds, so the loader never has to convert it itself.
    [DataMember(Name = nameof(Width))]
    private object? StoredWidth
    {
        get => loading ? null : Width;
        set => Width = ReadSide(value);
    }

    [DataMember(Name = nameof(Height))]
    private object? StoredHeight
    {
        get => loading ? null : Height;
        set => Height = ReadSide(value);
    }

    private static float ReadSide(object? stored) => stored switch
    {
        string text => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : 0f,
        bool or null => 0f,
        IConvertible number when number.GetTypeCode() is >= TypeCode.SByte and <= TypeCode.Decimal
            => number.ToSingle(CultureInfo.InvariantCulture),
        _ => 0f,
    };
}
