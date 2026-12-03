using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect;

/// <summary>
/// Multi-site phase M1: campus tabs at the top, Ctrl+1..9, buying a plot in another city, managed sites that become
/// an own campus, and notes from campuses that are not in view (clickable: they take you there).
/// </summary>
public partial class Main
{
    Company _company;

    /// <summary>Name on a campus tab: the name you gave it, else "HQ" for the head office or the city.</summary>
    public static string CampusLabel(GameState s)
    {
        if (!string.IsNullOrWhiteSpace(s.CampusName)) return s.CampusName;
        if (!s.Branch && s.City == null) return Loc.T("campus_hq");
        return Loc.T(s.CityDef.Key);
    }

    void RefreshCampuses()
    {
        if (_hud == null || _company == null) return;
        var list = _company.Campuses.Select((c, i) => (CampusLabel(c), i == _company.Active, CampusAlert(c), !c.Branch)).ToList();
        _hud.SetCampuses(list, _company.Campuses.Count < Company.MaxCampuses);
    }

    /// <summary>A red dot on a campus tab: racks down or a grid failure there.</summary>
    static bool CampusAlert(GameState s)
    {
        if (s.GridDown) return true;
        var inf = s.Infra;
        var online = s.Creative.NoNetworkLimit ? inf.RunningRacks : s.Net.OnlineRacks;
        return inf.LiveRacks - online > 0;
    }

    /// <summary>Show another campus: the world, the people and the camera of that campus; the one you leave runs on in the background.</summary>
    void SwitchCampus(int index)
    {
        if (!_playing || _company == null || index < 0 || index >= _company.Campuses.Count || index == _company.Active) return;
        StopWalk(); StopPhoto();
        if (_planMode) TogglePlan();
        CloseDrawer();
        SyncCamera();
        _company.Switch(index);
        var s = _company.Current;
        _state = s;
        _sim = new Simulation(s);
        _world.Build(s, _sim);
        _landRev = s.LandRevision;
        ResetOutages();
        _history.Clear(); RefreshUndo();
        _hud.Pick(BuildItem.Select);
        _inspectCell = null; _inspectDoor = -1; _focusRoom = -1;
        _hud.Inspect(null, null);
        SetOverlay(OverlayMode.None);
        _world.Roofs = true; _world.ViewFloor = 0;
        _hud.SetView(0, true);
        _cam.Bounds = new Rect2(-30, -30, s.PlotSize + 60, s.PlotSize + 60);
        // a campus you have never looked at opens over the middle of its plot
        var fresh = s.CamTarget == null || s.CamTarget.Length < 3 || (s.CamTarget[0] == 0 && s.CamTarget[2] == 0);
        if (fresh) _cam.SetView(0.6f, 0.9f, 70, new Vector3(s.PlotSize / 2f, 0, s.PlotSize / 2f + 4));
        else _cam.SetView(s.CamYaw, s.CamPitch, s.CamDistance, new Vector3(s.CamTarget[0], s.CamTarget[1], s.CamTarget[2]));
        _hud.UpdateStats(s);
        UpdateGoals();
        RefreshCampuses();
        _hud.Notify(Loc.T("msg_campus_switched", CampusLabel(s)), Brand.Cooling);
    }

    /// <summary>Toasts for notes from campuses that are not in view: "Frankfurt · Room finished", a click goes there.</summary>
    void ShowCampusNotes()
    {
        foreach (var (campus, key, arg, at) in _company.Inbox)
        {
            if (campus < 0 || campus >= _company.Campuses.Count) continue;
            var s = _company.Campuses[campus];
            var shown = AppSettings.Instance.FunnyTexts && Loc.Has(key + "_fun") ? key + "_fun" : key;
            var text = arg != null && arg.Contains('¦') ? Loc.T(shown, arg.Split('¦').Select(ArgText).ToArray<object>())
                : arg == "1" ? Loc.N(shown, 1, ArgText(arg)) : Loc.T(shown, ArgText(arg));
            var target = s;
            Action go = () =>
            {
                var i = _company.IndexOf(target);
                if (i < 0) return;
                SwitchCampus(i);
                if (at is { } place) ShowPlace(place);
            };
            _hud.Notify(CampusLabel(s) + " · " + text, NoteStyle.Color(key), go, CampusLabel(s) + key);
        }
        _company.Inbox.Clear();
    }

    void OpenNewCampus()
    {
        if (!_playing || _company == null) return;
        if (_ui.GetChildren().OfType<CampusDialog>().Any()) return;
        _ui.AddChild(new CampusDialog(_company, BuyCampus));
    }

    void BuyCampus(CityDef city, int size)
    {
        var s = _company.AddCampus(city, size, out var why);
        if (s == null) { Fail(why); return; }
        _hud.Notify(Loc.T("msg_campus_bought", Loc.T(city.Key)), Brand.Ok);
        SwitchCampus(_company.IndexOf(s));
    }

    /// <summary>A managed site becomes an own campus (button in Growth › Locations): the land is yours, build there.</summary>
    void ConvertSite(int siteId)
    {
        var s = _state.Head.ConvertSite(siteId, out var why);
        if (s == null) { Fail(why); return; }
        RefreshCampuses();
        SwitchCampus(_company.IndexOf(s));
    }

    /// <summary>Go to the campus with this number (from a managed site that became one).</summary>
    void GoToCampus(int campusId)
    {
        if (_company?.ById(campusId) is { } s) SwitchCampus(_company.IndexOf(s));
    }

    void RenameCampus(string name)
    {
        if (_state == null) return;
        _state.CampusName = string.IsNullOrWhiteSpace(name) ? null : name.Trim()[..Math.Min(name.Trim().Length, 32)];
        RefreshCampuses();
    }

    void CampusDemo(string[] args)
    {
        _playing = true;
        var hq = _state;
        hq.Money += 60_000_000;
        var managed = new RemoteSite { Id = hq.NextId++, Name = "Mainhaven DC", Country = "de", City = "Mainhaven", Kind = SiteKind.Datacenter, Size = 1, Racks = 192, Occupied = 140, Built = true, Linked = true };
        hq.Sites.Add(managed);
        var fr = _company.AddCampus(Cities.Get("frankfurt"), 96, out _);
        fr.PaintSurface(4, 80, 8, 6, Surface.Yard, out _);
        fr.PaintSurface(30, 86, 6, 10, Surface.Asphalt, out _);
        fr.AddBuilding(BuildingKind.Datacenter, 22, 30, 36, 24, 1);
        var sto = _company.AddCampus(Cities.Get("stockholm"), 64, out _);
        sto.CampusName = "Norrvik North";
        hq.ClearNotes(); _company.Inbox.Clear();
        RefreshCampuses();
        if (args.Contains("dialog")) OpenNewCampus();
        else if (args.Contains("growth")) OpenPanel(PanelKind.Growth, GrowthPanel.TabLocations);
        else if (args.Contains("switched"))
        {
            SwitchCampus(1);
            _cam.SetView(0.6f, 0.8f, 75, new Vector3(40, 0, 44));
            _company.Inbox.Add((0, "msg_new_leads", "2", null));
            _company.Inbox.Add((2, "msg_building_done", Catalog.Buildings[BuildingKind.Datacenter].NameKey, null));
            ShowCampusNotes();
        }
        _speed = 0; _hud.SetSpeed(0);
    }
}
