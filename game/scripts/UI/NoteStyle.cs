using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using Godot;

namespace DatacenterArchitect.UI;

public enum NoteTone { Info, Good, Bad }

/// <summary>
/// The colour of a notification toast: green for good news, red for trouble, amber for the rest.
/// Named keys first, then whole words of the key (never parts of words, so "msg_cooling_short" is not
/// good news because it contains "cool", and "msg_hall_not_ready" is not good news because it contains "ready").
/// </summary>
public static class NoteStyle
{
    static readonly HashSet<string> GoodKeys = new()
    {
        "msg_ev_fire_false", "msg_ev_outage_over", "msg_ev_heatwave_over", "msg_cyber_blocked",
        "msg_first_xc", "msg_investor", "msg_achievement", "msg_acquired", "msg_land_bought", "msg_country_open",
        "msg_office_let_customer", "msg_office_let_other", "msg_office_bought", "msg_insurance_paid",
        "msg_host_ddos_scrubbed", "msg_host_gong_customers", "msg_host_gong_deal", "msg_geo_failover",
        "msg_dis_flood_held", "msg_dis_lightning_held", "msg_dis_fire_held", "msg_drill_clean", "msg_dis_over_flood", "msg_dis_over_lightning", "msg_dis_over_fire", "msg_dis_over_drill",
        "msg_audit_clean", "msg_finding_fixed",
        "msg_wk_storm_over", "msg_heat_started", "msg_heat_tomatoes", "msg_heat_homes", "msg_heat_pool", "msg_refresh_done", "msg_refresh_start",
    };

    static readonly HashSet<string> BadKeys = new()
    {
        "msg_ev_outage_dark", "msg_ev_outage_gen", "msg_ev_fire_gas", "msg_ev_press_bad", "msg_ev_cable_cut", "msg_ev_bankrupt",
        "msg_contract_ended", "msg_customer_left", "msg_bankrupt", "msg_in_red", "msg_scenario_over", "msg_key_poach",
        "msg_moving_out", "msg_host_deal_end", "msg_host_ddos_partly", "msg_host_ddos_down", "msg_geo_broken",
        "msg_dis_flood", "msg_dis_lightning", "msg_dis_fire", "msg_audit_findings_major",
        "msg_refresh_room", "msg_refresh_soon", "msg_refresh_left", "msg_wk_storm",
    };

    /// <summary>Words that mark trouble. "not" alone is no trouble: "not finished yet" is a plain notice.</summary>
    static readonly HashSet<string> BadWords = new()
    {
        "need", "needs", "needed", "unreachable", "no", "hot", "offline", "congested", "short", "failed", "fail",
        "lost", "left", "bad", "quit", "cut", "bankrupt", "late", "below", "suspended", "withdrawn", "hit",
        "disaster", "full", "warning", "fault", "red", "poach",
    };

    static readonly HashSet<string> GoodWords = new()
    {
        "done", "live", "ready", "cool", "won", "signed", "hired", "renewed", "trained", "repaired", "replaced",
        "good", "arrived", "delivered", "restored", "nominated", "stays", "medal", "started", "expanded",
    };

    public static NoteTone Tone(string key)
    {
        if (string.IsNullOrEmpty(key)) return NoteTone.Info;
        if (GoodKeys.Contains(key)) return NoteTone.Good;
        if (BadKeys.Contains(key)) return NoteTone.Bad;
        var words = key.Split('_', StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray();
        if (words.Contains("not")) return NoteTone.Info;
        if (words.Any(BadWords.Contains)) return NoteTone.Bad;
        if (words.Any(GoodWords.Contains)) return NoteTone.Good;
        return NoteTone.Info;
    }

    public static Color Color(string key) => ColorOf(Tone(key));

    public static Color ColorOf(NoteTone tone) => tone switch
    {
        NoteTone.Good => Brand.Ok,
        NoteTone.Bad => Brand.Critical,
        _ => Brand.Amber,
    };
}
