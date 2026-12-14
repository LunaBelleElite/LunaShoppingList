using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using LunaShoppingList.Core;
using LunaShoppingList.Core.Theme;

namespace LunaShoppingList.Windows.Theme;

/// <summary>
/// One window's theme: <see cref="Push"/> in PreDraw (so the title bar is covered), <see cref="Pop"/> in PostDraw, and
/// <see cref="Palette"/> for the colours a window draws itself. The palette is worked out again only when the stored
/// theme object changes; every theme edit makes a new object. The mapping is in Core (<see cref="LslPalette"/>).
/// </summary>
internal sealed class LslStyle
{
    private const uint Transparent = 0x00000000;

    // Shared by every window, so a failure that repeats each frame writes one line a minute.
    private static readonly LogThrottle Failures = new(60_000);

    private ThemeSettings? source;
    private LslPalette? palette;
    private IDisposable? scope;

    /// <summary>The colours of the theme last pushed.</summary>
    public LslPalette Palette => palette ??= LslPalette.From(ThemePresets.Default.Theme);

    public void Push(ThemeSettings settings, IPluginLog log)
    {
        // Normally already popped; this covers a frame whose PostDraw never ran.
        Pop();
        try
        {
            if (palette == null || !ReferenceEquals(source, settings))
            {
                palette = LslPalette.From(ThemeResolver.Resolve(settings));
                source = settings;
            }
            scope = PushAll(palette);
        }
        catch (Exception ex)
        {
            if (Failures.Allow("push", Environment.TickCount64))
                log.Error(ex, "Applying the theme failed");
        }
    }

    public void Pop()
    {
        scope?.Dispose();
        scope = null;
    }

    /// <summary>
    /// Colours a table's header row; dispose straight after TableHeadersRow or TableHeader, so that rows and tooltips
    /// keep the normal text colour.
    /// </summary>
    public IDisposable HeaderRow()
    {
        var p = Palette;
        ImGui.PushStyleColor(ImGuiCol.Text, p.TableHeaderText);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, p.TableHeaderHovered);
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, p.TableHeaderActive);
        return new Scope(3, 0);
    }

    /// <summary>A packed theme colour as the vector <c>ImGui.TextColored</c> takes.</summary>
    public static Vector4 ToVector(uint abgr) => new(
        (abgr & 0xFF) / 255f, ((abgr >> 8) & 0xFF) / 255f, ((abgr >> 16) & 0xFF) / 255f, ((abgr >> 24) & 0xFF) / 255f);

    // The pop counts come from the pushed lists, so they cannot drift.
    private static IDisposable PushAll(LslPalette p)
    {
        var colours = new (ImGuiCol Col, uint Value)[]
        {
            (ImGuiCol.WindowBg, p.Body),
            (ImGuiCol.ChildBg, p.Child),
            (ImGuiCol.PopupBg, p.Popup),
            (ImGuiCol.Border, p.Border),
            (ImGuiCol.BorderShadow, Transparent),
            (ImGuiCol.TitleBg, p.Band),
            (ImGuiCol.TitleBgActive, p.Band),
            (ImGuiCol.TitleBgCollapsed, p.Band),
            (ImGuiCol.Text, p.Text),
            (ImGuiCol.TextDisabled, p.TextMuted),
            (ImGuiCol.FrameBg, p.Frame),
            (ImGuiCol.FrameBgHovered, p.FrameHovered),
            (ImGuiCol.FrameBgActive, p.FrameActive),
            (ImGuiCol.Button, p.Frame),
            (ImGuiCol.ButtonHovered, p.FrameHovered),
            (ImGuiCol.ButtonActive, p.FrameActive),
            (ImGuiCol.Header, p.Header),
            (ImGuiCol.HeaderHovered, p.HeaderHovered),
            (ImGuiCol.HeaderActive, p.HeaderActive),
            (ImGuiCol.Tab, p.Band),
            (ImGuiCol.TabHovered, p.TabHovered),
            (ImGuiCol.TabActive, p.TabActive),
            (ImGuiCol.TabUnfocused, p.Band),
            (ImGuiCol.TabUnfocusedActive, p.TabUnfocusedActive),
            (ImGuiCol.TableHeaderBg, p.TableHeader),
            (ImGuiCol.TableBorderStrong, p.TableLine),
            (ImGuiCol.TableBorderLight, p.TableLine),
            (ImGuiCol.TableRowBg, Transparent),
            (ImGuiCol.TableRowBgAlt, p.RowAlt),
            (ImGuiCol.ScrollbarBg, p.ScrollbarBg),
            (ImGuiCol.ScrollbarGrab, p.ScrollGrab),
            (ImGuiCol.ScrollbarGrabHovered, p.ScrollGrabHover),
            (ImGuiCol.ScrollbarGrabActive, p.Accent),
            (ImGuiCol.Separator, p.Rule),
            (ImGuiCol.SeparatorHovered, p.Accent),
            (ImGuiCol.SeparatorActive, p.Accent),
            (ImGuiCol.CheckMark, p.Accent),
            (ImGuiCol.SliderGrab, p.Accent),
            (ImGuiCol.SliderGrabActive, p.Accent),
            (ImGuiCol.PlotHistogram, p.Accent),
            (ImGuiCol.NavHighlight, p.Accent),
            (ImGuiCol.TextSelectedBg, p.TextSelected),
            (ImGuiCol.ResizeGrip, p.Rule),
            (ImGuiCol.ResizeGripHovered, p.Accent),
            (ImGuiCol.ResizeGripActive, p.Accent),
        };
        var s = ImGuiHelpers.GlobalScale;
        var vars = new (ImGuiStyleVar Var, float Value)[]
        {
            (ImGuiStyleVar.WindowRounding, 4f * s),
            (ImGuiStyleVar.FrameRounding, 2f * s),
            (ImGuiStyleVar.ChildRounding, 2f * s),
            (ImGuiStyleVar.PopupRounding, 2f * s),
            (ImGuiStyleVar.ScrollbarRounding, 2f * s),
            (ImGuiStyleVar.WindowBorderSize, 1f * s),
            (ImGuiStyleVar.FrameBorderSize, 0f),
        };
        foreach (var (col, value) in colours)
            ImGui.PushStyleColor(col, value);
        foreach (var (var, value) in vars)
            ImGui.PushStyleVar(var, value);
        return new Scope(colours.Length, vars.Length);
    }

    private sealed class Scope(int colours, int vars) : IDisposable
    {
        private bool done;

        public void Dispose()
        {
            if (done)
                return;
            done = true;
            // PopStyleVar(0) and PopStyleColor(0) are not relied on.
            if (vars > 0)
                ImGui.PopStyleVar(vars);
            ImGui.PopStyleColor(colours);
        }
    }
}
