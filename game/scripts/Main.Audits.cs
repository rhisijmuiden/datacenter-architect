using System.Linq;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;

namespace DatacenterArchitect;

/// <summary>Round Z1: a finding on the audit card flies the camera to its spot; "Fix" starts the matching tool or screen.</summary>
public partial class Main
{
    void ShowFinding(Finding f)
    {
        if (f == null || !_playing) return;
        CloseDrawer();
        if (f.Obj != 0 && _state.Objects.FirstOrDefault(o => o.Id == f.Obj) is { } o) { ShowObject(o); return; }
        ShowRoom(_state.Rooms.FirstOrDefault(r => r.Id == f.Room));
    }

    void FixFinding(Finding f)
    {
        if (f == null || !_playing) return;
        var room = _state.Rooms.FirstOrDefault(r => r.Id == f.Room);
        var (fix, place) = GameState.FixOf(f);
        switch (fix)
        {
            case FindingFix.Place:
                CloseDrawer();
                ShowRoom(room);
                _hud.Pick(new BuildItem(Mode.Object, (int)place));
                break;
            case FindingFix.Replace: ShowFinding(f); break;
            case FindingFix.Doors:
            case FindingFix.Security: ShowRoom(room); OpenPanel(PanelKind.Reputation, ReputationPanel.TabSecurity); break;
            case FindingFix.Staff: OpenStaff(0); break;
            case FindingFix.PowerTree: ShowRoom(room); OpenPanel(PanelKind.Power, PowerPanel.TabTree); break;
            case FindingFix.Network: OpenNetwork(); break;
            case FindingFix.Certs: OpenPanel(PanelKind.Reputation, ReputationPanel.TabCerts); break;
            case FindingFix.Energy: OpenPanel(PanelKind.Power, PowerPanel.TabEnergy); break;
            default: ShowFinding(f); break;
        }
    }
}
