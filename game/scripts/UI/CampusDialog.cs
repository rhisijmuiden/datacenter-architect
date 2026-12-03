using System;
using System.Globalization;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Multi-site phase M1: buy a plot in another city. A card per city with its country, the distance from the HQ, energy
/// prices and the land price, and a button per plot size. The new campus opens right away with the normal build bar.
/// </summary>
public partial class CampusDialog : Modal
{
    readonly Company _company;
    readonly Action<CityDef, int> _buy;

    static CultureInfo Culture => Loc.Language == "nl" ? new CultureInfo("nl-NL") : new CultureInfo("en-GB");
    static string N(double v, string f = "N0") => v.ToString(f, Culture);

    public CampusDialog(Company company, Action<CityDef, int> buy) : base("campus_new_title", 860)
    {
        _company = company; _buy = buy;
        var note = Ui.Text(Loc.T("campus_new_help", _company.Campuses.Count, Company.MaxCampuses), 13, Brand.InkDim);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart; note.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        Body.AddChild(note);
        var scroll = new StableScroll { CustomMinimumSize = new Vector2(0, 480), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(list);
        Body.AddChild(scroll);
        var hq = _company.Hq;
        var home = hq.CityDef;
        var taken = _company.Campuses.Select(c => c.City ?? Cities.Home).ToHashSet();
        foreach (var city in Cities.All.OrderBy(c => Cities.Km(home, c)))
        {
            var p = new PanelContainer();
            var st = Ui.Box(new Color(1, 1, 1, 0.03f), 10, Brand.Line, 1, 10);
            st.BorderColor = taken.Contains(city.Id) ? Brand.Fiber : Brand.Line; st.BorderWidthLeft = 3;
            p.AddThemeStyleboxOverride("panel", st);
            var h = new HBoxContainer(); h.AddThemeConstantOverride("separation", 14);
            var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            info.AddThemeConstantOverride("separation", 2);
            var title = Ui.Text(Loc.T(city.Key) + " · " + Loc.T(city.CountryDef.Key), 17, Brand.Ink, Ui.DisplaySemi);
            title.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            info.AddChild(title);
            var km = Cities.Km(home, city);
            var line = Loc.T("campus_city_line", N(km), N(city.CountryDef.Energy * 100, "0"), N(Countries.LandPricePerM2 * city.Land, "0"), N(city.CountryDef.Green * 100, "0"));
            var l = Ui.Text(line, 13, Brand.InkDim); l.AutoTranslateMode = AutoTranslateModeEnum.Disabled; l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            info.AddChild(l);
            var tip = Ui.Text(Loc.T("campus_city_" + city.Id), 12, Brand.InkDim); tip.AutoTranslateMode = AutoTranslateModeEnum.Disabled; tip.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            info.AddChild(tip);
            if (taken.Contains(city.Id))
            {
                var t = Ui.Text(Loc.T("campus_city_have"), 12, Brand.Fiber); t.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
                info.AddChild(t);
            }
            h.AddChild(info);
            var btns = new VBoxContainer(); btns.AddThemeConstantOverride("separation", 4);
            foreach (var size in Cities.PlotSizes)
            {
                var sz = size; var c = city;
                var b = Ui.Secondary(Loc.T("campus_plot", sz, Ui.Money(Cities.PlotCost(city, sz))), () => { Close(); _buy?.Invoke(c, sz); });
                b.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
                b.AddThemeFontSizeOverride("font_size", 13);
                b.CustomMinimumSize = new Vector2(250, 0);
                var why = _company.CanAddCampus(city, sz);
                b.Disabled = why != null;
                if (why != null) b.TooltipText = why;
                btns.AddChild(b);
            }
            h.AddChild(btns);
            p.AddChild(h);
            list.AddChild(p);
        }
    }
}
