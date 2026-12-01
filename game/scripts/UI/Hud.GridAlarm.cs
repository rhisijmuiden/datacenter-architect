using System;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Grid power failure alarm: while the city grid is down a red banner pulses at the top of the screen, under the
/// resource bars, for as long as the outage lasts. It says whether the generators carry the site (how many run, diesel
/// left, grid expected back) or the site is dark (racks down, diesel gone). It sounds an alarm once when it appears,
/// and a click flies the camera to the generators. The news ticker moves down below it.
/// </summary>
public partial class Hud
{
    /// <summary>Click on the grid alarm: show the generators.</summary>
    public Action ShowGenerators;

    PanelContainer _gridAlarm;
    StyleBoxFlat _gridAlarmBox;
    Label _gridAlarmTitle, _gridAlarmText;
    double _gridAlarmT;

    /// <summary>The banner is up.</summary>
    public bool GridAlarmVisible => _gridAlarm != null && _gridAlarm.Visible;

    void BuildGridAlarm()
    {
        _gridAlarmBox = Ui.Box(new Color(Brand.Critical, 0.9f), 8, new Color("#ffd2cc"), 2, 10);
        _gridAlarm = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = "alarm_grid_tip", Visible = false, Name = "GridAlarm",
        };
        _gridAlarm.AddThemeStyleboxOverride("panel", _gridAlarmBox);
        _gridAlarm.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) ShowGenerators?.Invoke(); };
        var h = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        h.AddThemeConstantOverride("separation", 12);
        var icon = Ui.Text("⚡", 30, Colors.White); icon.MouseFilter = MouseFilterEnum.Ignore;
        icon.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.AutowrapMode = TextServer.AutowrapMode.Off;
        icon.CustomMinimumSize = new Vector2(26, 0);
        h.AddChild(icon);
        var v = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        v.AddThemeConstantOverride("separation", 0);
        _gridAlarmTitle = new Label { Uppercase = true, MouseFilter = MouseFilterEnum.Ignore, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
        _gridAlarmTitle.AddThemeFontOverride("font", Ui.DisplayBold);
        _gridAlarmTitle.AddThemeFontSizeOverride("font_size", 19);
        _gridAlarmTitle.AddThemeColorOverride("font_color", Colors.White);
        _gridAlarmText = Ui.Text("", 14, new Color("#fff4f2"));
        _gridAlarmText.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _gridAlarmText.MouseFilter = MouseFilterEnum.Ignore;
        _gridAlarmText.AutowrapMode = TextServer.AutowrapMode.Off;
        v.AddChild(_gridAlarmTitle); v.AddChild(_gridAlarmText);
        h.AddChild(v);
        _gridAlarm.AddChild(h);
        AddChild(_gridAlarm);
    }

    /// <summary>Show, fill and place the alarm banner (with the status bar update).</summary>
    void UpdateGridAlarm(GameState s)
    {
        if (_gridAlarm == null) BuildGridAlarm();
        var on = s.GridDown;
        if (on && !_gridAlarm.Visible) { World.UiSounds.Instance?.Alarm(); _gridAlarmT = 0; }
        _gridAlarm.Visible = on;
        if (!on) return;
        var (title, text) = GridAlarmText(s);
        _gridAlarmTitle.Text = title;
        _gridAlarmText.Text = text + "  ·  " + Loc.T("alarm_grid_click");
        _gridAlarm.ResetSize();
        _gridAlarm.Position = new Vector2(LeftEdge, _topRow.Position.Y + _topRow.Size.Y + 8);
    }

    /// <summary>Title and status line of the alarm: on generators, or dark.</summary>
    public static (string title, string text) GridAlarmText(GameState s)
    {
        var inf = s.Infra;
        var back = Math.Max(1, Math.Round(s.GridBackInHours));
        if (s.OnGeneratorPower)
        {
            var fuel = s.HasStaff(StaffRole.GeneratorTech) ? Loc.T("alarm_fuel_tech") : Loc.T("alarm_fuel", Math.Floor(s.FuelLeftHours));
            return (Loc.T("alarm_grid_title"), Loc.T("alarm_grid_gen", s.GeneratorsRunning, fuel, back));
        }
        var down = Math.Max(0, inf.LiveRacks - inf.RunningRacks);
        var gens = s.Objects.Exists(o => o.Kind == ObjKind.Generator && o.Status == ObjStatus.Live);
        var key = !gens ? "alarm_grid_nogen" : inf.Ats ? (s.FuelLeftHours <= 0 && inf.FuelHours > 0 ? "alarm_grid_dry" : "alarm_grid_short") : "alarm_grid_noats";
        return (Loc.T("alarm_dark_title"), Loc.T(key, down, back));
    }

    /// <summary>The banner breathes: the red glows brighter and dimmer about once a second.</summary>
    void PulseGridAlarm(double delta)
    {
        if (_gridAlarm == null || !_gridAlarm.Visible) return;
        _gridAlarmT += delta;
        var k = 0.5f + 0.5f * (float)Math.Sin(_gridAlarmT * Math.Tau * 0.9);
        _gridAlarmBox.BgColor = new Color("#b3261e").Lerp(Brand.Critical, k);
        _gridAlarmBox.BorderColor = new Color("#ffd2cc").Lerp(Colors.White, k);
    }

    /// <summary>Where the news ticker goes: below the alarm while it is up.</summary>
    float BelowTopRow => _topRow.Position.Y + _topRow.Size.Y + 6 + (GridAlarmVisible ? _gridAlarm.Size.Y + 6 : 0);
}
