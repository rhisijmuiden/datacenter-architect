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

        // a burst of messages: three get their own toast, the rest fold into one summary; trouble gets a little more room
        var flow = new NoteFlow();
        var acts = Enumerable.Range(0, 6).Select(k => flow.Decide(10 + k * 0.1, NoteTone.Good)).ToList();
        Check(acts.Count(a => a == NoteFlow.Act.Show) == NoteFlow.Burst && flow.Good == 3 && flow.Folded == 3, "a burst of good news shows three toasts and folds the rest");
        Check(flow.Decide(10.7, NoteTone.Bad) == NoteFlow.Act.Show && flow.Decide(10.8, NoteTone.Bad) == NoteFlow.Act.Show
            && flow.Decide(10.9, NoteTone.Bad) == NoteFlow.Act.Summary && flow.Bad == 1 && flow.Worst == NoteTone.Bad, "trouble still gets its own toast in a burst, up to a limit");
        Check(flow.Decide(10 + NoteFlow.Window + 1.5, NoteTone.Info) == NoteFlow.Act.Show, "after a quiet spell toasts show again");
        flow.ClearSummary();
        Check(flow.Folded == 0, "the summary starts again once it is gone");
        Check(flow.Chime(1) && !flow.Chime(1.5) && flow.Chime(1 + NoteFlow.ChimeGap), "at most one chime per gap");
        Check(NoteFlow.Evict(new[] { NoteTone.Good, NoteTone.Info }, NoteTone.Bad) == -1
            && NoteFlow.Evict(new[] { NoteTone.Bad, NoteTone.Good, NoteTone.Info }, NoteTone.Bad) == 1
            && NoteFlow.Evict(new[] { NoteTone.Bad, NoteTone.Good, NoteTone.Info }, NoteTone.Info) == 0, "a problem pushes good news off screen first");
        Check(NoteFlow.Seconds(NoteTone.Bad) > NoteFlow.Seconds(NoteTone.Info), "trouble stays on screen longer");
        Check(new[] { "note_digest", "note_digest_one", "note_digest_bad", "note_digest_info", "note_digest_good", "note_digest_click" }.All(Loc.Table["nl"].ContainsKey), "summary toast texts have Dutch");
    }
}
