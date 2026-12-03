using System;
using System.Collections.Generic;
using DatacenterArchitect.Core;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Multi-site phase M1: a row of campus tabs under the stats bar (Ctrl+1..9), with a red dot where racks are down,
/// and a "+" to buy a plot in another city.
/// </summary>
public partial class Hud
{
    public Action<int> SwitchCampus;
    public Action NewCampus;

    PanelContainer _campusStrip;
    HBoxContainer _campusRow;
    string _campusSig;

    void BuildCampusStrip()
    {
        _campusStrip = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        _campusStrip.AddThemeStyleboxOverride("panel", Ui.Box(Brand.Panel, 8, Brand.Line, 1, 4));
        _campusRow = new HBoxContainer();
        _campusRow.AddThemeConstantOverride("separation", 4);
        _campusStrip.AddChild(_campusRow);
        AddChild(_campusStrip);
    }

    /// <summary>The tabs: label, in view, needs attention, head office; and whether another plot can be bought.</summary>
    public void SetCampuses(List<(string label, bool active, bool alert, bool hq)> list, bool canAdd)
    {
        if (_campusStrip == null) BuildCampusStrip();
        var sig = Loc.Language + canAdd + string.Join("|", list.ConvertAll(c => $"{c.label}{c.active}{c.alert}"));
        PlaceCampusStrip();
        if (sig == _campusSig) return;
        _campusSig = sig;
        foreach (var c in _campusRow.GetChildren()) c.QueueFree();
        var head = Ui.Heading("campus_tabs", 11, Brand.InkDim);
        head.VerticalAlignment = VerticalAlignment.Center;
        head.CustomMinimumSize = new Vector2(0, 26);
        _campusRow.AddChild(Ui.Pad(head, 6, 0, 4, 0));
        for (var i = 0; i < list.Count; i++)
        {
            var (label, active, alert, hq) = list[i];
            var idx = i;
            var b = new Button
            {
                Text = $"{i + 1}  {label}" + (alert ? "  ●" : ""), ToggleMode = false, FocusMode = FocusModeEnum.None,
                AutoTranslateMode = AutoTranslateModeEnum.Disabled, CustomMinimumSize = new Vector2(0, 26),
                TooltipText = Loc.T(hq ? "campus_tab_hq_tip" : "campus_tab_tip", label, i + 1),
            };
            b.AddThemeFontOverride("font", Ui.BodySemi); b.AddThemeFontSizeOverride("font_size", 13);
            var st = Ui.Box(active ? Brand.PanelHover : new Color(0, 0, 0, 0), 6, null, 0, 4);
            st.ContentMarginLeft = st.ContentMarginRight = 10;
            if (active) { st.BorderColor = Brand.Amber; st.BorderWidthBottom = 2; }
            b.AddThemeStyleboxOverride("normal", st);
            var hover = Ui.Box(Brand.PanelHover, 6, null, 0, 4); hover.ContentMarginLeft = hover.ContentMarginRight = 10;
            b.AddThemeStyleboxOverride("hover", hover);
            b.AddThemeStyleboxOverride("pressed", hover);
            b.AddThemeColorOverride("font_color", alert ? Brand.Critical : active ? Brand.Ink : Brand.InkDim);
            b.AddThemeColorOverride("font_hover_color", alert ? Brand.Critical : Brand.Ink);
            b.Pressed += () => SwitchCampus?.Invoke(idx);
            _campusRow.AddChild(b);
        }
        if (canAdd)
        {
            var add = new Button { Text = "+", TooltipText = "campus_new_tip", FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(30, 26) };
            add.AddThemeColorOverride("font_color", Brand.Amber);
            add.Pressed += () => NewCampus?.Invoke();
            _campusRow.AddChild(add);
        }
    }

    void PlaceCampusStrip()
    {
        if (_campusStrip == null || _topRow == null) return;
        _campusStrip.Visible = _topRow.Visible;
        _campusStrip.Position = new Vector2(LeftEdge, BelowTopRow);
        _campusStrip.Size = _campusStrip.GetCombinedMinimumSize();
    }

    /// <summary>Where the news ticker goes: under the campus tabs.</summary>
    float BelowCampusStrip => _campusStrip != null && _campusStrip.Visible ? _campusStrip.Position.Y + _campusStrip.Size.Y + 6 : BelowTopRow;
}
