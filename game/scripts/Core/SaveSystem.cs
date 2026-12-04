using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.Core;

public record SaveInfo(string Slot, string Company, DateTime SavedAt, DateTime GameDate, bool IsAutosave, int Campuses = 1);

/// <summary>
/// Local savegames only (offline game). A save is a folder user://saves/&lt;slot&gt;/ with company.json (the campuses and the
/// one in view) and one site-&lt;n&gt;.json per campus (multi-site phase M1). Older single-file saves (&lt;slot&gt;.json) still load:
/// they become campus 1, the head office, and are written as a folder the next time. Three rotating autosaves.
/// </summary>
public static class SaveSystem
{
    public const string Dir = "user://saves";
    public const int AutosaveSlots = 3;
    public const string CompanyFile = "company.json";
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    static string PathOf(string slot) => $"{Dir}/{Sanitize(slot)}.json";
    static string FolderOf(string slot) => $"{Dir}/{Sanitize(slot)}";
    static string SiteFile(int id) => $"site-{id}.json";

    public static string Sanitize(string slot)
    {
        var chars = slot.Trim().Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' ? c : '_').ToArray();
        var s = new string(chars).Trim();
        return string.IsNullOrEmpty(s) ? "save" : s;
    }

    /// <summary>Saves the whole company the campus belongs to.</summary>
    public static void Save(GameState state, string slot) => Save(Sim.Company.Of(state), slot);

    public static void Save(Company company, string slot)
    {
        // campuses that run in the background catch up first, so every file has the same date
        company.Flush();
        var dir = FolderOf(slot);
        DirAccess.MakeDirRecursiveAbsolute(dir);
        var now = DateTime.Now;
        var files = new List<string>();
        foreach (var s in company.Campuses)
        {
            s.GameVersion = GameVersion.Text;
            var file = SiteFile(s.CampusId);
            files.Add(file);
            if (!WriteAtomic($"{dir}/{file}", JsonSerializer.Serialize(new SaveEnvelope { Slot = Sanitize(slot), SavedAt = now, State = s }, Json))) return;
        }
        var head = new CompanyEnvelope
        {
            Slot = Sanitize(slot), SavedAt = now, Company = company.Hq.Options.Company, GameDate = company.Hq.Date,
            Active = company.Current.CampusId, Campuses = company.Campuses.Select(c => c.CampusId).ToList(), Version = GameVersion.Text,
        };
        if (!WriteAtomic($"{dir}/{CompanyFile}", JsonSerializer.Serialize(head, Json))) return;
        // campuses that are no longer part of the company, and the old single file of this slot
        using (var d = DirAccess.Open(dir))
            if (d != null)
                foreach (var f in d.GetFiles())
                    if (f.StartsWith("site-") && f.EndsWith(".json") && !files.Contains(f)) DirAccess.RemoveAbsolute($"{dir}/{f}");
        if (FileAccess.FileExists(PathOf(slot))) DirAccess.RemoveAbsolute(PathOf(slot));
    }

    /// <summary>Write next to the file first and swap it in, so a crash or full disk never leaves half a savegame behind.</summary>
    static bool WriteAtomic(string path, string text)
    {
        var tmp = path + ".tmp";
        using (var f = FileAccess.Open(tmp, FileAccess.ModeFlags.Write))
        {
            if (f == null) { GD.PushError($"Cannot write save {path}: {FileAccess.GetOpenError()}"); return false; }
            f.StoreString(text);
        }
        if (FileAccess.FileExists(path)) DirAccess.RemoveAbsolute(path);
        DirAccess.RenameAbsolute(tmp, path);
        return true;
    }

    /// <summary>Savegames bigger than this are not read (a normal one is a few MB).</summary>
    public const long MaxSaveBytes = 512L << 20;

