using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;

namespace DatacenterArchitect.Tests;

/// <summary>Tweaks: toasts get the right colour, and notes about a place remember where it happened.</summary>
public static partial class TestRunner
{
    static void NoteTests()
    {
        // colours by whole words: "cool" inside "cooling" or "ready" after "not" is no good news
        Check(NoteStyle.Tone("msg_cooling_short") == NoteTone.Bad, "too little cooling is red");
        Check(NoteStyle.Tone("msg_hall_not_ready") == NoteTone.Info && NoteStyle.Tone("msg_building_not_ready") == NoteTone.Info, "not finished yet is a plain notice");
        Check(NoteStyle.Tone("msg_hall_cool") == NoteTone.Good && NoteStyle.Tone("msg_building_done") == NoteTone.Good && NoteStyle.Tone("msg_carrier_live") == NoteTone.Good, "done, live and cooled down are green");
        Check(NoteStyle.Tone("msg_hall_hot") == NoteTone.Bad && NoteStyle.Tone("msg_fault") == NoteTone.Bad && NoteStyle.Tone("msg_customer_left") == NoteTone.Bad, "hot, faults and lost customers are red");
        Check(NoteStyle.Tone("msg_ev_outage_gen") == NoteTone.Bad && NoteStyle.Tone("msg_ev_outage_dark") == NoteTone.Bad && NoteStyle.Tone("msg_ev_outage_over") == NoteTone.Good, "a grid failure is always a red warning, even when the generators take over; the grid coming back is good news");
        Check(NoteStyle.Tone("msg_new_leads") == NoteTone.Info && NoteStyle.Tone("msg_disaster_storm") == NoteTone.Bad, "leads are a notice, disasters are red");
        Loc.Load();
        Check(Loc.Table["nl"].ContainsKey("note_more") && Loc.Table["nl"].ContainsKey("note_click") && Loc.Table["nl"].ContainsKey("hud_speed_4"), "toast and speed texts have Dutch");

        // a hall that overheats says where it is, and clearing the notes clears the places too
        var s = Quiet();
        var hall = s.Rooms.First(r => r.Type == RoomType.DataHall);
        s.ClearNotes();
        hall.Temp = 100;
        s.Advance(0.01);
        var i = s.Notes.FindIndex(n => n.key == "msg_hall_hot");
        Check(i >= 0 && s.NotePlaces.TryGetValue(i, out var at) && at.X == hall.X && at.Z == hall.Z && at.Floor == hall.Floor, "the hot-hall note points at the hall");
        s.ClearNotes();
        Check(s.Notes.Count == 0 && s.NotePlaces.Count == 0, "notes and places clear together");
    }
}
