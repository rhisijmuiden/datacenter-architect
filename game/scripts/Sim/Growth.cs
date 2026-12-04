using System;
using System.Collections.Generic;
using System.Linq;

namespace DatacenterArchitect.Sim;

/// <summary>Step 9 (growth): the daily turn of all growth systems and their lines in the books.</summary>
public partial class GameState
{
    /// <summary>Runs once a game day, after the organisation and before the money.</summary>
    void GrowthDay(int day)
    {
        EnsureCompetitors();
        CampusDisasterDay(day);
        if (Branch)
        {
            // another campus: its own energy, office tenants and deliveries; the market, managed sites, the hosting
            // company, key people and the security operations centre are company matters at the HQ
            EnergyDay(day, GrowthRng(day, 2));
            OfficeDay(day, GrowthRng(day, 4));
            SupplyDay(day, GrowthRng(day, 9));
            return;
        }
        MarketDay(day);
        EnergyDay(day, GrowthRng(day, 2));
        SitesDay(day, GrowthRng(day, 3));
        BackboneDay(day);
        OfficeDay(day, GrowthRng(day, 4));
        HostingDay(day, GrowthRng(day, 5));
        KeyDay(day, GrowthRng(day, 6));
        CyberDay(day, GrowthRng(day, 7));
        DisasterDay(day, GrowthRng(day, 8));
        SupplyDay(day, GrowthRng(day, 9));
    }

    /// <summary>Money lines of the growth systems for one day (key, euros).</summary>
    IEnumerable<(string key, double v)> GrowthMoney()
    {
        if (Branch)
        {
            yield return ("inc_battery", BatteryEarnedDay);
            yield return ("cost_water", -WaterM3Day * WaterPrice);
            yield break;
        }
        var (sites, siteCost, offices) = SitesMoney();
        yield return ("inc_sites", sites);
        yield return ("inc_office_property", offices);
        yield return ("cost_sites", -siteCost);
        yield return ("inc_hosting", HostingMonthly / 30.0);
        yield return ("cost_hosting", -HostingCostMonthly / 30.0);
        // internal settlement: the hosting company pays your datacenter per rack and per Mbit; together these add up to zero
        var racks = Math.Round(InternalRackRent / 30.0); var mbit = Math.Round(InternalBandwidth / 30.0);
        yield return ("int_hosting_racks", -racks);
        yield return ("int_hosting_mbit", -mbit);
        yield return ("int_dc_hosting", racks + mbit);
        yield return ("inc_battery", BatteryEarnedDay);
        yield return ("cost_water", -WaterM3Day * WaterPrice);
        yield return ("cost_insurance", -InsurancePerMonth / 30.0);
        yield return ("cost_security_ops", -(Soc247 ? Soc247Fee : 0) / 30.0);
        yield return ("cost_salaries", -KeySalaries / 30.0);
        yield return ("cost_backbone", -BackboneCostPerMonth / 30.0);
        yield return ("inc_backbone_lease", BackboneIncomePerMonth / 30.0);
    }

    /// <summary>Once a month: dividends for shareholders on the stock exchange.</summary>
    void GrowthMonthEnd(long lastProfit) => PublicDividend(lastProfit);

    /// <summary>The growth systems in an older savegame.</summary>
    void MigrateGrowth()
    {
        Competitors ??= new(); News ??= new(); Offers ??= new(); PriceHistory ??= new();
        Sites ??= new(); OpenCountries ??= new(); Leases ??= new(); EnergyHistory ??= new(); KeyPeople ??= new();
        Hosting ??= new();
        Links ??= new();
        Hosting.PriceLevel ??= new(); Hosting.Customers ??= new(); Hosting.Servers ??= new(); Hosting.Waiting ??= new();
        Hosting.Orders ??= new(); Hosting.BigDeals ??= new(); Hosting.Revenue ??= new();
        Hosting.HourGbps ??= new(); Hosting.ChurnBy ??= new(); Hosting.Recent ??= new();
        // hosting phase C: start the gong count at the thousands an older save already has
        if (Hosting.GongMilestone == 0) Hosting.GongMilestone = Hosting.TotalCustomers / HostingCatalog.GongEvery;
        if (DemandMw <= 0) DemandMw = Market.StartDemandMw;
    }
}
