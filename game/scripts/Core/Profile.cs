using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.Core;

/// <summary>
/// The player's profile over all savegames (step 11): achievements earned anywhere and the best medal per scenario.
/// Stored locally in user://profile.cfg, like the settings. A later Steam build can mirror this.
/// </summary>
public class Profile
{
    public const string FilePath = "user://profile.cfg";
    static Profile _instance;
    public static Profile Instance => _instance ??= Load(FilePath);

    readonly string _path;
    public readonly Dictionary<string, string> Achievements = new();
    public readonly Dictionary<string, int> Medals = new();
    /// <summary>Round Z4: your best attempts per weekly challenge ("2026-W49"), best first.</summary>
    public readonly Dictionary<string, List<WeeklyAttempt>> Weeks = new();

    Profile(string path) { _path = path; }

    public static Profile Load(string path)
    {
        var p = new Profile(path);
        var cfg = new ConfigFile();
        if (cfg.Load(path) != Error.Ok) return p;
        if (cfg.HasSection("achievements"))
            foreach (var k in cfg.GetSectionKeys("achievements")) p.Achievements[k] = cfg.GetValue("achievements", k).AsString();
        if (cfg.HasSection("medals"))
            foreach (var k in cfg.GetSectionKeys("medals")) p.Medals[k] = Mathf.Clamp(cfg.GetValue("medals", k).AsInt32(), 0, 3);
        if (cfg.HasSection("weekly"))
            foreach (var k in cfg.GetSectionKeys("weekly"))
                if (Weekly.TryParse(k, out _, out _)) p.Weeks[k] = DecodeAttempts(cfg.GetValue("weekly", k).AsString());
        return p;
    }

    public void Save()
    {
        var cfg = new ConfigFile();
        foreach (var (k, v) in Achievements) cfg.SetValue("achievements", k, v);
        foreach (var (k, v) in Medals) cfg.SetValue("medals", k, v);
        foreach (var (k, v) in Weeks) if (v.Count > 0) cfg.SetValue("weekly", k, EncodeAttempts(v));
        cfg.Save(_path);
    }

    public bool Has(string id) => Achievements.ContainsKey(id);

    /// <summary>Remember an achievement with the date it was first earned; returns true when it is new to the profile.</summary>
    public bool Earn(string id, string when)
    {
        if (Achievements.ContainsKey(id)) return false;
        Achievements[id] = when ?? "";
        Save();
        return true;
    }

    /// <summary>Keep the best medal of a scenario.</summary>
    public bool Medal(string scenario, int medal)
    {
        if (Medals.TryGetValue(scenario, out var m) && m >= medal) return false;
        Medals[scenario] = medal;
        Save();
        return true;
    }

    public int BestMedal(string scenario) => Medals.TryGetValue(scenario, out var m) ? m : 0;

    /// <summary>Copies what a game earned into the profile (for games loaded from an older version or another PC).</summary>
    public void Merge(IEnumerable<string> achieved, string scenario, int medal, string when)
    {
        var changed = false;
        foreach (var id in achieved ?? Enumerable.Empty<string>())
            if (!Achievements.ContainsKey(id)) { Achievements[id] = when ?? ""; changed = true; }
        if (scenario != null && !Sim.Weekly.IsWeeklyId(scenario) && medal > BestMedal(scenario)) { Medals[scenario] = medal; changed = true; }
        if (changed) Save();
    }

    // ---------------- weekly challenge (round Z4) ----------------
    public List<WeeklyAttempt> Attempts(string week) => Weeks.TryGetValue(week, out var l) ? l : new List<WeeklyAttempt>();

    /// <summary>Keep a weekly result; written to disk only when <paramref name="save"/> (the caller throttles it). Returns true when it changed.</summary>
    public bool RecordWeek(string week, WeeklyAttempt a, bool lowerIsBetter, bool save = true)
    {
        if (!Weekly.TryParse(week, out _, out _)) return false;
        if (!Weeks.TryGetValue(week, out var list)) Weeks[week] = list = new List<WeeklyAttempt>();
        var changed = Weekly.Merge(list, a, lowerIsBetter);
        if (changed) _dirty = true;
        if (save && _dirty) { Save(); _dirty = false; }
        return changed;
    }

    bool _dirty;
    public void SaveIfChanged() { if (_dirty) { Save(); _dirty = false; } }

    static string Clean(string t) => (t ?? "").Replace("|", "/").Replace(";", ",").Replace("\n", " ");

    public static string EncodeAttempts(IEnumerable<WeeklyAttempt> list) => string.Join(";", list.Select(a =>
        $"{Clean(a.GameId)}|{a.Value.ToString("R", CultureInfo.InvariantCulture)}|{a.Medal}|{Clean(a.Date)}|{Clean(a.Company)}"));

    public static List<WeeklyAttempt> DecodeAttempts(string text)
    {
        var list = new List<WeeklyAttempt>();
        foreach (var part in (text ?? "").Split(';'))
        {
            var f = part.Split('|');
            if (f.Length < 5 || !double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || double.IsNaN(v) || double.IsInfinity(v)) continue;
            int.TryParse(f[2], out var m);
            list.Add(new WeeklyAttempt { GameId = f[0], Value = v, Medal = Mathf.Clamp(m, 0, 3), Date = f[3], Company = f[4] });
            if (list.Count >= Weekly.MaxAttempts) break;
        }
        return list;
    }
}
