// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Theme;

/// <summary>One colour for every slot. It never changes: <see cref="With"/> gives a new one.</summary>
public sealed class ThemeColours : IEquatable<ThemeColours>
{
    // Indexed by the slot's number.
    private readonly uint[] values;

    /// <summary>Takes a colour for each slot; the table is copied.</summary>
    /// <param name="colours">The colours, packed 0xAABBGGRR.</param>
    /// <exception cref="ArgumentException">A slot of <see cref="ThemeSlots.All"/> has no colour.</exception>
    public ThemeColours(IReadOnlyDictionary<ThemeSlot, uint> colours)
    {
        ArgumentNullException.ThrowIfNull(colours);
        values = new uint[ThemeSlots.All.Count];
        foreach (var slot in ThemeSlots.All)
        {
            if (!colours.TryGetValue(slot, out var colour))
            {
                throw new ArgumentException("No colour for the slot " + slot + ".", nameof(colours));
            }

            values[(int)slot] = colour;
        }
    }

    private ThemeColours(uint[] values) => this.values = values;

    /// <summary>The colour of one slot.</summary>
    /// <param name="slot">The slot.</param>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a slot.</exception>
    public uint this[ThemeSlot slot] => values[IndexOf(slot)];

    /// <summary>A copy with one colour changed.</summary>
    /// <param name="slot">The slot.</param>
    /// <param name="colour">The new colour.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a slot.</exception>
    public ThemeColours With(ThemeSlot slot, uint colour)
    {
        var copy = (uint[])values.Clone();
        copy[IndexOf(slot)] = colour;
        return new ThemeColours(copy);
    }

    /// <summary>Whether every slot has the same colour.</summary>
    /// <param name="other">The other colours.</param>
    /// <returns>True when they match.</returns>
    public bool Equals(ThemeColours? other) => other is not null && values.AsSpan().SequenceEqual(other.values);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as ThemeColours);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (var value in values)
        {
            hash.Add(value);
        }

        return hash.ToHashCode();
    }

    private int IndexOf(ThemeSlot slot) =>
        (uint)slot < (uint)values.Length ? (int)slot : throw new ArgumentOutOfRangeException(nameof(slot), slot, "Not a theme slot.");
}
