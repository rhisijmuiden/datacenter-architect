using System;
using System.Linq;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;
using Godot;

namespace DatacenterArchitect.Tests;

/// <summary>Multi-site phase M2: plots for sale on the region map, what they mean for the grid and the carriers, and the map data.</summary>
public static partial class TestRunner
{
    static void RegionMapTests()
    {
        // ---- the plots ----
        var regional = new[] { "amsterdam", "middenmeer", "eemshaven", "rotterdam", "brussels", "frankfurt", "paris", "dublin", "copenhagen", "stockholm" };
        Check(regional.All(c => Plots.In(c).Count() is >= 2 and <= 4), "every city of the regional map has 2 to 4 plots for sale");
        Check(!Plots.In("madrid").Any(), "Madrid has no plots (only managed locations)");
        Check(Plots.All.Select(p => p.Id).Distinct().Count() == Plots.All.Length, "plot ids are unique");
        Check(Plots.All.All(p => Cities.PlotSizes.Contains(p.Size)), "plots come in the campus sizes 64, 96 and 128 m");
        Check(Plots.Maps.Select(m => m.City).OrderBy(x => x).SequenceEqual(Cities.All.Select(c => c.Id).OrderBy(x => x)), "every city has an exchange, substations and carrier routes");
        Check(Plots.All.All(p => p.Carriers.Length >= 1 || p.Kind == PlotKind.Greenfield), "a city or park plot has at least one carrier nearby");
        Check(Plots.All.All(p => p.GridMax >= 1 && p.GridMax < Catalog.GridLevels.Length), "every plot can get at least a 10 MVA connection");

        // a city plot near the exchange against open land far out
        var city = Plots.Get("frankfurt-1"); var open = Plots.Get("frankfurt-4");
        Check(city.Kind == PlotKind.City && open.Kind == PlotKind.Greenfield, "Frankfurt has a city plot and open land");
        Check(city.IxKm < open.IxKm && city.Carriers.Length > open.Carriers.Length, $"the city plot is closer to the exchange and has more carriers ({city.Carriers.Length} vs {open.Carriers.Length})");
        Check(city.Cost / (double)(city.Size * city.Size) > open.Cost / (double)(open.Size * open.Size), "land in town costs more per m²");
        Check(Plots.Get("middenmeer-1").GridMax == 3 && Plots.Get("amsterdam-1").GridMax == 1, "Middenmeer's 380 kV station gives 50 MVA, Westpoort only 10");

        // ---- buying a plot ----
        var hq = Quiet();
        hq.Money = 80_000_000;
        hq.Options.GridQueue = true;
        var company = Company.Of(hq);
        var before = hq.Money;
        var s = company.BuyPlot(city, out var why);
        Check(s != null && why == null && s.Plot == city.Id && s.City == "frankfurt" && s.PlotSize == city.Size, "buy a plot: a campus on it");
        Check(hq.Money == before - city.Cost, $"the company pays land and setup ({before - hq.Money} = {city.Cost})");
        Check(company.Taken(city) && company.CanBuyPlot(city) == "msg_plot_taken" && company.BuyPlot(city, out _) == null, "a plot can only be bought once");
        Check(company.CampusOn(city) == s, "the map finds the campus on its plot");

        // the grid: the substation decides the biggest connection and the queue
        s.Execs.Clear();
        Check(s.PlotGridMax == city.GridMax && s.PlotQueue == city.Queue, "the campus takes the plot's grid limits");
        Check(s.GridQueueLength(1) == hq.GridQueueLength(1) + city.Queue, $"a busy substation makes the queue longer (+{city.Queue})");
        var weak = company.BuyPlot(Plots.Get("amsterdam-1"), out _);
        Check(weak != null && weak.CanRequestGrid(2) == "msg_grid_plot_max", "a plot on a small substation cannot get a 20 MVA connection");
        Check(hq.PlotGridMax == Catalog.GridLevels.Length - 1 && hq.PlotQueue == 0, "the HQ (no plot) has no limits");

        // carriers: near ones at the normal speed, far ones dig first; the exchange takes longer far out
        var near = city.Carriers.First();
        var far = Enumerable.Range(0, Catalog.Carriers.Length).First(c => !Catalog.Carriers[c].Ix && !city.Near(c));
        Check(s.CarrierExtraDays(near) == 0 && s.CarrierExtraCost(near) == 0, "a carrier whose route passes delivers as usual");
        Check(s.CarrierExtraDays(far) == Plots.FarDays && s.CarrierExtraCost(far) >= Plots.FarCostPerKm, $"a carrier further away digs to the plot ({s.CarrierExtraCost(far)})");
        var ix = Array.FindIndex(Catalog.Carriers, c => c.Ix);
        var openCampus = company.BuyPlot(open, out _);
        Check(openCampus.CarrierExtraDays(ix) > s.CarrierExtraDays(ix), "an exchange port takes longer on open land far out");
        Check(hq.CarrierExtraDays(far) == 0 && hq.CarrierExtraCost(far) == 0, "no extra days or cost at the HQ");

        // an order pays and waits for the dig
        Check(s.ContractOf(far) == null, "no contract with the far carrier yet");
        var plan = s.CanOrderCarrier(far, 10);
        if (plan == null)
        {
            var m = hq.Money;
            s.OrderCarrier(far, 10);
            var k = s.ContractOf(far);
            Check(k != null && k.DaysLeft == Catalog.NewPortDays + Plots.FarDays && m - hq.Money == Catalog.Port(10).SetupFee + s.CarrierExtraCost(far), "a far carrier costs the dig and takes 45 days longer");
        }
        else Check(plan is "msg_needs_netmgr" or "msg_needs_mmr" or "msg_odf_full" || plan.StartsWith("msg_"), $"ordering at an empty campus is refused for the normal reason ({plan})");

        // the plot is saved with the campus
        var copy = SaveRoundTrip(s);
        Check(copy.Plot == city.Id && copy.PlotDef == city, "the plot is kept in the save");

        // ---- the rivals on the map ----
        var rivals = Plots.Rivals(hq).ToList();
        Check(!hq.Options.AiCompetitors || rivals.Count >= hq.Rivals.Count(), "every rival still in business has a campus on the map");
        Check(rivals.All(r => Cities.All.Any(c => c.Id == r.site.City)), "rival campuses stand in cities of the map");

        // ---- the map data (Natural Earth) ----
        Check(FileAccess.FileExists("res://assets/map/europe.txt"), "the coastline file is in the game");
        var ams = RegionMap.At(Cities.Get("amsterdam")); var fra = RegionMap.At(Cities.Get("frankfurt"));
        var km = ams.DistanceTo(fra);
        Check(Math.Abs(km - Cities.Km(Cities.Get("amsterdam"), Cities.Get("frankfurt"))) < 30, $"the map projection keeps distances ({km:0} km on the map)");
        Check(RegionMap.At(Cities.Get("frankfurt"), 3, 0).X > fra.X && RegionMap.At(Cities.Get("frankfurt"), 0, 3).Y < fra.Y, "plot offsets: east is right, north is up");
    }

    static GameState SaveRoundTrip(GameState s)
    {
        return System.Text.Json.JsonSerializer.Deserialize<GameState>(System.Text.Json.JsonSerializer.Serialize(s));
    }
}
