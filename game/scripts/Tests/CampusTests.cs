using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;
using FileAccess = Godot.FileAccess;

namespace DatacenterArchitect.Tests;

/// <summary>Multi-site phase M1: the company layer, a second campus, background campuses, savegame folders and managed sites.</summary>
public static partial class TestRunner
{
    static void CampusTests()
    {
        // ---- cities ----
        var ams = Cities.Get("amsterdam"); var fra = Cities.Get("frankfurt");
        Check(Math.Abs(Cities.Km(ams, fra) - 365) < 25, $"real distances between the cities (Amsterdam-Frankfurt {Cities.Km(ams, fra):0} km)");
        Check(Cities.All.Length == 11 && Cities.All.All(c => Countries.All.Any(k => k.Code == c.Country)), "every city lies in a country of the game");
        Check(Cities.PlotCost(Cities.Get("middenmeer"), 96) < Cities.PlotCost(ams, 96), "land in Middenmeer is cheaper than in Amsterdam");
        Check(Cities.ForCountry("de").Id == "frankfurt" && Cities.ForCountry("es").Id == "madrid" && Cities.ForCountry("nl").Id == "amsterdam", "a managed site's country has a city for its campus");

        // ---- a second campus ----
        var hq = Quiet();
        hq.Money = 50_000_000;
        var company = Company.Of(hq);
        Check(company.Campuses.Count == 1 && !hq.Branch && hq.Head == hq && hq.CampusId == 1, "an older game is one company with its campus as HQ");
        var before = hq.Money;
        var fr = company.AddCampus(fra, 96, out var why);
        Check(fr != null && why == null && company.Campuses.Count == 2, "buy a plot in Frankfurt: a second campus");
        Check(hq.Money == before - Cities.PlotCost(fra, 96), $"the plot and the setup are paid from the company account ({before - hq.Money})");
        Check(fr.Branch && fr.Head == hq && fr.PlotSize == 96 && fr.City == "frankfurt" && fr.CampusId == 2, "the new campus belongs to the HQ");
        Check(fr.Buildings.Count == 0 && fr.Objects.Count == 0 && Math.Abs(fr.Hours - hq.Hours) < 1e-9, "it starts as an empty plot on today's date");

        // one bank account
        Check(fr.Money == hq.Money, "both campuses show the same money");
        var m = hq.Money;
        fr.Spend(1_000_000);
        Check(hq.Money == m - 1_000_000 && fr.Money == hq.Money, "spending at a campus takes it from the company account");
        Check(fr.Books.Any(b => b.Lines.ContainsKey("cost_build")) && !hq.Books.Any(b => b.Lines.TryGetValue("cost_build", out var v) && v == -1_000_000), "each campus keeps its own books");

        // one management, one research tree, one logo, one name
        Check(fr.Execs.Count == 0 && fr.Has(Exec.Sales) == hq.Has(Exec.Sales) && fr.Training(Exec.Facility) == hq.Training(Exec.Facility), "the management at the HQ works for every campus");
        Check(fr.SalariesPerMonth < hq.SalariesPerMonth, "management salaries are paid once, at the HQ");
        Check(ReferenceEquals(fr.Researched, hq.Researched) && ReferenceEquals(fr.Options, hq.Options) && ReferenceEquals(fr.Logo, hq.Logo), "research, options and logo are shared");
        hq.Researched.Add("pwr_lithium");
        Check(fr.Done("pwr_lithium") && fr.BatteryFactor == 1.5, "research done once counts at every campus");
        fr.ResearchBudget = 2;
        Check(hq.ResearchBudget == 2, "the R&D budget is the company's");
        Check(Math.Abs(fr.ResearchPerDay - hq.ResearchPerDay) < 1e-9, "research points are counted for the whole company");

        // energy prices of the country
        var sto = company.AddCampus(Cities.Get("stockholm"), 64, out _);
        Check(sto != null && sto.EnergyIndex < hq.EnergyIndex && fr.EnergyIndex > hq.EnergyIndex, "energy is cheaper in Sweden and dearer in Germany");

        // ---- the clock: the campus in view every frame, the others in turn ----
        hq.Options.Events = false;
        var news = hq.News.Count;
        for (var i = 0; i < 200; i++) company.Advance(0.25);
        company.Flush();
        Check(company.Campuses.All(c => Math.Abs(c.Hours - hq.Hours) < 1e-6), "every campus keeps the same date");
        Check(fr.Competitors.Count == 0 || fr.News.Count == 0, "the market and the news run only at the HQ");
        Check(!fr.Bankrupt && fr.DaysInRed == 0, "only the HQ watches the bank account");

        // ---- building in the background ----
        var bg = Company.Of(Quiet());
        var home = bg.Hq; home.Money = 80_000_000;
        var site = bg.AddCampus(Cities.Get("middenmeer"), 96, out _);
        site.PaintSurface(2, 2, 4, 4, Surface.Yard, out _);
        var b = site.AddBuilding(BuildingKind.Datacenter, 20, 20, 16, 12, 1);
        Check(b != null && b.Stage == Stage.Foundation, "a building site at the campus that is not in view");
        for (var i = 0; i < 400 && b.Stage != Stage.Done; i++) bg.Advance(0.5);
        bg.Flush();
        Check(b.Stage == Stage.Done, $"the builders finish it in the background ({b.Stage})");
        Check(bg.Inbox.Any(n => n.campus == 1 && n.key == "msg_building_done" && n.at != null), "and a clickable note says so");
        var hall = site.AddRoom(RoomType.DataHall, 20, 20, 10, 12, 0);
        var dock = site.AddRoom(RoomType.LoadingDock, 30, 20, 6, 6, 0);
        for (var i = 0; i < 200 && (hall.Stage != Stage.Done || dock.Stage != Stage.Done); i++) bg.Advance(0.5);
        bg.Flush();
        Check(hall.Stage == Stage.Done && dock.Stage == Stage.Done, "rooms get their walls in the background");
        var rack = site.AddObject(ObjKind.Rack, 22, 23, 0, 0);
        Check(rack != null && rack.Status == ObjStatus.Ordered, "a rack ordered at the campus in the background");
        for (var i = 0; i < 200 && rack.Status != ObjStatus.Live; i++) bg.Advance(0.25);
        bg.Flush();
        Check(rack.Status == ObjStatus.Live, $"trucks, fitters and engineers bring it live without anyone on screen ({rack.Status})");
        var lone = Company.Of(Quiet());
        var noYard = lone.AddCampus(Cities.Get("rotterdam"), 64, out _);
        var nb = noYard.AddBuilding(BuildingKind.Office, 10, 10, 8, 8, 1);
        for (var i = 0; i < 40; i++) lone.Advance(1);
        lone.Flush();
        Check(nb.Stage == Stage.Foundation && nb.Work == 0 && lone.Inbox.Any(n => n.key == "msg_need_yard"), "without a materials yard nothing is built, and the campus says why");

        // switching keeps the clock and moves the work to the other campus
        bg.Switch(1);
        Check(bg.Current == site && bg.Active == 1, "switch to the second campus");
        bg.Advance(1);
        bg.Switch(0);
        Check(Math.Abs(home.Hours - site.Hours) < 1e-6, "switching back first lets the other campus catch up");

        // ---- at most eight ----
        var big = Company.Of(Quiet()); big.Hq.Money = 2_000_000_000;
        for (var i = 0; i < 9; i++) big.AddCampus(Cities.All[i % Cities.All.Length], 64, out _);
        Check(big.Campuses.Count == Company.MaxCampuses && big.CanAddCampus(ams, 64) == "msg_campus_max", "the company has at most eight own campuses");

        // ---- managed sites can become an own campus ----
        var mg = Quiet(); mg.Money = 50_000_000;
        var managed = new RemoteSite { Id = mg.NextId++, Name = "Mainhaven DC", Country = "de", City = "Mainhaven", Kind = SiteKind.Datacenter, Size = 1, Racks = 192, Built = true };
        mg.Sites.Add(managed);
        var cash = mg.Money;
        var conv = mg.ConvertSite(managed.Id, out why);
        Check(conv != null && conv.City == "frankfurt" && conv.CampusName == "Mainhaven DC" && conv.PlotSize == 96, "a managed site in Germany becomes an own campus in Frankfurt");
        Check(managed.CampusId == conv.CampusId && mg.Sites.Contains(managed) && mg.Money == cash, "the land is free and the managed site keeps running");
        Check(mg.ConvertSite(managed.Id, out why) == null, "a site converts only once");

        // ---- savegame folder ----
        hq.CampusName = null; fr.CampusName = "Frankfurt Main";
        company.Switch(1);
        SaveSystem.Save(fr, "unit-test-campus");
        Check(DirAccess.DirExistsAbsolute(SaveSystem.Dir + "/unit-test-campus") && FileAccess.FileExists(SaveSystem.Dir + "/unit-test-campus/company.json")
              && FileAccess.FileExists(SaveSystem.Dir + "/unit-test-campus/site-1.json") && FileAccess.FileExists(SaveSystem.Dir + "/unit-test-campus/site-2.json"), "a save is a folder: the company plus a file per campus");
        var lc = SaveSystem.LoadCompany("unit-test-campus");
        Check(lc != null && lc.Campuses.Count == 3 && lc.Current.CampusId == 2 && lc.Current.CampusName == "Frankfurt Main", "loading brings back every campus and the one in view");
        Check(lc != null && lc.Current.Branch && lc.Current.Money == lc.Hq.Money && lc.Hq.Money == hq.Money, "the loaded campuses share the HQ's money");
        Check(lc != null && ReferenceEquals(lc.Current.Researched, lc.Hq.Researched) && lc.Current.Done("pwr_lithium"), "and its research");
        var info = SaveSystem.List().FirstOrDefault(x => x.Slot == "unit-test-campus");
        Check(info != null && info.Campuses == 3, "the save list shows the number of campuses");
        Check(SaveSystem.Delete("unit-test-campus") && !DirAccess.DirExistsAbsolute(SaveSystem.Dir + "/unit-test-campus"), "deleting removes the folder");

        // an old single-file save becomes campus 1 and is written as a folder next time
        var old = Quiet();
        DirAccess.MakeDirRecursiveAbsolute(SaveSystem.Dir);
        using (var f = FileAccess.Open(SaveSystem.Dir + "/unit-test-old.json", FileAccess.ModeFlags.Write))
            f.StoreString(System.Text.Json.JsonSerializer.Serialize(new SaveSystem.SaveEnvelope { Slot = "unit-test-old", SavedAt = DateTime.Now, State = old }));
        var oc = SaveSystem.LoadCompany("unit-test-old");
        Check(oc != null && oc.Campuses.Count == 1 && oc.Hq.CampusId == 1 && !oc.Hq.Branch && oc.Hq.Buildings.Count == old.Buildings.Count, "an older save loads as the head office");
        SaveSystem.Save(oc.Hq, "unit-test-old");
        Check(!FileAccess.FileExists(SaveSystem.Dir + "/unit-test-old.json") && FileAccess.FileExists(SaveSystem.Dir + "/unit-test-old/company.json"), "saving it again writes the folder instead of the old file");
        SaveSystem.Delete("unit-test-old");
    }
}
