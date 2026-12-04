using System;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect;

/// <summary>
/// Round Z3 (sketch board 11), rack inspection in first person. Only looking and learning: E opens the rack in front of
/// the walker (a badge beep first for a locked cage), the crosshair on a server shows its card (customer, generation,
/// power A/B, air in and out, ports and switch, status), R reports a failed disk (the repair runs through the normal
/// system) or has a worn one swapped, T switches the thermal camera.
/// </summary>
public partial class Main
{
    PanelContainer _rackCard, _rackHint, _thermalLegend;
    Label _rackHintText, _inspectMsg;
    string _cardSig = "";
    double _inspectTick, _msgUntil;
    PlacedObject _lookRack;
    Viewport.Msaa _msaaBefore;

    /// <summary>The rack under the crosshair within reach, or null.</summary>
    (PlacedObject rack, Vector3 local, float dist)? LookedAt()
    {
        if (!_walking || _state == null) return null;
        var cam = _fp.Camera;
        var eye = cam.GlobalPosition;
        var dir = -cam.GlobalBasis.Z;
        return RackInspect.Pick(_state, _fp.Floor, _world.RackY, eye, dir);
    }

    void InspectStart()
    {
        _cardSig = ""; _lookRack = null;
        _rackHint = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, Name = "RackHint" };
        _rackHint.AnchorLeft = _rackHint.AnchorRight = _rackHint.AnchorTop = _rackHint.AnchorBottom = 0.5f;
        _rackHint.OffsetTop = _rackHint.OffsetBottom = 48;
        _rackHint.GrowHorizontal = Control.GrowDirection.Both;
        _rackHintText = Ui.Text("", 16, Brand.Ink); _rackHintText.AutoTranslateMode = Control.AutoTranslateModeEnum.Disabled; _rackHintText.AutowrapMode = TextServer.AutowrapMode.Off;
        _rackHint.AddChild(Ui.Pad(_rackHintText, 12, 5, 12, 5));
        _ui.AddChild(_rackHint);

