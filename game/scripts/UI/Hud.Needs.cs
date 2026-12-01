using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Build-bar help (Reinder, 2026-12-01): the room you just made or picked shows what it still needs. Tray cards of
/// those items get a glowing amber frame with a count ("Needed 0/1"), the category tabs holding them a number, and the
/// tray head names the room. Everything goes away once the room's checklist is complete.
/// </summary>
public partial class Hud
{
    Dictionary<BuildItem, RoomHints.Hint> _needs = new();
    readonly Dictionary<string, PanelContainer> _catBadges = new();
    readonly List<StyleBoxFlat> _needStyles = new();
    string _needRoom, _needSig = "";
    Label _needLabel;
    double _needPulse;

    /// <summary>The items the build bar marks right now (tests and screenshots).</summary>
    public IReadOnlyDictionary<BuildItem, RoomHints.Hint> Needs => _needs;

    /// <summary>The category of the build bar that holds this item (null = not in the bar).</summary>
    public static string CategoryOf(BuildItem it) => Categories.FirstOrDefault(c => c.items.Contains(it)).cat;

    /// <summary>Which category tabs carry a count, and the count (tests).</summary>
    public Dictionary<string, int> NeedCounts() => Categories.ToDictionary(c => c.cat, c => c.items.Count(_needs.ContainsKey));

    /// <summary>Set the room whose missing items the build bar marks (null or no hints: clear the marks).</summary>
    public void SetRoomNeeds(string room, List<RoomHints.Hint> hints)
    {
        hints ??= new List<RoomHints.Hint>();
        if (hints.Count == 0) room = null;
        var sig = room + "|" + string.Join(";", hints.Select(h => $"{h.Key}:{h.Have}/{h.Need}"));
        if (sig == _needSig) return;
        _needSig = sig;
        _needRoom = room;
        _needs = RoomHints.ByItem(hints);
        if (_sub != null) RefreshCategory();
    }

    /// <summary>A small amber count in the top-right corner of a category tab.</summary>
    static PanelContainer NeedBadge(Button tab)
    {
        var pill = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        pill.AddThemeStyleboxOverride("panel", Ui.Box(Brand.Amber, 8, null, 0, 0));
        pill.AnchorLeft = pill.AnchorRight = 1;
        pill.OffsetRight = -3; pill.OffsetLeft = -21; pill.OffsetTop = 3; pill.OffsetBottom = 19;
        pill.GrowHorizontal = GrowDirection.Begin;
        var l = Ui.Text("", 12, Brand.PanelSolid, Ui.BodySemi);
        l.HorizontalAlignment = HorizontalAlignment.Center; l.VerticalAlignment = VerticalAlignment.Center;
        l.AutoTranslateMode = AutoTranslateModeEnum.Disabled; l.MouseFilter = MouseFilterEnum.Ignore;
        pill.AddChild(l);
        tab.AddChild(pill);
        return pill;
    }

    void RefreshNeedBadges()
    {
        var counts = NeedCounts();
        foreach (var (cat, pill) in _catBadges)
        {
            var n = counts.GetValueOrDefault(cat);
            pill.Visible = n > 0;
            pill.GetChild<Label>(0).Text = n.ToString();
            if (_catBtns.TryGetValue(cat, out var btn) && !btn.Disabled)
                btn.TooltipText = n > 0 ? Loc.T(cat) + "\n" + Loc.T("hud_needs_tab", _needRoom, n) : "";
        }
        if (_needLabel == null) return;
        var here = Categories.FirstOrDefault(c => c.cat == _category).items?.Count(_needs.ContainsKey) ?? 0;
        var lines = _needs.Values.Distinct().Count();
        _needLabel.Visible = _needRoom != null && _item.Mode != Mode.Erase && (_category != null);
        _needLabel.Text = _needRoom == null ? "" : "◆ " + Loc.T(here > 0 ? "hud_needs_here" : "hud_needs_elsewhere", _needRoom, lines == 1 ? Loc.T("hud_needs_one") : Loc.T("hud_needs_many", lines));
    }

    /// <summary>Frame a tray card in glowing amber and put "Needed have/need" in its corner.</summary>
    void NeededCard(Button b, RoomHints.Hint need, bool picked)
    {
        var s = Ui.Box(picked ? Brand.PanelHover : new Color(Brand.Amber, 0.06f), 8, Brand.Amber, 2, 8);
        s.ShadowColor = new Color(Brand.Amber, 0.35f); s.ShadowSize = 6;
        var hover = (StyleBoxFlat)s.Duplicate(); hover.BgColor = new Color(Brand.Amber, 0.14f);
        b.AddThemeStyleboxOverride("normal", s); b.AddThemeStyleboxOverride("hover", hover);
        _needStyles.Add(s);
        // the tag sits in the top-right corner of the picture (the first child of the card's column)
        var tag = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkEnd, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        var ts = Ui.Box(Brand.Amber, 5, null, 0, 0); ts.ContentMarginLeft = ts.ContentMarginRight = 5; ts.ContentMarginTop = 1; ts.ContentMarginBottom = 1;
        tag.AddThemeStyleboxOverride("panel", ts);
        var l = Ui.Text(Loc.T("hud_need_badge", need.Have, need.Need), 12, Brand.PanelSolid, Ui.BodySemi);
        l.AutoTranslateMode = AutoTranslateModeEnum.Disabled; l.MouseFilter = MouseFilterEnum.Ignore;
        l.AutowrapMode = TextServer.AutowrapMode.Off;
        tag.AddChild(l);
        var pic = b.GetChildOrNull<VBoxContainer>(0)?.GetChildOrNull<PanelContainer>(0);
        if (pic != null) pic.AddChild(tag); else b.AddChild(tag);
        b.TooltipText += "\n◆ " + Loc.T("hud_need_tip", _needRoom, Loc.T(need.Key), need.Have, need.Need);
    }

    /// <summary>Let the frames of needed cards breathe a little, so the eye finds them.</summary>
    void PulseNeeds(double delta)
    {
        if (_needStyles.Count == 0) return;
        _needPulse += delta;
        var a = 0.22f + 0.22f * (0.5f + 0.5f * Mathf.Sin((float)_needPulse * 3f));
        foreach (var st in _needStyles) st.ShadowColor = new Color(Brand.Amber, a);
    }
}
