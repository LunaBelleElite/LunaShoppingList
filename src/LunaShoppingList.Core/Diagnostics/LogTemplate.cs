using System.Globalization;
using System.Text;

namespace LunaShoppingList.Core;

/// <summary>
/// Renders a structured log message template into the plain line the plugin's own log file keeps. Pure; never throws.
/// </summary>
/// <remarks>
/// A hole is <c>{Name}</c>, <c>{0}</c>, <c>{@Name}</c> or <c>{$Name}</c>, optionally with <c>,alignment</c> and <c>:format</c>.
/// A numbered hole takes the value at its index; a named hole takes the next value in order, counting named holes only.
/// <c>{{</c> and <c>}}</c> are literal braces. A hole with no value, and anything that is not a valid hole, is kept as written.
/// Values are formatted in the invariant culture; null reads <c>null</c>; a value that cannot be printed reads
/// <c>&lt;unprintable&gt;</c>.
/// </remarks>
public static class LogTemplate
{
    /// <summary>Fills the template's holes with the values.</summary>
    /// <param name="template">The message template; null reads as empty.</param>
    /// <param name="values">The values, in the order the call passed them; null means none.</param>
    /// <returns>The rendered line.</returns>
    public static string Render(string? template, IReadOnlyList<object?>? values)
    {
        if (string.IsNullOrEmpty(template))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(template.Length + 16);
        var named = 0;
        var i = 0;
        while (i < template.Length)
        {
            var c = template[i];
            if (c == '{' && i + 1 < template.Length && template[i + 1] == '{')
            {
                sb.Append('{');
                i += 2;
                continue;
            }

            if (c == '}' && i + 1 < template.Length && template[i + 1] == '}')
            {
                sb.Append('}');
                i += 2;
                continue;
            }

            if (c == '{')
            {
                var close = template.IndexOf('}', i + 1);
                if (close > i && TryParseHole(template.AsSpan(i + 1, close - i - 1), out var name, out var align, out var format))
                {
                    int index;
                    if (int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                    {
                        index = number;
                    }
                    else
                    {
                        index = named++;
                    }

                    if (values is not null && index >= 0 && index < values.Count)
                    {
                        sb.Append(Align(Format(values[index], format), align));
                    }
                    else
                    {
                        sb.Append(template, i, close - i + 1);
                    }

                    i = close + 1;
                    continue;
                }
            }

            sb.Append(c);
            i++;
        }

        return sb.ToString();
    }

    private static bool TryParseHole(ReadOnlySpan<char> body, out string name, out int? align, out string? format)
    {
        name = string.Empty;
        align = null;
        format = null;
        if (body.Length > 0 && (body[0] == '@' || body[0] == '$'))
        {
            body = body[1..];
        }

        var colon = body.IndexOf(':');
        if (colon >= 0)
        {
            format = body[(colon + 1)..].ToString();
            body = body[..colon];
        }

        var comma = body.IndexOf(',');
        if (comma >= 0)
        {
            if (!int.TryParse(body[(comma + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var a))
            {
                return false;
            }

            align = a;
            body = body[..comma];
        }

        if (body.Length == 0)
        {
            return false;
        }

        foreach (var ch in body)
        {
            if (!(char.IsLetterOrDigit(ch) || ch == '_'))
            {
                return false;
            }
        }

        name = body.ToString();
        return true;
    }

    private static string Format(object? value, string? format)
    {
        try
        {
            return value switch
            {
                null => "null",
                string s => s,
                IFormattable f => f.ToString(format, CultureInfo.InvariantCulture),
                _ => value.ToString() ?? string.Empty,
            };
        }
        catch (Exception)
        {
            return "<unprintable>";
        }
    }

    private static string Align(string text, int? align) => align switch
    {
        null => text,
        > 0 => text.PadLeft(Math.Min(align.Value, 1000)),
        < 0 => text.PadRight((int)Math.Min(-(long)align.Value, 1000)),
        _ => text,
    };
}
