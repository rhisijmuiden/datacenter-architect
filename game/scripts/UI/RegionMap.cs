using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>Map layers that can be switched on and off.</summary>
[Flags]
public enum MapLayer { None = 0, Plots = 1, Power = 2, Fiber = 4, Rivals = 8, Backbone = 16, All = 31 }

/// <summary>
/// The region map (multi-site phase M2): a network map of north-west Europe, not an atlas. Coastlines, borders and rivers
/// come from Natural Earth (<c>assets/map/europe.txt</c>); on top the real cities, long-haul power and fiber, your campuses
/// with the distance to the HQ, rival campuses, and when you zoom in on a city its substations, exchange, carrier routes and
/// the plots for sale. Wheel zooms, drag pans, a click picks a city or a plot. At night the map darkens and the cities light
/// up; a campus with racks down pulses red.
/// </summary>
public partial class RegionMap : Control
{
    // ---------------- geography (loaded once) ----------------
    const double Lat0 = 51, Lon0 = 5;
    static readonly double KmX = 111.32 * Math.Cos(Lat0 * Math.PI / 180), KmY = 110.57;
    static ArrayMesh _land, _lakes;
    static List<Vector2[]> _coast, _borders, _rivers;

    /// <summary>Kilometres east/south of the map origin (screen y grows downwards).</summary>
    public static Vector2 Project(double lat, double lon) => new((float)((lon - Lon0) * KmX), (float)(-(lat - Lat0) * KmY));
    public static Vector2 At(CityDef c) => Project(c.Lat, c.Lon);
    /// <summary>A point given in km east/north of a city.</summary>
    public static Vector2 At(CityDef c, double x, double y) => At(c) + new Vector2((float)x, (float)-y);

    static void LoadGeography()
    {
        if (_coast != null) return;
        _coast = new(); _borders = new(); _rivers = new();
        var land = new List<Vector2>(); var lakes = new List<Vector2>();
        using var f = FileAccess.Open("res://assets/map/europe.txt", FileAccess.ModeFlags.Read);
        while (f != null && !f.EofReached())
        {
            var line = f.GetLine();
            if (line.Length < 3 || line[0] == '#') continue;
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var pts = new Vector2[(parts.Length - 1) / 2];
            for (var i = 0; i < pts.Length; i++)
                pts[i] = Project(double.Parse(parts[2 + 2 * i], CultureInfo.InvariantCulture), double.Parse(parts[1 + 2 * i], CultureInfo.InvariantCulture));
            switch (parts[0])
            {
                case "F": land.AddRange(pts); break;
                case "W": lakes.AddRange(pts); break;
                case "C": _coast.Add(pts); break;
                case "B": _borders.Add(pts); break;
                case "R": _rivers.Add(pts); break;
            }
        }
        _land = Mesh(land); _lakes = Mesh(lakes);
    }