        _rackCard = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, Name = "ServerCard" };
        _rackCard.AddThemeStyleboxOverride("panel", Ui.Box(Brand.Panel, 10, Brand.Cooling with { A = 0.55f }, 1, 12, true));
        _rackCard.AnchorLeft = _rackCard.AnchorRight = _rackCard.AnchorTop = _rackCard.AnchorBottom = 0.5f;
        _rackCard.OffsetLeft = _rackCard.OffsetRight = 46;
        _rackCard.OffsetTop = _rackCard.OffsetBottom = -150;
        _ui.AddChild(_rackCard);

        _inspectMsg = Ui.Text("", 15, Brand.Ok);
        _inspectMsg.AutoTranslateMode = Control.AutoTranslateModeEnum.Disabled;
        _inspectMsg.MouseFilter = Control.MouseFilterEnum.Ignore;
        _inspectMsg.AnchorLeft = _inspectMsg.AnchorRight = 0.5f; _inspectMsg.AnchorTop = _inspectMsg.AnchorBottom = 0.5f;
        _inspectMsg.OffsetTop = _inspectMsg.OffsetBottom = 86;
        _inspectMsg.GrowHorizontal = Control.GrowDirection.Both;
        _inspectMsg.HorizontalAlignment = HorizontalAlignment.Center;
        _inspectMsg.Visible = false;
        _ui.AddChild(_inspectMsg);

        _thermalLegend = ThermalLegend();
        _ui.AddChild(_thermalLegend);
        _fp.Thermal = ToggleThermal;
        _fp.Report = ReportRack;
    }

    void InspectStop()
    {
        if (_world.Thermal) ToggleThermal();
        _world.EndInspect();
        foreach (var c in new Control[] { _rackHint, _rackCard, _inspectMsg, _thermalLegend }) c?.QueueFree();
        _rackHint = _rackCard = _thermalLegend = null; _inspectMsg = null; _rackHintText = null;
        _lookRack = null;
    }

    /// <summary>E: badge at a secure door when standing at one, else open or close the rack under the crosshair.</summary>
    void UseKey()
    {
        if (_world.CanBadge(_fp.Feet, _fp.Floor)) { _world.Badge(_fp.Feet, _fp.Floor); return; }
        var open = _world.OpenRack;
        var look = LookedAt();
        if (open != null && (look == null || look.Value.rack == open)) { _world.CloseRackDoor(); return; }
        if (look is not { } l) { _world.Badge(_fp.Feet, _fp.Floor); return; }
        if (_state.RackLocked(l.rack)) UiSounds.Instance?.Beep();
        _world.OpenRackDoor(l.rack);
        _state.Unlock(Achievements.Inspect);
    }

    void ToggleThermal()
    {
        _world.Thermal = !_world.Thermal;
        // the thermal camera reads the depth buffer, which some drivers leave empty with MSAA: off while it looks
        if (_world.Thermal) { _msaaBefore = GetViewport().Msaa3D; GetViewport().Msaa3D = Viewport.Msaa.Disabled; }
        else GetViewport().Msaa3D = _msaaBefore;
        if (_thermalLegend != null) _thermalLegend.Visible = _world.Thermal;
        if (_world.Thermal) _state.Unlock(Achievements.Inspect);
    }

    /// <summary>R in front of an open rack: report the failed disk or swap the worn one.</summary>
    void ReportRack()
    {
        var o = _world.OpenRack;
        if (o == null || _state == null) return;
        var key = _state.ReportFault(o);
        var good = key is "msg_inspect_reported" or "msg_inspect_swapped";
        InspectMessage(Loc.T(key, Ui.Money(GameState.DiskSwapCost)), good ? Brand.Ok : key == "msg_no_money" ? Brand.Critical : Brand.InkDim);
        if (good) UiSounds.Instance?.Beep();
        _cardSig = "";
    }

    void InspectMessage(string text, Color c)
    {
        if (_inspectMsg == null) return;
        _inspectMsg.Text = text;
        _inspectMsg.AddThemeColorOverride("font_color", c);
        _inspectMsg.Visible = true;
        _msgUntil = Time.GetTicksMsec() / 1000.0 + 3.0;
    }

    /// <summary>Each frame while walking: hint for the rack in front, the unit under the crosshair and its card.</summary>
    void UpdateInspect(double delta)
    {
        if (!_walking || _rackCard == null) return;
        if (_inspectMsg.Visible && Time.GetTicksMsec() / 1000.0 > _msgUntil) _inspectMsg.Visible = false;
        var open = _world.OpenRack;
        // walking away closes the rack behind you
        if (open != null && new Vector2(_fp.Position.X - (open.X + 0.5f), _fp.Position.Z - (open.Z + 0.5f)).Length() > RackInspect.CloseFrom) _world.CloseRackDoor();
        _inspectTick -= delta;
        if (_inspectTick > 0) return;
        _inspectTick = 0.08;
        var look = LookedAt();
        var badge = _world.CanBadge(_fp.Feet, _fp.Floor);
        // the hint under the crosshair
        string hint = null;
        if (!badge && look is { } l)
        {
            var hall = _state.RoomAt(l.rack.X, l.rack.Z, l.rack.Floor);
            var name = (hall?.Type == RoomType.DataHall ? _state.HallCode(hall) + " · " : "") + ServerFill.LabelText(ServerFill.LabelChars(l.rack.X, l.rack.Z, l.rack.Rot));
            hint = l.rack == open ? Loc.T("insp_hint_close", name) + (_state.FaultOf(open) is RackFault.Failed or RackFault.Predicted ? "   ·   " + Loc.T("insp_hint_report") : "")
                : Loc.T(_state.RackLocked(l.rack) ? "insp_hint_open_locked" : "insp_hint_open", name);
        }
        _rackHint.Visible = hint != null;
        if (hint != null) _rackHintText.Text = hint;
        // the unit under the crosshair in the open rack
        ServerFill.Unit? unit = null;
        if (open != null && _world.RackVisible && look is { } lk && lk.rack == open)
        {
            var cam = _fp.Camera;
            var at = RackInspect.OnFront(RackInspect.Frame(open, _world.RackY(open)), cam.GlobalPosition, -cam.GlobalBasis.Z);
            if (at is { } a) unit = RackInspect.UnitAt(RackInspect.Units(_state, open), a.Y);
        }
        _world.SetUnitFocus(open, unit);
        if (unit == null) { _rackCard.Visible = false; _cardSig = ""; return; }
        var card = RackInspect.Card(_state, open, unit.Value);
        var sig = card.Title + "|" + string.Join("|", card.Lines.Select(x => x.Value));
        _rackCard.Visible = true;
        if (sig == _cardSig) return;
        _cardSig = sig;
        FillCard(card);
    }

    void FillCard(ServerCard card)
    {
        foreach (var c in _rackCard.GetChildren()) c.QueueFree();
        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 4);
        var rack = Ui.Text(card.Rack, 12, Brand.InkDim); rack.AutoTranslateMode = Control.AutoTranslateModeEnum.Disabled; rack.AutowrapMode = TextServer.AutowrapMode.Off;
        box.AddChild(rack);
        var title = Ui.Text(card.Title, 17, Brand.Ink); title.AutoTranslateMode = Control.AutoTranslateModeEnum.Disabled; title.AutowrapMode = TextServer.AutowrapMode.Off;
        box.AddChild(title);
        box.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
        var grid = new GridContainer { Columns = 2, MouseFilter = Control.MouseFilterEnum.Ignore };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 3);
        foreach (var line in card.Lines)
        {
            var k = Ui.Text(Loc.T(line.Key), 13, Brand.InkDim); k.AutoTranslateMode = Control.AutoTranslateModeEnum.Disabled; k.AutowrapMode = TextServer.AutowrapMode.Off;
            var v = Ui.Text(line.Value, 14, line.Color); v.AutoTranslateMode = Control.AutoTranslateModeEnum.Disabled; v.AutowrapMode = TextServer.AutowrapMode.Off;
            grid.AddChild(k); grid.AddChild(v);
        }
        box.AddChild(grid);
        if (card.FaultHere && card.Fault is RackFault.Failed or RackFault.Predicted)
        {
            var r = Ui.Text(Loc.T(card.Fault == RackFault.Failed ? "insp_card_report" : "insp_card_swap", Ui.Money(GameState.DiskSwapCost)), 13, Brand.Warning);
            r.AutoTranslateMode = Control.AutoTranslateModeEnum.Disabled; r.AutowrapMode = TextServer.AutowrapMode.Off;
            box.AddChild(r);
        }
        _rackCard.AddChild(box);
    }

    /// <summary>The thermal camera's scale on the right: 16 to 48 °C in the palette the shader uses.</summary>
    static PanelContainer ThermalLegend()
    {
        var p = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, Name = "ThermalLegend" };
        p.AddThemeStyleboxOverride("panel", Ui.Box(Brand.Panel, 10, null, 1, 10));
        p.AnchorLeft = p.AnchorRight = 1; p.AnchorTop = p.AnchorBottom = 0.5f;
        p.OffsetLeft = p.OffsetRight = -24; p.OffsetTop = p.OffsetBottom = -150;
        p.GrowHorizontal = Control.GrowDirection.Begin;
        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var head = Ui.Text(Loc.T("insp_thermal"), 13, Brand.Ink); head.AutoTranslateMode = Control.AutoTranslateModeEnum.Disabled; head.AutowrapMode = TextServer.AutowrapMode.Off;
        box.AddChild(head);
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var grad = new Gradient();
        grad.RemovePoint(1); grad.RemovePoint(0);
        for (var i = 0; i <= 8; i++) grad.AddPoint(1 - i / 8f, RackInspect.Palette(16 + i * 4));
        var tex = new GradientTexture2D { Gradient = grad, Width = 14, Height = 220, FillFrom = new Vector2(0, 0), FillTo = new Vector2(0, 1) };
        row.AddChild(new TextureRect { Texture = tex, CustomMinimumSize = new Vector2(14, 220), MouseFilter = Control.MouseFilterEnum.Ignore });
        var marks = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(40, 220) };
        marks.AddThemeConstantOverride("separation", 0);
        for (var i = 0; i < 5; i++)
        {
            var l = Ui.Text($"{48 - i * 8} °C", 12, Brand.InkDim); l.AutoTranslateMode = Control.AutoTranslateModeEnum.Disabled; l.AutowrapMode = TextServer.AutowrapMode.Off;
            l.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            l.VerticalAlignment = i == 0 ? VerticalAlignment.Top : i == 4 ? VerticalAlignment.Bottom : VerticalAlignment.Center;
            marks.AddChild(l);
        }
        row.AddChild(marks);
        box.AddChild(row);
        var hint = Ui.Text(Loc.T("insp_thermal_hint"), 12, Brand.InkDim); hint.AutoTranslateMode = Control.AutoTranslateModeEnum.Disabled; hint.AutowrapMode = TextServer.AutowrapMode.Off;
        box.AddChild(hint);
        p.AddChild(box);
        return p;
    }

    /// <summary>
    /// --inspect-demo [card|fault|thermal|locked]: first person in front of a rack in the demo hall. "card" opens it and
    /// points at a server (its card shows), "fault" breaks the rack first so the failed disk blinks amber, "locked" puts the
    /// hall in cage zone (badge hint), "thermal" looks down the hot aisle behind a row with the thermal camera on.
    /// </summary>
    void InspectDemo(string[] args)
    {
        _playing = true;
        var s = _state;
        var thermal = args.Contains("thermal");
        var racks = s.Objects.Where(o => o.Kind == ObjKind.Rack && o.Rot == 0 && o.Status == ObjStatus.Live && !RackRenderer.DoorOpen(o.Id)).OrderBy(o => o.Z).ThenBy(o => o.X).ToList();
        // the thermal shot stands at the end of a row so both aisles show; the others in front of a rack in the middle
        var rack = thermal
            ? racks.FirstOrDefault(o => !racks.Any(x => x.Z == o.Z && x.X == o.X - 1) && _sim.Nav.Walkable(o.X - 1, o.Z - 1, o.Floor) && _sim.Nav.Walkable(o.X, o.Z - 2, o.Floor)
                && s.RoomAt(o.X - 1, o.Z - 2, o.Floor) is { Type: RoomType.DataHall })
            : racks.Skip(2).FirstOrDefault();
        rack ??= s.Objects.First(o => o.Kind == ObjKind.Rack && o.Rot == 0);
        if (args.Contains("fault")) { rack.Wear = 0; s.Break(rack); rack.Noticed = false; rack.RepairBy = 0; }
        if (args.Contains("locked") && s.RoomAt(rack.X, rack.Z, rack.Floor) is { } hall) hall.Zone = HallZone.Cage;
        s.ClearNotes();
        SetView(rack.Floor, false);
        _cam.SetView(0, 0.8f, 20, new Vector3(rack.X + 0.5f, 0, rack.Z + 1.5f));
        StartWalk();
        // stand in the cold aisle in front of the rack, a little to the right, looking at it
        var hot = _sim.Nav.Walkable(rack.X, rack.Z - 2, rack.Floor) ? 1.0f : 0.5f;
        var stand = thermal ? new Vector3(rack.X - 1.4f, 0, rack.Z - hot) : new Vector3(rack.X + 0.7f, 0, rack.Z + 1.5f);
        _fp.Position = new Vector3(stand.X, _fp.Position.Y, stand.Z);
        _world.Sync(0);
        var units = RackInspect.Units(s, rack);
        var target = units.Where(u => !RackInspect.Passive(u.Model)).OrderBy(u => Math.Abs(u.U - 24)).FirstOrDefault();
        if (args.Contains("fault")) target = units[Math.Max(0, RackInspect.FaultIndex(rack, units))];
        var y = _world.RackY(rack);
        var aim = RackInspect.Frame(rack, y) * new Vector3(0.05f, ServerFill.Bottom + (target.U + target.Height / 2f) * ServerFill.UHeight, ServerFill.FrontZ);
        if (thermal) { aim = new Vector3(rack.X + 8f, y + 1.0f, rack.Z - hot + 0.6f); ToggleThermal(); }
        var eye = new Vector3(stand.X, y + FirstPerson.Eye, stand.Z);
        var d = aim - eye;
        _fp.Yaw = Mathf.Atan2(-d.X, -d.Z);
        _fp.Pitch = Mathf.Atan2(d.Y, new Vector2(d.X, d.Z).Length());
        if (!thermal && !args.Contains("locked")) { _world.OpenRackDoor(rack); }
    }
}
