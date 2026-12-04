using System;
using System.Linq;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;
using Godot;

namespace DatacenterArchitect;

/// <summary>Screenshot set-ups for round Z2 (waste heat and the server lifecycle).</summary>
public partial class Main
{
    /// <summary>
    /// --heat-demo [panel|map]: the demo site with two heat exchangers at the east fence piping waste heat to the
    /// greenhouses next door, with a year of statements behind it. Combine with --time ...T21:00 for the pink glow.
    /// "panel" opens Infrastructure › Waste heat, "map" the region map on a plot.
    /// </summary>
    void HeatDemo(string[] args)
    {
        _playing = true;
        var s = _state;
        s.Money += 20_000_000;
        s.Researched.Add("cool_heat");
        s.Objects.RemoveAll(o => o.Kind is ObjKind.Tree or ObjKind.Shrub && o.X > s.PlotSize - 10);
        foreach (var z in new[] { 30, 34 })
        {
            PlacedObject ex = null;
            for (var dz = 0; dz < 6 && ex == null; dz++)
                for (var dx = 0; dx < 4 && ex == null; dx++)
                    ex = s.AddObject(ObjKind.HeatExchanger, s.PlotSize - 5 - dx, z + dz, 2, 0);
            if (ex != null) ex.Status = ObjStatus.Live;
            else GD.Print($"heat demo: no room near z {z}");
        }
        s.InvalidateInfra();
        // a year of deliveries behind it
        var today = (int)s.Day;
        for (var d = today - 330; d <= today; d++) s.HeatDay(d);
        s.ClearNotes();
        s.Touch();
        _cam.SetView(-0.55f, 0.62f, 70, new Vector3(s.PlotSize + 18, 0, s.PlotSize - 26));
        if (args.Contains("panel")) OpenPanel(PanelKind.Growth, GrowthPanel.TabHeat);
        if (args.Contains("map")) { OpenPanel(PanelKind.Map, 0); }
    }

    /// <summary>
    /// --lifecycle-demo [panel|racks|ewaste|pickup]: the warehouse of the demo site finished as a refurbish room with
    /// pallets of old servers, a yellow e-waste container beside it, customers on server generations 1 to 5 and one
    /// waiting for room. "panel" opens Infrastructure › Server lifecycle, "racks" looks along the hall at the LED colours,
    /// "ewaste" at the container, "pickup" catches the hook-lift lorry collecting it.
    /// </summary>
    void LifecycleDemo(string[] args)
    {
        _playing = true;
        var s = _state;
        s.Money += 20_000_000;
        var wh = s.Buildings.FirstOrDefault(b => b.Kind == BuildingKind.Warehouse);
        if (wh != null)
        {
            wh.Stage = Stage.Done; wh.Material = 0; wh.Work = 0;
            s.AddDoor(DoorType.Double, wh.X + 4, wh.Z + wh.D, 1, 0);
            var room = s.AddRoom(RoomType.Refurbish, wh.X, wh.Z, wh.W, wh.D, 0);
            if (room != null) { room.Stage = Stage.Done; s.RoomFinished(room); }
            if (!s.Objects.Any(o => o.Kind == ObjKind.Shredder)) s.AddObject(ObjKind.Shredder, wh.X + wh.W - 2, wh.Z + 1, 0, 0);
            foreach (var o in s.Objects.Where(o => o.Kind is ObjKind.RefurbBench or ObjKind.Shredder or ObjKind.PalletRack)) o.Status = ObjStatus.Live;
            PlacedObject bin = null;
            for (var dx = 0; dx < 8 && bin == null; dx++)
                for (var dz = 2; dz < 8 && bin == null; dz++)
                    bin = s.AddObject(ObjKind.EwasteBin, wh.X + wh.W + 1 + dx, wh.Z + dz, 0, 0);
            if (bin != null) bin.Status = ObjStatus.Live;
        }
        s.LifecycleDay((int)s.Day);
        // customers on every generation on sale so far, one waiting for room
        var deals = s.Deals.Where(d => d.State == DealState.Active && d.RackIds.Count > 0).ToList();
        for (var i = 0; i < deals.Count; i++)
        {
            deals[i].Gen = Math.Min(s.CurrentGen.Gen, new[] { 1, 2, 3 }[i % 3]);
            deals[i].ServerDay = s.Day - (4 - deals[i].Gen) * 420 - 100;
        }
        if (deals.Count > 1)
        {
            var w = deals[1];
            w.Refresh = RefreshState.NoRoom; w.RefreshTo = 5; w.RefreshUntil = s.Day + 41;
            w.RefreshHall = s.Rooms.First(r => r.Type == RoomType.DataHall).Id; w.RefreshKw = 18;
        }
        s.SyncRackGens();
        s.OldServers = 64;
        s.EwasteKg = GameState.EwasteBinKg * 0.65;
        s.GenSeen = s.CurrentGen.Gen;
        // a few months of the e-waste report
        var start = s.Date.AddMonths(-5);
        var rng = new Random(3);
        for (var m = 0; m < 6; m++)
        {
            var at = start.AddMonths(m);
            var inn = 40 + rng.Next(160);
            var resold = (int)(inn * 0.7); var donated = m == 2 ? (int)(inn * 0.1) : 0; var rec = inn - resold - donated;
            s.Ewaste.Add(new EwasteMonth
            {
                Year = at.Year, Month = at.Month, In = inn, Resold = resold, Donated = donated, Recycled = rec,
                DisksShredded = rec * GameState.DisksPerServer, DisksWiped = (resold + donated) * GameState.DisksPerServer,
                Kg = rec * GameState.KgPerServer, Euros = resold * 100 - rec * 0,
            });
        }
        if (args.Contains("pickup")) s.PickupHour = s.Hours - 0.6;
        s.InvalidateInfra();
        s.ClearNotes();
        s.Touch();
        var hall = s.Rooms.First(r => r.Type == RoomType.DataHall);
        if (args.Contains("racks"))
        {
            SetView(0, false);
            _cam.SetView(0.6f, 0.45f, 9, new Vector3(hall.X + hall.W / 2f, 0.8f, hall.Z + hall.D / 2f));
        }
        else if (args.Contains("ewaste") || args.Contains("pickup"))
            _cam.SetView(0.25f, 0.55f, 22, new Vector3((wh?.X ?? 40) + (wh?.W ?? 12) + 3, 0, (wh?.Z ?? 30) + 4));
        else
        {
            SetView(0, false);
            _cam.SetView(0.4f, 0.85f, 20, new Vector3((wh?.X ?? 40) + 6, 0, (wh?.Z ?? 30) + 4));
        }
        if (args.Contains("panel")) OpenPanel(PanelKind.Growth, GrowthPanel.TabLifecycle);
    }
}