    static ArrayMesh Mesh(List<Vector2> tris)
    {
        var m = new ArrayMesh();
        if (tris.Count < 3) return m;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Godot.Mesh.ArrayType.Max);
        arrays[(int)Godot.Mesh.ArrayType.Vertex] = tris.ToArray();
        m.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays);
        return m;
    }

    // ---------------- state ----------------
    public Func<Company> Company;
    public MapLayer Layers = MapLayer.All;
    public string City { get; private set; }
    public PlotDef Plot { get; private set; }
    /// <summary>A city or plot was picked on the map (null city = back to Europe).</summary>
    public Action Picked;
    /// <summary>A backbone link was clicked on the map.</summary>
    public Action<BackboneLink> LinkPicked;

    Vector2 _center, _tCenter;
    float _zoom = 1, _tZoom = 1;
    bool _fitted, _dragging, _moved;
    Vector2 _press, _last;
    PlotDef _hover;
    double _clock;

    /// <summary>Pixels per km at which the city details are fully shown.</summary>
    const float CityZoom = 9;

    static CultureInfo Culture => Loc.Language == "nl" ? new CultureInfo("nl-NL") : new CultureInfo("en-GB");

    public RegionMap()
    {
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        FocusMode = FocusModeEnum.None;
        LoadGeography();
    }

    // ---------------- camera ----------------
    (Vector2 c, float z) EuropeView()
    {
        var a = Project(61.2, -9.5); var b = Project(39.2, 23.5);
        var w = Math.Max(10, b.X - a.X); var h = Math.Max(10, b.Y - a.Y);
        var z = Math.Min(Size.X / w, Size.Y / h);
        return ((a + b) / 2, Math.Max(0.05f, z));
    }

    /// <summary>Fit the city's plots, substations and exchange, with room for their labels.</summary>
    (Vector2 c, float z) CityView(CityDef c)
    {
        var m = Plots.MapOf(c.Id);
        var pts = Plots.In(c.Id).Select(p => At(c, p.X, p.Y)).Append(At(c, m.IxX, m.IxY)).Append(At(c)).ToList();
        float x0 = pts.Min(p => p.X) - 2, x1 = pts.Max(p => p.X) + 9, y0 = pts.Min(p => p.Y) - 3, y1 = pts.Max(p => p.Y) + 3;
        var z = Math.Min(Size.X / Math.Max(10, x1 - x0), Size.Y / Math.Max(10, y1 - y0));
        return (new Vector2((x0 + x1) / 2, (y0 + y1) / 2), Math.Clamp(z, CityZoom, 40));
    }

    public void ShowEurope(bool snap = false)
    {
        City = null; Plot = null; _frame = null;
        var (c, z) = EuropeView();
        Fly(c, z, snap);
    }

    public void ShowCity(string city, bool snap = false)
    {
        City = city; Plot = null; _frame = null;
        var (c, z) = CityView(Cities.Get(city));
        Fly(c, z, snap);
    }

    public void ShowPlot(PlotDef p, bool snap = false)
    {
        if (p == null) return;
        City = p.City; Plot = p; _frame = null;
        var (_, z) = CityView(p.CityDef);
        // close enough to read the lines to the substation and the exchange; the plot a little left of the middle so its labels fit
        Fly(At(p.CityDef, p.X, p.Y) + new Vector2(4, 0), Math.Max(z, 26), snap);
    }

    /// <summary>Frame a few cities (screenshots of the backbone).</summary>
    string[] _frame;

    public void ShowCities(params string[] ids)
    {
        City = null; Plot = null; _frame = ids;
        if (Size.X < 10 || Size.Y < 10) return;
        var pts = ids.Select(i => At(Cities.Get(i))).ToList();
        float x0 = pts.Min(p => p.X) - 110, x1 = pts.Max(p => p.X) + 90, y0 = pts.Min(p => p.Y) - 60, y1 = pts.Max(p => p.Y) + 60;
        var z = Math.Min(Size.X / Math.Max(10, x1 - x0), Size.Y / Math.Max(10, y1 - y0));
        _fitted = true;
        Fly(new Vector2((x0 + x1) / 2, (y0 + y1) / 2), z, true);
    }

    void Fly(Vector2 c, float z, bool snap)
    {
        _tCenter = c; _tZoom = z;
        if (snap || !_fitted) { _center = c; _zoom = z; }
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized && Size.X > 10 && Size.Y > 10)
        {
            // until the player moves the map, a new size frames the view again
            if (!_fitted || !_moved)
            {
                _fitted = true;
                if (Plot != null) ShowPlot(Plot, true);
                else if (_frame != null) ShowCities(_frame);
                else if (City != null) ShowCity(City, true);
                else ShowEurope(true);
            }
            QueueRedraw();
        }
    }

    public override void _Process(double delta)
    {
        _clock += delta;
        var moving = (_center - _tCenter).Length() * _zoom > 0.5f || Math.Abs(_zoom - _tZoom) > _tZoom * 0.002f;
        if (moving)
        {
            var k = 1 - Mathf.Exp(-(float)delta * 7);
            _zoom = Mathf.Exp(Mathf.Lerp(Mathf.Log(_zoom), Mathf.Log(_tZoom), k));
            _center = _center.Lerp(_tCenter, k);
            QueueRedraw();
        }
        else if (_center != _tCenter || _zoom != _tZoom) { _center = _tCenter; _zoom = _tZoom; QueueRedraw(); }
        // a campus in trouble pulses: only then is a redraw every frame needed
        else if (Alerting() || Animating()) QueueRedraw();
    }

    Vector2 Screen(Vector2 km) => Size / 2 + (km - _center) * _zoom;
    Vector2 Km(Vector2 screen) => _center + (screen - Size / 2) / _zoom;

    bool Alerting() => Company?.Invoke()?.Campuses.Any(Alert) == true;
    static bool Alert(GameState s) => s.GridDown || s.Infra.LiveRacks - (s.Creative.NoNetworkLimit ? s.Infra.RunningRacks : s.Net.OnlineRacks) > 0;

    // ---------------- input ----------------
    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton mb)
        {
            if (mb.Pressed && mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                var f = mb.ButtonIndex == MouseButton.WheelUp ? 1.25f : 0.8f;
                ZoomAt(mb.Position, f);
                AcceptEvent();
                return;
            }
            if (mb.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle)
            {
                if (mb.Pressed) { _press = _last = mb.Position; _dragging = false; }
                else
                {
                    if (!_dragging && mb.ButtonIndex == MouseButton.Left) Click(mb.Position);
                    _dragging = false;
                }
                AcceptEvent();
            }
        }
        else if (e is InputEventMouseMotion mm)
        {
            if ((mm.ButtonMask & (MouseButtonMask.Left | MouseButtonMask.Right | MouseButtonMask.Middle)) != 0)
            {
                if (_dragging || (mm.Position - _press).Length() > 5)
                {
                    _dragging = true; _moved = true;
                    var d = (mm.Position - _last) / _zoom;
                    _center -= d; _tCenter -= d;
                    QueueRedraw();
                }
                _last = mm.Position;
            }
            var h = PlotAt(mm.Position);
            if (h != _hover) { _hover = h; QueueRedraw(); }
            MouseDefaultCursorShape = h != null || CityAt(mm.Position) != null || LinkAt(mm.Position) != null ? CursorShape.PointingHand : CursorShape.Arrow;
        }
        else if (e is InputEventMagnifyGesture mg) { ZoomAt(mg.Position, mg.Factor); AcceptEvent(); }
    }

    void ZoomAt(Vector2 at, float f)
    {
        var (_, ez) = EuropeView();
        var before = Km(at);
        var z = Math.Clamp(_tZoom * f, ez * 0.7f, 60);
        _moved = true;
        // zoom about the mouse: the point under it stays put
        _tZoom = z; _zoom = z;
        var after = Km(at);
        _center += before - after; _tCenter = _center;
        QueueRedraw();
    }

    void Click(Vector2 at)
    {
        var p = PlotAt(at);
        if (p != null) { ShowPlot(p); Picked?.Invoke(); return; }
        var l = LinkAt(at);
        if (l != null && CityAt(at) == null) { Link = l; LinkPicked?.Invoke(l); QueueRedraw(); return; }
        var c = CityAt(at);
        if (c != null) { ShowCity(c.Id); Picked?.Invoke(); }
    }

    float Detail => Mathf.Clamp((_zoom - CityZoom * 0.45f) / (CityZoom * 0.45f), 0, 1);

    PlotDef PlotAt(Vector2 at)
    {
        if (Detail < 0.5f || (Layers & MapLayer.Plots) == 0) return null;
        PlotDef best = null; var bd = 16f;
        foreach (var p in Plots.All)
        {
            var d = Screen(At(p.CityDef, p.X, p.Y)).DistanceTo(at);
            if (d < bd) { bd = d; best = p; }
        }
        return best;
    }

    CityDef CityAt(Vector2 at)
    {
        CityDef best = null; var bd = 22f;
        foreach (var c in Cities.All)
        {
            var d = Screen(At(c)).DistanceTo(at);
            if (d < bd) { bd = d; best = c; }
        }
        return best;
    }

    // ---------------- drawing ----------------
    /// <summary>0 by day, 1 at night, from the clock of the HQ.</summary>
    float Night()
    {
        var hq = Company?.Invoke()?.Hq;
        if (hq == null) return 0;
        var h = (float)(hq.Hours % 24);
        // dusk 18-21, dawn 5-8
        return h < 5 || h >= 21 ? 1 : h < 8 ? 1 - (h - 5) / 3 : h >= 18 ? (h - 18) / 3 : 0;
    }

    public override void _Draw()
    {
        var company = Company?.Invoke();
        if (company == null || Size.X < 10) return;
        var night = Night();
        var sea = new Color("#0d2131").Lerp(new Color("#060d16"), night);
        var land = new Color("#1d3346").Lerp(new Color("#111c28"), night);
        DrawRect(new Rect2(Vector2.Zero, Size), sea);
        var font = Ui.Body; var semi = Ui.BodySemi;
        var detail = Detail;

        // land, lakes, coast, borders, rivers in km space
        DrawSetTransform(Size / 2 - _center * _zoom, 0, new Vector2(_zoom, _zoom));
        DrawMesh(_land, null, null, land);
        DrawMesh(_lakes, null, null, sea);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        var view = new Rect2(Vector2.Zero, Size).Grow(40);
        foreach (var r in _coast) Poly(r, new Color("#6f97b8", 0.35f - night * 0.12f), view);
        foreach (var r in _rivers) Poly(r, new Color("#4f86b0", 0.45f), view);
        foreach (var r in _borders) Poly(r, new Color("#93a9bc", 0.22f), view, dashed: true);

        var hq = company.Hq;
        var home = At(hq.CityDef);

        // long-haul power and fiber between the cities
        if ((Layers & MapLayer.Power) != 0)
            foreach (var (a, b) in Plots.PowerLinks)
                DrawLine(Screen(At(Cities.Get(a))), Screen(At(Cities.Get(b))), new Color(Brand.Power, 0.35f * (1 - detail * 0.6f)), 2, true);
        if ((Layers & MapLayer.Fiber) != 0)
            foreach (var (a, b) in Plots.FiberLinks)
            {
                var pa = Screen(At(Cities.Get(a))); var pb = Screen(At(Cities.Get(b)));
                DrawDashedLine(pa, pb, new Color(Brand.Fiber, 0.5f * (1 - detail * 0.6f)), 1.5f, 6, true, true);
            }

        // the city details when zoomed in
        if (detail > 0.01f)
            foreach (var m in Plots.Maps)
            {
                var c = Cities.Get(m.City);
                if (!view.Grow(40 * _zoom).HasPoint(Screen(At(c)))) continue;
                CityDetail(company, m, c, detail, semi, font);
            }

        // own campuses: a line from the HQ with the distance
        foreach (var s in company.Campuses.Skip(1))
        {
            var p = CampusAt(s);
            var a = Screen(CampusAt(hq)); var b = Screen(p);
            // with a backbone link between them the link tells the story: the HQ line fades back
            var linked = (Layers & MapLayer.Backbone) != 0 && hq.Links.Any(l => l.Between(hq.CampusId, s.CampusId));
            DrawLine(a, b, new Color(Brand.Cooling, linked ? 0.2f : 0.75f), linked ? 1 : 2, true);
            var km = Cities.Km(hq.CityDef, s.CityDef);
            if (a.DistanceTo(b) > 70 && !linked)
                Tag((a + b) / 2, Loc.T("campus_km", km.ToString("N0", Culture)), Brand.Cooling, font, 12);
        }

        // the backbone between your campuses
        DrawBackbone(company, font, semi);
        DrawFailovers(company, semi);

        // cities
        foreach (var c in Cities.All)
        {
            var p = Screen(At(c));
            if (!view.HasPoint(p)) continue;
            var sel = c.Id == City;
            // cities light up at night
            if (night > 0.01f)
                for (var i = 3; i >= 1; i--) DrawCircle(p, 6 + i * 6 * (1 - detail * 0.5f), new Color(1f, 0.82f, 0.45f, 0.06f * night));
            DrawCircle(p, sel ? 6 : 4.5f, sel ? Brand.Amber : Brand.Ink.Lerp(new Color("#ffe1a0"), night));
            if (detail < 0.6f)
            {
                var label = Loc.T(c.Key);
                var size = sel ? 16 : 14;
                var w = semi.GetStringSize(label, HorizontalAlignment.Left, -1, size).X;
                var forSale = (Layers & MapLayer.Plots) != 0 && detail < 0.3f ? Plots.In(c.Id).Count(x => !company.Taken(x)) : 0;
                var pill = forSale > 0 ? 24 : 0;
                // the Dutch cities lie close together: their labels go to different sides
                var left = detail < 0.3f && LabelLeft.Contains(c.Id);
                var lift = detail < 0.3f && LabelUp.TryGetValue(c.Id, out var up) ? up : 0;
                var at = p + new Vector2(left ? -12 - w - pill : 9, 5 - lift);
                DrawString(semi, at, label, HorizontalAlignment.Left, -1, size, (sel ? Brand.Amber : Brand.Ink) * new Color(1, 1, 1, 1 - detail * 0.5f));
                if (forSale > 0) Pill(at + new Vector2(w + 5, -12), forSale.ToString(CultureInfo.InvariantCulture), Brand.Amber, semi);
            }
        }

        // rival campuses
        if ((Layers & MapLayer.Rivals) != 0)
        {
            var total = Math.Max(1e-6, hq.Rivals.Sum(r => r.SoldMw) + hq.MySoldMw);
            foreach (var (site, rival) in Plots.Rivals(hq))
            {
                var c = Cities.Get(site.City);
                var p = Screen(detail > 0.01f ? At(c, site.X, site.Y) : At(c)) + (detail > 0.01f ? Vector2.Zero : RivalOffset(site));
                if (!view.HasPoint(p)) continue;
                var col = new Color("#c58bff");
                Diamond(p, 5 + detail * 2, col, col.Darkened(0.4f));
                // a rival that is almost full is building: a little crane
                if (rival.Utilisation > 0.85)
                {
                    DrawLine(p + new Vector2(8, 4), p + new Vector2(8, -12), Brand.Amber, 1.5f);
                    DrawLine(p + new Vector2(3, -12), p + new Vector2(17, -12), Brand.Amber, 1.5f);
                    DrawLine(p + new Vector2(15, -12), p + new Vector2(15, -7), Brand.Amber, 1);
                }
                if (detail > 0.5f)
                    DrawString(font, p + new Vector2(10, 14), $"{rival.Name} · {(rival.SoldMw / total * 100).ToString("0", Culture)}%", HorizontalAlignment.Left, -1, 12, col * new Color(1, 1, 1, detail));
            }
        }

        // your campuses on top
        var pulse = 0.5f + 0.5f * Mathf.Sin((float)_clock * 5);
        for (var i = 0; i < company.Campuses.Count; i++)
        {
            var s = company.Campuses[i];
            var p = Screen(CampusAt(s));
            if (!view.HasPoint(p)) continue;
            if (Alert(s)) DrawCircle(p, 12 + 10 * pulse, new Color(Brand.Critical, 0.45f * (1 - pulse)));
            if (i == 0) DrawArc(p, 13, 0, Mathf.Tau, 28, Brand.Power, 2, true);
            Diamond(p, 8, Brand.Cooling, Brand.PanelSolid);
            if (detail > 0.3f)
                Tag(p + new Vector2(0, 22), $"{i + 1} · {Main.CampusLabel(s)}", ReferenceEquals(s, company.Current) ? Brand.Amber : Brand.Cooling, semi, 13);
        }

        ScaleBar(font);
    }

    /// <summary>
    /// Multi-site M4: while a disaster or DR test runs, a thick arrowed line from the stricken campus to the partner that
    /// took over (orange for a disaster, cyan for a test), with the traffic that moved and the failover clock.
    /// </summary>
    void DrawFailovers(Company company, Font semi)
    {
        foreach (var s in company.Campuses)
        {
            if (s.ActiveDisaster is not { Partner: > 0 } d) continue;
            var to = company.ById(d.Partner);
            if (to == null) continue;
            var a = Screen(CampusAt(s)); var b = Screen(CampusAt(to));
            if (a.DistanceTo(b) < 4) continue;
            var col = d.Drill ? Brand.Cooling : Brand.Fiber;
            DrawLine(a, b, new Color(col, 0.2f), 12, true);
            DrawLine(a, b, col, 3.5f, true);
            var dir = (b - a).Normalized(); var nrm = new Vector2(-dir.Y, dir.X);
            var len = a.DistanceTo(b);
            var n = Math.Max(2, (int)(len / 40));
            for (var k = 0; k < n; k++)
            {
                var t = (float)((_clock * 0.5 + k / (double)n) % 1);
                var p = a.Lerp(b, t);
                DrawColoredPolygon(new[] { p + dir * 7, p - dir * 4 + nrm * 5, p - dir * 4 - nrm * 5 }, Brand.Ink);
            }
            var pulse = 0.5f + 0.5f * Mathf.Sin((float)_clock * 6);
            DrawCircle(a, 14 + 8 * pulse, new Color(d.Drill ? Brand.Cooling : Brand.Critical, 0.35f * (1 - pulse)));
            var text = Loc.T(d.Drill ? "map_drill" : "map_failover") + " · " + d.Gbps.ToString("0.#", Culture) + " Gbit/s · " + IncidentCard.Clock(s.Hours - d.StartHour);
            Tag((a + b) / 2 + nrm * -16, text, col, semi, 13);
        }
    }

    static readonly HashSet<string> LabelLeft = new() { "middenmeer", "rotterdam", "brussels", "paris" };
    static readonly Dictionary<string, float> LabelUp = new() { ["middenmeer"] = 8, ["eemshaven"] = 6, ["rotterdam"] = -6, ["amsterdam"] = 0 };

    /// <summary>Where a campus sits: on its plot, else in its city.</summary>
    static Vector2 CampusAt(GameState s) => s.PlotDef is { } p ? At(p.CityDef, p.X, p.Y) : At(s.CityDef);

    static Vector2 RivalOffset(RivalSiteDef r) => new(10 + r.Rival * 7, 8 + (r.Rival % 2) * 6);

    void CityDetail(Company company, CityMap m, CityDef c, float a, Font semi, Font font)
    {
        Color A(Color col, float k = 1) => new(col, col.A * a * k);
        // the built-up area and its ring road, so the city reads as a place
        var mid = Screen(At(c));
        for (var i = 4; i >= 1; i--) DrawCircle(mid, i * 2.2f * _zoom, A(new Color(0.75f, 0.85f, 1f, 0.035f)));
        DrawArc(mid, 7.5f * _zoom, 0, Mathf.Tau, 64, A(new Color("#93a9bc"), 0.25f), 3, true);
        var name = Loc.T(c.Key).ToUpperInvariant();
        var nw = semi.GetStringSize(name, HorizontalAlignment.Left, -1, 20).X;
        DrawString(semi, mid + new Vector2(-nw / 2, -7.5f * _zoom - 8), name, HorizontalAlignment.Left, -1, 20, A(new Color(Brand.Ink, 0.35f)));
        var ix = Screen(At(c, m.IxX, m.IxY));
        if ((Layers & MapLayer.Fiber) != 0)
        {
            foreach (var r in m.Routes)
            {
                var (x1, y1, x2, y2) = Plots.RouteLine(m, r);
                var p1 = Screen(At(c, x1, y1)); var p2 = Screen(At(c, x2, y2));
                DrawLine(p1, p2, A(Brand.Fiber, 0.55f), 2, true);
                var lp = p1.Lerp(p2, 0.82f);
                DrawString(font, lp + new Vector2(4, -4), Catalog.Carriers[r.Carrier].Name, HorizontalAlignment.Left, -1, 11, A(Brand.Fiber, 0.9f));
            }
            DrawCircle(ix, 7, A(Brand.PanelSolid));
            DrawArc(ix, 7, 0, Mathf.Tau, 20, A(Brand.Fiber), 2.5f, true);
            DrawCircle(ix, 3, A(Brand.Fiber));
            DrawString(semi, ix + new Vector2(11, 5), m.Ix, HorizontalAlignment.Left, -1, 13, A(Brand.Fiber));
        }
        if ((Layers & MapLayer.Power) != 0)
        {
            var centre = At(c);
            foreach (var sub in m.Substations)
            {
                var sp = At(c, sub.X, sub.Y);
                var p = Screen(sp);
                // the high-voltage line leaves the city away from the centre
                var dir = (sp - centre).LengthSquared() < 0.01f ? new Vector2(1, 0) : (sp - centre).Normalized();
                DrawLine(p, Screen(sp + dir * 40), A(Brand.Power, 0.45f), 2.5f, true);
                DrawRect(new Rect2(p - new Vector2(6, 6), new Vector2(12, 12)), A(Brand.PanelSolid));
                DrawRect(new Rect2(p - new Vector2(6, 6), new Vector2(12, 12)), A(Brand.Power), false, 2);
                DrawLine(p + new Vector2(-2, -4), p + new Vector2(1, 0), A(Brand.Power), 1.5f);
                DrawLine(p + new Vector2(1, 0), p + new Vector2(-1, 0), A(Brand.Power), 1.5f);
                DrawLine(p + new Vector2(-1, 0), p + new Vector2(2, 4), A(Brand.Power), 1.5f);
                // the full name only for the substation of the picked plot; the others show their free capacity
                var mineSub = Plot != null && Plot.City == m.City && Plot.Substation == sub;
                DrawString(font, p + new Vector2(10, 4), mineSub ? Loc.T("map_sub_label", sub.Name, sub.FreeMva) : Loc.T("map_mva", sub.FreeMva), HorizontalAlignment.Left, -1, 11, A(Brand.Power, 0.9f));
            }
        }
        if ((Layers & MapLayer.Plots) == 0) return;
        foreach (var p in Plots.In(m.City))
        {
            var at = Screen(At(c, p.X, p.Y));
            var mine = company.CampusOn(p);
            var sel = Plot == p; var hov = _hover == p;
            var r = p.Size switch { >= 128 => 9f, >= 96 => 7.5f, _ => 6f };
            if (sel)
            {
                // reach of the carriers' fiber, and the lines to the substation and the exchange
                DrawArc(at, (float)Plots.NearKm * _zoom, 0, Mathf.Tau, 48, A(Brand.Fiber, 0.35f), 1.5f, true);
                var sub = p.Substation;
                DrawDashedLine(at, Screen(At(c, sub.X, sub.Y)), A(Brand.Power, 0.9f), 1.5f, 4, true, true);
                DrawDashedLine(at, ix, A(Brand.Fiber, 0.9f), 1.5f, 4, true, true);
            }
            var fill = mine != null ? Brand.Cooling : sel ? Brand.Amber : new Color(Brand.Amber, hov ? 0.45f : 0.2f);
            DrawRect(new Rect2(at - new Vector2(r, r), new Vector2(r * 2, r * 2)), A(fill));
            DrawRect(new Rect2(at - new Vector2(r, r), new Vector2(r * 2, r * 2)), A(mine != null ? Brand.Cooling : Brand.Amber), false, sel || hov ? 2.5f : 1.5f);
            if (p.Kind == PlotKind.Greenfield)
                DrawLine(at + new Vector2(-r + 2, r - 2), at + new Vector2(r - 2, -r + 2), A(mine != null ? Brand.PanelSolid : Brand.Amber, 0.7f), 1);
            var label = mine != null ? Main.CampusLabel(mine) : p.Name;
            DrawString(sel ? semi : font, at + new Vector2(r + 6, -r + 2), label, HorizontalAlignment.Left, -1, sel ? 14 : 12, A(sel ? Brand.Ink : mine != null ? Brand.Cooling : Brand.Amber));
            if (sel || hov)
                DrawString(font, at + new Vector2(r + 6, r + 10), $"{p.Size} m · {Ui.Money(p.Cost)}", HorizontalAlignment.Left, -1, 11, A(Brand.InkDim));
        }
    }

    void Poly(Vector2[] km, Color c, Rect2 view, bool dashed = false)
    {
        if (km.Length < 2) return;
        var pts = new Vector2[km.Length];
        var any = false;
        for (var i = 0; i < km.Length; i++) { pts[i] = Screen(km[i]); any |= view.HasPoint(pts[i]); }
        if (!any) return;
        if (!dashed) { DrawPolyline(pts, c, 1, true); return; }
        for (var i = 0; i + 1 < pts.Length; i += 2) DrawLine(pts[i], pts[i + 1], c, 1, true);
    }

    void Diamond(Vector2 p, float r, Color fill, Color edge)
    {
        var pts = new[] { p + new Vector2(0, -r), p + new Vector2(r, 0), p + new Vector2(0, r), p + new Vector2(-r, 0) };
        DrawColoredPolygon(pts, fill);
        DrawPolyline(pts.Append(pts[0]).ToArray(), edge, 1.5f, true);
    }

    void Tag(Vector2 centre, string text, Color c, Font font, int size)
    {
        var w = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        var r = new Rect2(centre - new Vector2(w / 2 + 6, size * 0.75f + 2), new Vector2(w + 12, size + 6));
        DrawStyleBox(Ui.Box(new Color(Brand.PanelSolid, 0.85f), 5, new Color(c, 0.5f), 1, 0), r);
        DrawString(font, new Vector2(r.Position.X + 6, r.Position.Y + size + 1), text, HorizontalAlignment.Left, -1, size, c);
    }

    void Pill(Vector2 at, string text, Color c, Font font)
    {
        var w = font.GetStringSize(text, HorizontalAlignment.Left, -1, 11).X;
        DrawStyleBox(Ui.Box(c, 7, null, 0, 0), new Rect2(at, new Vector2(w + 10, 16)));
        DrawString(font, at + new Vector2(5, 12), text, HorizontalAlignment.Left, -1, 11, Brand.PanelSolid);
    }

    void ScaleBar(Font font)
    {
        // a round number of km that is about 120 px long
        var km = 120 / _zoom;
        var step = new[] { 1, 2, 5, 10, 20, 50, 100, 200, 500 }.LastOrDefault(s => s <= km);
        if (step == 0) step = 1;
        var px = step * _zoom;
        var o = new Vector2(16, Size.Y - 18);
        DrawLine(o, o + new Vector2(px, 0), Brand.InkDim, 2);
        DrawLine(o, o + new Vector2(0, -6), Brand.InkDim, 2);
        DrawLine(o + new Vector2(px, 0), o + new Vector2(px, -6), Brand.InkDim, 2);
        DrawString(font, o + new Vector2(px + 8, 4), $"{step} km", HorizontalAlignment.Left, -1, 12, Brand.InkDim);
    }
}