    static string ReadText(string path)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (f == null || f.GetLength() > (ulong)MaxSaveBytes) return null;
        return f.GetAsText();
    }

    /// <summary>Reads a save envelope; broken, oversized or impossible files give null instead of an exception.</summary>
    static SaveEnvelope Read(string path)
    {
        var text = ReadText(path);
        if (text == null) return null;
        try
        {
            var env = JsonSerializer.Deserialize<SaveEnvelope>(text, Json);
            return env?.State != null && Plausible(env.State) ? env : null;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            GD.PushWarning($"Skipping broken save {path}: {e.Message}");
            return null;
        }
    }

    static CompanyEnvelope ReadCompany(string dir)
    {
        var text = ReadText($"{dir}/{CompanyFile}");
        if (text == null) return null;
        try
        {
            var c = JsonSerializer.Deserialize<CompanyEnvelope>(text, Json);
            return c?.Campuses is { Count: > 0 and <= Sim.Company.MaxCampuses } ? c : null;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or ArgumentException or InvalidOperationException)
        {
            GD.PushWarning($"Skipping broken save {dir}: {e.Message}");
            return null;
        }
    }

    /// <summary>Guards against edited or damaged saves that would make the game allocate huge grids.</summary>
    public static bool Plausible(GameState s) => s.PlotSize is >= 16 and <= 1024 && s.Options != null
        && (s.Ducts == null || (s.Ducts.Count <= 4096 && s.Ducts.All(d => d?.Points != null && d.Points.Count <= 512 && d.Points.All(p => p >= -1 && p <= s.PlotSize))));

    /// <summary>Loads a save and returns the campus that was in view (its <see cref="GameState.Company"/> holds the others).</summary>
    public static GameState Load(string slot) => LoadCompany(slot)?.Current;

    public static Company LoadCompany(string slot)
    {
        var dir = FolderOf(slot);
        if (DirAccess.DirExistsAbsolute(dir) && ReadCompany(dir) is { } head)
        {
            var list = new List<GameState>();
            foreach (var id in head.Campuses.Distinct())
            {
                var env = Read($"{dir}/{SiteFile(id)}");
                if (env == null) { if (list.Count == 0) return null; continue; }
                if (!Upgrade(env.State, slot)) { if (list.Count == 0) return null; continue; }
                env.State.CampusId = id;
                list.Add(env.State);
            }
            if (list.Count == 0) return null;
            return Sim.Company.From(list, Math.Max(0, list.FindIndex(s => s.CampusId == head.Active)));
        }
        // a save from before multi-site: one file, which becomes the head office
        var old = Read(PathOf(slot));
        if (old == null || !Upgrade(old.State, slot)) return null;
        old.State.CampusId = 1;
        return Sim.Company.Of(old.State);
    }

    static bool Upgrade(GameState s, string slot)
    {
        try { s.Migrate(); return true; }
        catch (Exception e) { GD.PushWarning($"Cannot upgrade save {slot}: {e.Message}"); return false; }
    }

    public static bool Delete(string slot)
    {
        var ok = false;
        var dir = FolderOf(slot);
        if (DirAccess.DirExistsAbsolute(dir)) ok = RemoveFolder(dir);
        if (FileAccess.FileExists(PathOf(slot))) ok = DirAccess.RemoveAbsolute(PathOf(slot)) == Error.Ok || ok;
        return ok;
    }

    /// <summary>Removes a save folder (only the files a save writes, then the folder).</summary>
    static bool RemoveFolder(string dir)
    {
        using (var d = DirAccess.Open(dir))
            if (d != null)
                foreach (var f in d.GetFiles())
                    if (f.EndsWith(".json") || f.EndsWith(".tmp")) DirAccess.RemoveAbsolute($"{dir}/{f}");
        return DirAccess.RemoveAbsolute(dir) == Error.Ok;
    }

    public static List<SaveInfo> List()
    {
        var list = new List<SaveInfo>();
        using var d = DirAccess.Open(Dir);
        if (d == null) return list;
        var folders = new HashSet<string>();
        foreach (var folder in d.GetDirectories())
        {
            var head = ReadCompany($"{Dir}/{folder}");
            if (head == null) continue;
            folders.Add(folder);
            list.Add(new SaveInfo(folder, head.Company ?? "", head.SavedAt, head.GameDate, folder.StartsWith("autosave"), head.Campuses.Count));
        }
        foreach (var file in d.GetFiles())
        {
            if (!file.EndsWith(".json")) continue;
            var slot = file[..^5];
            if (folders.Contains(slot)) continue;
            var env = Read($"{Dir}/{file}");
            if (env == null) continue;
            list.Add(new SaveInfo(slot, env.State.Options.Company, env.SavedAt, env.State.Date, slot.StartsWith("autosave")));
        }
        return list.OrderByDescending(s => s.SavedAt).ToList();
    }

    /// <summary>Writes autosave-1 and shifts older autosaves down, keeping three.</summary>
    public static void Autosave(GameState state)
    {
        DirAccess.MakeDirRecursiveAbsolute(Dir);
        for (var i = AutosaveSlots; i > 1; i--)
        {
            var to = $"autosave-{i}";
            var from = $"autosave-{i - 1}";
            if (!DirAccess.DirExistsAbsolute(FolderOf(from)) && !FileAccess.FileExists(PathOf(from))) continue;
            Delete(to);
            if (DirAccess.DirExistsAbsolute(FolderOf(from))) DirAccess.RenameAbsolute(FolderOf(from), FolderOf(to));
            if (FileAccess.FileExists(PathOf(from))) DirAccess.RenameAbsolute(PathOf(from), PathOf(to));
        }
        Save(state, "autosave-1");
    }

    public class SaveEnvelope
    {
        public string Slot { get; set; }
        public DateTime SavedAt { get; set; }
        public GameState State { get; set; }
    }

    /// <summary>company.json: which campuses the save has (file site-&lt;id&gt;.json each) and which one was in view.</summary>
    public class CompanyEnvelope
    {
        public int Format { get; set; } = 1;
        public string Slot { get; set; }
        public DateTime SavedAt { get; set; }
        public string Company { get; set; }
        public DateTime GameDate { get; set; }
        public int Active { get; set; } = 1;
        public List<int> Campuses { get; set; } = new();
        public string Version { get; set; }
    }
}
