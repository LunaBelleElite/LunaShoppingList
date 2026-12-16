// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using LunaPluginsLibrary.Theme;

namespace LunaPluginsLibrary.Ui;

/// <summary>
/// The settings window: the plugin's tabs, then Appearance, drawn in the plugin's own style. The plugin must call
/// <see cref="Dispose"/> when it unloads, so that an edit not yet saved is saved.
/// </summary>
public sealed class LunaSettingsWindow : Window, IDisposable
{
    private readonly PluginLook look;
    private readonly IPluginLog log;
    private IDisposable? style;
    private bool styleFailureLogged;
    private bool drawFailureLogged;
    private bool saveFailureLogged;
    private readonly HashSet<string> failedTabs = new(StringComparer.Ordinal);
    private string? pickedLastFrame;
    private string? pickedThisFrame;
    private string? hoveredLastFrame;
    private string? hoveredThisFrame;

    /// <summary>Makes the window for one plugin; the plugin adds it to its window system.</summary>
    /// <param name="look">The plugin's description.</param>
    /// <param name="log">The plugin's log.</param>
    /// <exception cref="ArgumentException">The window id is blank, or a tab title is blank, repeated or the Appearance
    /// tab's.</exception>
    public LunaSettingsWindow(PluginLook look, IPluginLog log)
        : base(TitleOf(look))
    {
        ArgumentNullException.ThrowIfNull(log);
        if (string.IsNullOrWhiteSpace(look.WindowId))
        {
            throw new ArgumentException("The window id is blank.", nameof(look));
        }

        var titles = new HashSet<string>(StringComparer.Ordinal) { AppearanceText.TabTitle };
        foreach (var tab in look.ExtraTabs)
        {
            if (string.IsNullOrWhiteSpace(tab.Title) || !titles.Add(tab.Title))
            {
                throw new ArgumentException("A settings tab title is blank, repeated or \"" + AppearanceText.TabTitle + "\".", nameof(look));
            }
        }

        this.look = look;
        this.log = log;
        Appearance = new AppearancePanel(look, log);

        Size = new Vector2(520, 560);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(360, 300), MaximumSize = new Vector2(4000, 4000) };
    }

    /// <summary>The Appearance tab.</summary>
    public AppearancePanel Appearance { get; }

    /// <summary>Pushes the plugin's style before the window begins, so the title bar is styled too. A failure is logged once
    /// and the window goes on without the style. What <see cref="PluginLook.PushStyle"/> pushed before throwing stays
    /// pushed: the library has nothing to undo it with.</summary>
    public override void PreDraw()
    {
        PopStyle();
        try
        {
            style = look.PushStyle(look.GetTheme());
        }
        catch (Exception ex)
        {
            LogOnce(ref styleFailureLogged, "style push", ex);
        }
    }

    /// <summary>Pops the style pushed in <see cref="PreDraw"/> and saves a finished edit, also while the window is
    /// collapsed. Never throws; a failure is logged once.</summary>
    public override void PostDraw()
    {
        PopStyle();
        try
        {
            Appearance.SaveWhenSettled();
        }
        catch (Exception ex)
        {
            LogOnce(ref saveFailureLogged, "save", ex);
        }
    }

    /// <summary>Draws the tabs in the body style. Never throws; a failure is logged once.</summary>
    public override void Draw()
    {
        IDisposable? body = null;
        try
        {
            body = look.PushBodyStyle?.Invoke(look.GetTheme());
        }
        catch (Exception ex)
        {
            LogOnce(ref styleFailureLogged, "body style push", ex);
        }

        try
        {
            DrawTabs();
        }
        catch (Exception ex)
        {
            LogOnce(ref drawFailureLogged, "draw", ex);
        }
        finally
        {
            Pop(body, "body style pop");
        }
    }

    /// <summary>Saves a pending edit.</summary>
    public override void OnClose() => Flush();

    /// <summary>Saves a pending edit.</summary>
    public void Dispose() => Flush();

    private static string TitleOf(PluginLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        return look.PluginName + ": Settings###" + look.WindowId;
    }

    private void DrawTabs()
    {
        if (!ImGui.BeginTabBar("##lplSettingsTabs"))
        {
            return;
        }

        // What was picked and hovered last frame decides the label colour of this frame: ImGui draws the label inside
        // BeginTabItem, before it says whether the tab is picked.
        pickedLastFrame = pickedThisFrame;
        hoveredLastFrame = hoveredThisFrame;
        pickedThisFrame = null;
        hoveredThisFrame = null;
        try
        {
            DrawExtraTabs(afterAppearance: false);
            DrawTab(AppearanceText.TabTitle, "###lplTabAppearance", look.AppearanceTabTip ?? AppearanceText.TabTip, Appearance.Draw);
            DrawExtraTabs(afterAppearance: true);
        }
        finally
        {
            ImGui.EndTabBar();
        }
    }

    // The ids keep the tab's place in the plugin's list, so moving a tab after Appearance does not change any tab's id.
    private void DrawExtraTabs(bool afterAppearance)
    {
        for (var i = 0; i < look.ExtraTabs.Count; i++)
        {
            var tab = look.ExtraTabs[i];
            if (tab.AfterAppearance == afterAppearance)
            {
                DrawTab(tab.Title, "###lplTab" + i, tab.Tooltip, tab.Draw);
            }
        }
    }

    // A failure is caught inside the tab, so that the tabs after a broken one can still be picked.
    private void DrawTab(string title, string id, string? tooltip, Action draw)
    {
        var open = BeginTabItemReadable(title, id);
        // The tab is still the last item here, picked or not.
        if (ImGui.IsItemHovered())
        {
            hoveredThisFrame = title;
        }

        if (open)
        {
            pickedThisFrame = title;
        }

        Tip.Last(tooltip);
        if (!open)
        {
            return;
        }

        try
        {
            DrawScrolling(draw);
        }
        catch (Exception ex)
        {
            if (failedTabs.Add(title))
            {
                var method = MethodOf(ex);
                log.Error(look.LogLine("Settings window tab {Tab} failed in {Method} ({Kind})"), title, method, ex.GetType().Name);
            }
        }
        finally
        {
            ImGui.EndTabItem();
        }
    }

    // A picked or hovered tab has a fill of its own (the plugin's style sets it), and the label stays in the Text colour, which
    // can be too close to that fill. ImGui has no text colour per state, so the label colour is pushed around the tab for the
    // tab that was picked or hovered last frame.
    private bool BeginTabItemReadable(string title, string id)
    {
        var hovered = title == hoveredLastFrame;
        var picked = title == pickedLastFrame;
        if (!hovered && !picked)
        {
            return ImGui.BeginTabItem(title + id);
        }

        var fill = ImGui.GetColorU32(hovered ? ImGuiCol.TabHovered : ImGuiCol.TabActive);
        var label = ThemeColour.LabelOn(fill, ImGui.GetColorU32(ImGuiCol.Text), ThemeResolver.Resolve(look.GetTheme())[ThemeSlot.Page]);
        ImGui.PushStyleColor(ImGuiCol.Text, label);
        try
        {
            return ImGui.BeginTabItem(title + id);
        }
        finally
        {
            ImGui.PopStyleColor();
        }
    }

    // The contents scroll in a region of their own, so the tab bar stays in place. With no background, border or padding it
    // looks the same as before. EndChild is needed whatever BeginChild returns; each tab keeps its own scroll position,
    // because the picked tab's id is part of the region's id.
    private static void DrawScrolling(Action draw)
    {
        ImGui.BeginChild("##lplTabBody", Vector2.Zero, false, ImGuiWindowFlags.NoBackground);
        try
        {
            draw();
        }
        finally
        {
            ImGui.EndChild();
        }
    }

    private void Flush()
    {
        try
        {
            Appearance.Flush();
        }
        catch (Exception ex)
        {
            LogOnce(ref saveFailureLogged, "save", ex);
        }
    }

    private void PopStyle()
    {
        var pushed = style;
        style = null;
        Pop(pushed, "style pop");
    }

    private void Pop(IDisposable? pushed, string step)
    {
        try
        {
            pushed?.Dispose();
        }
        catch (Exception ex)
        {
            LogOnce(ref styleFailureLogged, step, ex);
        }
    }

    // The name of the method that threw, without its type or the file it is in.
    private static string MethodOf(Exception ex) => ex.TargetSite?.Name ?? "an unknown method";

    // Only the kind of error and the method's name are written: the message can hold a path with the player's user name.
    private void LogOnce(ref bool logged, string step, Exception ex)
    {
        if (logged)
        {
            return;
        }

        logged = true;
        var method = MethodOf(ex);
        log.Error(look.LogLine("Settings window {Step} failed in {Method} ({Kind})"), step, method, ex.GetType().Name);
    }
}
