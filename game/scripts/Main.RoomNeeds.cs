using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;

namespace DatacenterArchitect;

/// <summary>
/// Build-bar help (Reinder, 2026-12-01): the room you last painted, drew or clicked is the "focus room". The build bar
/// marks the items its checklist still misses; once it is complete a green note says so and the marks go away.
/// </summary>
public partial class Main
{
    int _focusRoom = -1;
    bool _focusWasOpen;

    /// <summary>Make this room the one the build bar helps with.</summary>
    void FocusRoom(Room r)
    {
        if (r == null || _state == null) return;
        if (r.Id == _focusRoom) return;
        _focusRoom = r.Id;
        _focusWasOpen = RoomHints.For(_state, r).Count > 0;
        UpdateRoomNeeds();
    }

    /// <summary>Recompute the marks (once a second and after each build action).</summary>
    void UpdateRoomNeeds()
    {
        if (_hud == null) return;
        var r = _state?.Rooms.FirstOrDefault(x => x.Id == _focusRoom);
        if (r == null) { _focusRoom = -1; _hud.SetRoomNeeds(null, null); return; }
        var hints = RoomHints.For(_state, r);
        var name = RoomHints.RoomName(_state, r);
        if (hints.Count == 0 && _focusWasOpen)
        {
            _hud.Notify(Loc.T("msg_room_has_all", name), Brand.Ok);
            _focusWasOpen = false;
        }
        else if (hints.Count > 0) _focusWasOpen = true;
        _hud.SetRoomNeeds(name, hints);
    }
}
