using System;
using System.Linq;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect;

/// <summary>Screenshot set-ups for round Z1 (audits and tours).</summary>
public partial class Main
{
    /// <summary>
    /// --tour-demo [group|coach|visitors]: a datacenter with a hall, a viewing gallery along it, the lobby, a NOC with a
    /// glass front and a canteen. "group" runs a school class until it stands at the glass, "coach" looks at the road.
    /// </summary>
    void TourDemo(string[] args)
    {
        var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
        g.Options.Events = false;
        g.AddBuilding(BuildingKind.Datacenter, 4, 4, 28, 24, 1);
        g.AddRoom(RoomType.DataHall, 4, 4, 28, 12, 0);
        g.AddRoom(RoomType.Gallery, 4, 16, 28, 2, 0);
        g.AddRoom(RoomType.Reception, 4, 18, 12, 10, 0);
        g.AddRoom(RoomType.Noc, 16, 18, 8, 10, 0);
        g.AddRoom(RoomType.Canteen, 24, 18, 8, 10, 0);
        g.AddDoor(DoorType.Double, 8, 28, 1, 0);
        g.AddDoor(DoorType.Double, 6, 18, 1, 0);
        g.AddDoor(DoorType.Badge, 19, 18, 1, 0);
        g.AddDoor(DoorType.Single, 27, 18, 1, 0);
        g.AddDoor(DoorType.BadgeDouble, 30, 16, 1, 0);
        foreach (var (z, rot) in new[] { (6, 0), (8, 2), (11, 0), (13, 2) })
            for (var x = 8; x < 29; x++) g.AddObject(ObjKind.Rack, x, z, rot, 0);
        foreach (var z in new[] { 5, 9, 12 }) g.AddObject(ObjKind.Crah, 4, z, 1, 0);
        g.AddObject(ObjKind.NocWall, 19, 27, 2, 0);
        g.PaintSurface(8, 28, 2, 8, Surface.Footpath, out _);
        foreach (var o in g.Objects) o.Status = ObjStatus.Live;
        g.Hours = Math.Floor(g.Hours / 24) * 24 + 24 * ((8 - (int)g.Date.DayOfWeek) % 7 + 1) + 9.6;
        StartGame(g, false);
        SetView(0, false);
        _speed = 0;
        var tour = new Tour { Id = g.NextTourId++, Kind = TourKind.School, Hour = g.Hours + 0.05, Size = 12, Who = "De Regenboog" };
        g.Tours.Add(tour);
        if (args.Contains("--busy"))
            for (var i = 1; i <= 2; i++) g.Tours.Add(new Tour { Id = g.NextTourId++, Kind = TourKind.Press, Hour = g.Hours + 24 * i + 4, Size = 2, Who = "Tech Weekly" });
        if (args.Contains("group"))
        {
            // run the class in until it stands at the glass of the gallery
            for (var i = 0; i < 200; i++)
            {
                g.Advance(0.05); _sim.Tick(0.05);
                if (_sim.Groups.FirstOrDefault() is { Phase: 3 } grp && grp.Stops[grp.Next].Glass) { for (var k = 0; k < 6; k++) { g.Advance(0.05); _sim.Tick(0.05); } break; }
            }
            _cam.SetView(0.5f, 0.78f, 17, new Vector3(16, 0, 16));
        }
        else if (args.Contains("coach")) _cam.SetView(0.3f, 0.6f, 34, new Vector3(g.PlotSize / 2f, 0, g.PlotSize + 4));
        else _cam.SetView(0.45f, 0.9f, 30, new Vector3(18, 0, 16));
        if (args.Contains("visitors")) OpenPanel(PanelKind.Reputation, UI.ReputationPanel.TabVisitors);
    }

    /// <summary>
    /// --audit-demo [card]: the demo site holds Tier III and asks for Tier IV; the inspector has been round and left red
    /// flags at the findings (UPS and generators not 2N, a hall without 2N, a worn UPS). "card" opens the certificates.
    /// </summary>
    void AuditDemo(string[] args)
    {
        _playing = true;
        var s = _state;
        s.Money += 20_000_000;
        if (!s.Has(Exec.Compliance)) s.Execs.Add(new ExecHire { Role = Exec.Compliance });
        s.Certs.RemoveAll(c => c.Kind is CertKind.TierIII or CertKind.TierIV);
        s.Certs.Add(new Certificate { Kind = CertKind.TierIII, Valid = true, IssuedDay = s.Day - 40, ExpiresDay = s.Day + 1000, CheckDay = s.Day + 300 });
        var ups = s.Objects.FirstOrDefault(o => o.Kind == ObjKind.Ups);
        if (ups != null) ups.Wear = 72;
        // the card shows the Tier III renewal (near the top of the list), the world the Tier IV visit
        var kind = args.Contains("card") ? CertKind.TierIII : CertKind.TierIV;
        if (kind == CertKind.TierIII) s.Cert(CertKind.TierIII).ExpiresDay = s.Day + 90;
        s.RequestAudit(kind);
        if (s.Cert(kind) is { } c) c.VisitHour = 0;
        var v = s.StartVisit(kind);
        s.FinishVisit(v);
        s.ClearNotes();
        _speed = 0; _hud.SetSpeed(0);
        SetView(0, false);
        _cam.SetView(0.5f, 0.85f, 36, new Vector3(18, 0, 32));
        if (args.Contains("close")) _cam.SetView(0.5f, 0.7f, 11, new Vector3(31, 0, 15));
        if (args.Contains("plaque")) _cam.SetView(0.2f, 0.35f, 9, new Vector3(41, 1.4f, 27));
        if (args.Contains("card")) OpenPanel(PanelKind.Reputation, UI.ReputationPanel.TabCerts);
    }
}
