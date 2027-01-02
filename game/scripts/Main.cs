using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using DatacenterArchitect.UI;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect;

/// <summary>Entry point: sets up the world, camera and UI, and switches between the title screen and a running game.</summary>
public partial class Main : Node3D
{
    WorldView _world;
    CameraRig _cam;
    FirstPerson _fp;
    bool _walking;
    (int floor, bool roofs, bool grid) _beforeWalk;
    Control _walkHint;
    Ambience _sound;
    Music _music;
    UiSounds _uiSounds;
    Timelapse _lapse;
    PhotoMode _photo;
    int _speedBeforePhoto;
    bool _gridBeforePhoto;
    Control _ui;
    Hud _hud;
    MainMenu _menu;
    GameState _state;
    Simulation _sim;
    bool _playing;
    int _speed = 1;
    double _hudTimer, _soundTimer;
    int _nearRacks;
    double _autosaveTimer, _goalTimer;
    TutorialCoach _coach;
    PlanBar _planBar;
    bool _planMode;
    HashSet<int> _planIds;
    BuildItem _item = BuildItem.Select;
    int _rot, _floors = 1;
    bool _basement;
    /// <summary>Paint tool options: draw the room with its own walls (the old way), or fill the whole closed space.</summary>
    bool _roomWalls, _roomFill;
    /// <summary>Wall tool: the grid corner where the drag started.</summary>
    Vector2I? _wallStart;
    Facade _facade = Facade.Brick;
    Vector2I? _dragStart;
    // curve tool: first click sets the start, second the end, the mouse bends it, the third click builds
    Vector2? _curveA, _curveB;
    int _curveWidth = 4;
    Vector2I _hoverCell;
    Vector2 _hoverPoint;
    /// <summary>Game hours per real second for pause, normal, fast and fastest.</summary>
    /// <summary>Game hours per real second for pause, normal, fast, very fast and fastest (a game year in about 15 minutes).</summary>
    static readonly double[] HoursPerSecond = { 0, 0.25, 1, 3, 10 };

    public override void _Ready()
    {
        Loc.Load();
        TranslationServer.SetLocale(AppSettings.Instance.Language);
        var args = OS.GetCmdlineUserArgs();
        if (args.Contains("--run-tests")) { CallDeferred(nameof(RunTests)); return; }

        _world = new WorldView(); AddChild(_world);
        _cam = new CameraRig(); AddChild(_cam);
        _fp = new FirstPerson { Name = "Walker" }; AddChild(_fp);
        _fp.Exit = StopWalk; _fp.Moved = WalkView;
        _fp.Shut = (cx, cz, tx, tz, f) => _world.DoorShut(cx, cz, tx, tz, f);
        _fp.BadgeIn = UseKey;
        _sound = new Ambience(); AddChild(_sound);
        _music = new Music(); AddChild(_music);
        AddChild(new LogoArt());
        _uiSounds = new UiSounds(); AddChild(_uiSounds);
        AddChild(new Thumbnails());
        _lapse = new Timelapse { Name = "Timelapse", State = () => _state, Playing = () => _playing && !_walking && _photo == null, World = _world };
        AddChild(_lapse);
        ApplyDisplay(); ApplyOther();
        var layer = new CanvasLayer(); AddChild(layer);
        _ui = new Control { Theme = Ui.BuildTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        _ui.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_ui);
        ShowTitle();
        if (AppSettings.Instance.CheckUpdatesOnStart && GameVersion.BuildChannel != "dev") _ = BackgroundUpdateCheck();
        var bench = Array.IndexOf(args, "--bench");
        if (bench >= 0 && bench + 1 < args.Length) { _ = RunBench(int.Parse(args[bench + 1]), args); return; }
        var shot = Array.IndexOf(args, "--screenshot");
        if (shot >= 0 && shot + 1 < args.Length) _ = Screenshot(args[shot + 1], args);
    }

    // ---------------- screens ----------------
    void ShowTitle()
    {
        StopWalk(); StopPhoto();
        _playing = false;
        _hud?.QueueFree(); _hud = null;
        _coach?.QueueFree(); _coach = null;
        _planBar?.QueueFree(); _planBar = null; _planMode = false;
        SetState(Demo.Build());
        _world.GridVisible = false;
        _world.Roofs = true; _world.ViewFloor = 0;
        _cam.SetView(0.6f, 0.62f, 80, new Vector3(30, 0, 34));
        _cam.InputEnabled = false;
        _menu = new MainMenu
        {
            Continue = () => LoadSlot(SaveSystem.List().First().Slot),
            NewGame = () => _ui.AddChild(new NewGameDialog(StartNew)),
            LoadGame = () => _ui.AddChild(new SaveLoadDialog(false, () => null, LoadSlot)),
            Options = OpenOptions,
            Info = OpenInfo,
            ToggleLanguage = ToggleLanguage,
            Quit = () => GetTree().Quit(),
        };
        _ui.AddChild(_menu);
    }

    void SetState(GameState s)
    {
        _state = s;
        _company = Company.Of(s);
        _sim = new Simulation(s);
        _world.Build(s, _sim);
        _landRev = s.LandRevision;
    }

    void StartNew(NewGameOptions o)
    {
        if (o.Weekly != null && Sim.Weekly.TryParse(o.Weekly, out var wy, out var ww)) { StartGame(Sim.Weekly.Start(Sim.Weekly.For(wy, ww), o), true); return; }
        o.Weekly = null;
        var sc = o.Scenario != null && Scenarios.ById.TryGetValue(o.Scenario, out var d) ? d : null;
        StartGame(sc != null ? Scenarios.Start(sc, o) : GameState.New(o), true);
    }

    void LoadSlot(string slot)
    {
        var s = SaveSystem.Load(slot);
        if (s == null) { _hud?.Notify(Loc.T("msg_load_failed")); return; }
        StartGame(s, false);
        _hud.Notify(Loc.T("msg_loaded", s.Options.Company), Brand.Ok);
    }

    void StartGame(GameState s, bool fresh)
    {
        StopWalk(); StopPhoto(); ResetOutages(); _autoDoors.Clear();
        Profile.Instance.Merge(s.Head.Achieved, s.Head.ScenarioId, s.Head.ScenarioMedal, s.Date.ToString("yyyy-MM-dd"));
        _menu?.QueueFree(); _menu = null;
        _hud?.QueueFree();
        _coach?.QueueFree(); _coach = null;
        _planBar?.QueueFree(); _planBar = null; _planMode = false;
        // the title screen shows the demo site in the background: swap it for the game that starts or loads now
        SetState(s);
        _world.GridVisible = true;
        _world.Roofs = true; _world.ViewFloor = 0;
        _cam.InputEnabled = true;
        _cam.SetView(s.CamYaw, s.CamPitch, s.CamDistance, new Vector3(s.CamTarget[0], s.CamTarget[1], s.CamTarget[2]));
        if (fresh) _cam.SetView(0.6f, 0.9f, 70, new Vector3(s.PlotSize / 2f, 0, s.PlotSize / 2f + 4));
        _cam.Bounds = new Rect2(-30, -30, s.PlotSize + 60, s.PlotSize + 60);
        _hud = new Hud
        {
            State = () => _state,
            ToolChanged = OnTool,
            SpeedChanged = sp => _speed = sp,
            FloorsChanged = f => { _floors = f; UpdateGhost(); },
            FacadeChanged = f => _facade = f,
            BasementChanged = on => { _basement = on; UpdateGhost(); },
            RoomWallsChanged = on => { _roomWalls = on; UpdateGhost(); },
            RoomFillChanged = on => { _roomFill = on; UpdateGhost(); },
            CyclePriority = CyclePriority,
            RotateLeft = () => _cam.RotateStep(1), RotateRight = () => _cam.RotateStep(-1), Walk = StartWalk, Photo = StartPhoto,
            ToggleGrid = () => _world.GridVisible = !_world.GridVisible,
            ToggleDayNight = () => { var st = AppSettings.Instance; st.DayNight = !st.DayNight; st.Save(); ApplyOther(); },
            ToggleWeather = () => { var st = AppSettings.Instance; st.Weather = !st.Weather; st.Save(); ApplyOther(); },
            ToggleRoofs = () => SetView(_world.ViewFloor, !_world.Roofs),
            FloorUp = () => SetView(StepFloor(1), false),
            FloorDown = () => SetView(StepFloor(-1), StepFloor(-1) == 0 && _world.Roofs),
            OpenInfo = OpenInfo, OpenHelp = () => OpenHelp(), OpenOptions = OpenOptions, OpenMenu = OpenPause, ToggleLanguage = ToggleLanguage,
            OpenSection = ToggleSection,
            OpenSectionTab = (sec, tab) => OpenSectionTab(sec, tab),
            Undo = DoUndo, Redo = DoRedo, TogglePlan = TogglePlan, OpenBlueprints = OpenBlueprintLibrary,
            SwitchCampus = SwitchCampus, NewCampus = OpenNewCampus,
            OpenPower = OpenPower, OpenNetwork = OpenNetwork, OpenCompany = OpenCompany, OpenStaff = OpenStaff, OpenReputation = OpenReputation, OpenGrowth = OpenGrowth, ShowGenerators = ShowGenerators, ToggleOverlay = m => SetOverlay(_world.Overlay.Mode == (OverlayMode)m ? OverlayMode.None : (OverlayMode)m),
        };
        _ui.AddChild(_hud);
        _ui.MoveChild(_hud, 0);
        _coach = new TutorialCoach { State = () => _state, Goals = () => _hud?.Goals ?? Array.Empty<(string, bool)>(), Hud = _hud, OpenSection = (sec, tab) => OpenSectionTab(sec, tab) };
        _ui.AddChild(_coach);
        _ui.MoveChild(_coach, 1);
        _planMode = false;
        _planBar = new PlanBar { State = () => _state, PlanMode = () => _planMode, Build = BuildPlan, Discard = DiscardPlan, Toggle = TogglePlan };
        _ui.AddChild(_planBar);
        _ui.MoveChild(_planBar, 2);
        _playing = true; _speed = 1; _autosaveTimer = 0; _item = BuildItem.Select; _bankruptShown = false; _focusRoom = -1;
        _inspectCell = null; _inspectDoor = -1; SetOverlay(OverlayMode.None);
        _hud.UpdateStats(_state);
        _history.Clear(); RefreshUndo();
        UpdateGoals();
        RefreshCampuses();
        if (fresh)
        {
            _hud.Notify(Loc.T(s.Options.AiCompetitors ? "msg_welcome_ai" : "msg_welcome", s.Options.Company));
            _hud.Notify(Loc.T("msg_start_hint"), Brand.Cooling);
            if (s.Scenario is ScenarioDef sd) _hud.Notify(Loc.T("msg_scenario_start", Loc.T("sc_" + sd.Id), Loc.T("sc_" + sd.Id + "_goal")), Brand.Amber);
        }
    }

    /// <summary>Glide the camera to an object, switch to its floor and select it (links in the overview screens).</summary>
    void ShowObject(PlacedObject o)
    {
        if (o == null || _cam == null) return;
        if (_walking) return;
        // close the screen so the object is in view
        CloseDrawer();
        var (w, d) = GameState.Footprint(o);
        if (_world.ViewFloor != o.Floor || _world.Roofs) SetView(o.Floor, false);
        _cam.FlyTo(new Vector3(o.X + w / 2f, 0, o.Z + d / 2f), 22);
        Inspect(new Vector2I(o.X, o.Z));
    }

    /// <summary>Grid failure alarm clicked: fly to the generators (the middle of the group) and inspect the first one.</summary>
    void ShowGenerators()
    {
        if (_state == null || _cam == null || _walking) return;
        var gens = _state.Objects.Where(o => o.Kind == ObjKind.Generator && !_state.IsPlanned(o)).ToList();
        if (gens.Count == 0) { OpenPower(); return; }
        CloseDrawer();
        if (_world.ViewFloor != 0 || !_world.Roofs) SetView(0, true);
        var (x0, z0) = (gens.Min(o => o.X), gens.Min(o => o.Z));
        var (x1, z1) = (gens.Max(o => o.X + GameState.Footprint(o).w), gens.Max(o => o.Z + GameState.Footprint(o).d));
        _cam.FlyTo(new Vector3((x0 + x1) / 2f, 0, (z0 + z1) / 2f), Math.Clamp(Math.Max(x1 - x0, z1 - z0) * 1.4f, 18, 60));
        Inspect(new Vector2I(gens[0].X, gens[0].Z));
    }

    /// <summary>A clicked notification: fly to the device (and inspect it) or to the building, room or wall.</summary>
    void ShowPlace(NotePlace p)
    {
        if (_cam == null || _walking || _state == null) return;
        if (p.ObjectId != 0 && _state.Objects.FirstOrDefault(o => o.Id == p.ObjectId) is { } o) { ShowObject(o); return; }
        CloseDrawer();
        if (_world.ViewFloor != p.Floor || _world.Roofs) SetView(p.Floor, false);
        _cam.FlyTo(new Vector3(p.X + p.W / 2f, WorldView.Base(p.Floor), p.Z + p.D / 2f), Math.Max(18, Math.Max(p.W, p.D) * 1.6f));
        Inspect(new Vector2I(p.X + p.W / 2, p.Z + p.D / 2));
    }

    void SetView(int floor, bool roofs)
    {
        if (floor != GameState.BasementFloor) floor = Math.Clamp(floor, 0, Catalog.MaxFloors - 1);
        _world.ViewFloor = floor;
        _world.Roofs = roofs && floor == 0;
        _hud?.SetView(_world.ViewFloor, _world.Roofs);
        UpdateGhost();
    }

    /// <summary>The floor one level up or down from the one in view; below the ground floor is the basement if any building has one.</summary>
    int StepFloor(int dir)
    {
        var level = GameState.Level(_world.ViewFloor) + dir;
        if (level < 0) return _state != null && _state.Buildings.Any(b => b.Basement) ? GameState.BasementFloor : 0;
        return Math.Min(level, Catalog.MaxFloors - 1);
    }

    void OnTool(BuildItem item)
    {
        _item = item; _rot = 0; _bpMirror = false; _dragStart = null; _curveA = _curveB = null; _world.ClearGhost();
        if (item.Mode == Mode.Curve) _curveWidth = CurvePath.DefaultWidth[(Surface)item.Arg];
        var inside = item.Mode is Mode.Room or Mode.Door or Mode.Row or Mode.Blueprint ||
            (item.Mode == Mode.Object && Catalog.Objects[(ObjKind)item.Arg].Where is Where.Room or Where.Hall or Where.Building);
        if (inside && _world.Roofs) SetView(_world.ViewFloor, false);
        if (item.Mode is Mode.Surface or Mode.Curve or Mode.Fence or Mode.Building or Mode.Duct && _world.ViewFloor != 0) SetView(0, _world.Roofs);
        // ducts lie underground: the network view shows the ducts, entries and handholes you already have
        if ((item.Mode == Mode.Duct || (item.Mode == Mode.Object && item.Arg == (int)ObjKind.FiberPit)) && _world.Overlay.Mode == OverlayMode.None) SetOverlay(OverlayMode.Network);
    }

    void CyclePriority(int id)
    {
        var b = _state.Buildings.FirstOrDefault(x => x.Id == id);
        if (b != null) b.Priority = b.Priority % 3 + 1;
        var r = _state.Rooms.FirstOrDefault(x => x.Id == id);
        if (r != null) r.Priority = r.Priority % 3 + 1;
        UpdateProjects();
    }

    // ---------------- management drawer (GUI v2) ----------------
    Modal _drawer;

    /// <summary>Test aid (--scroll-probe): scrolls the open drawer down like a player would and logs whether it stays there while the game runs.</summary>
    async System.Threading.Tasks.Task ScrollProbe()
    {
        for (var i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var sc = _drawer == null ? null : FindScroll(_drawer);
        if (sc == null) { GD.Print("PROBE no scroll"); return; }
        var panel = sc.GetParent() as Control;
        while (panel != null && panel is not PanelContainer) panel = panel.GetParent() as Control;
        GD.Print($"PROBE window {GetViewport().GetVisibleRect().Size} drawer min {panel?.GetCombinedMinimumSize()} size {panel?.Size} scroll size {sc.Size} min {sc.GetCombinedMinimumSize()}");
        if (OS.GetCmdlineUserArgs().Contains("--probe-only")) { GetTree().Quit(); return; }
        _speed = 3;
        if (OS.GetCmdlineUserArgs().Contains("--probe-wheel"))
        {
            // the wheel low over the drawer, where the build tray lies underneath it
            var at = new Vector2(panel.GetGlobalRect().Position.X + 500, panel.GetGlobalRect().End.Y - 60) * GetTree().Root.ContentScaleFactor;
            GD.Print($"PROBE tray open {_hud.TrayOpen} wheel at {at}");
            for (var i = 0; i < 6; i++)
            {
                foreach (var pressed in new[] { true, false })
                    Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = pressed, Position = at, GlobalPosition = at, Factor = 1 });
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GD.Print($"PROBE after 6 notches scroll={sc.ScrollVertical}");
            GetTree().Quit();
            return;
        }
        sc.ScrollVertical = 400;
        for (var i = 0; i < 24; i++)
        {
            await ToSignal(GetTree().CreateTimer(0.25), SceneTreeTimer.SignalName.Timeout);
            GD.Print($"PROBE t={i * 0.25:0.00} scroll={sc.ScrollVertical} max={sc.GetVScrollBar().MaxValue}");
        }
        GetTree().Quit();
    }

    static ScrollContainer FindScroll(Node n)
    {
        foreach (var c in n.GetChildren())
        {
            if (c is ScrollContainer s && s.VerticalScrollMode != ScrollContainer.ScrollMode.Disabled) return s;
            if (FindScroll(c) is { } f) return f;
        }
        return null;
    }
    OverlayMode _overlayBeforeDrawer;
    bool _drawerSetOverlay;

    void OpenPower() => OpenPanel(PanelKind.Power, 0);
    /// <summary>The power tree with this switchboard, UPS or PDU selected.</summary>
    void OpenPowerTree(PlacedObject o)
    {
        OpenPanel(PanelKind.Power, PowerPanel.TabTree);
        if (_drawer is PowerPanel pp) pp.Select(o);
    }
    void OpenNetwork() => OpenPanel(PanelKind.Network, 0);
    void OpenCompany(int tab) => OpenPanel(PanelKind.Company, tab);
    void OpenReputation(int tab) => OpenPanel(PanelKind.Reputation, tab);
    void OpenGrowth(int tab) => OpenPanel(PanelKind.Growth, tab);
    void OpenStaff(int tab) => OpenPanel(PanelKind.Staff, tab);

    /// <summary>Opens a screen in the drawer, in the section and tab that show it.</summary>
    void OpenPanel(PanelKind kind, int tab)
    {
        var (sec, t) = Sections.Find(kind, tab);
        // a screen can sit under two tabs of a section only once, so open the exact tab when it exists
        OpenSectionTab(sec, t, tab);
    }

    /// <summary>
    /// Opens tab <paramref name="tabIndex"/> of rail section <paramref name="section"/>. Pressing the rail button of the open section closes the drawer.
    /// </summary>
    void OpenSectionTab(int section, int tabIndex) => OpenSectionTab(section, tabIndex, null);

    void OpenSectionTab(int section, int tabIndex, int? screenTab)
    {
        if (!_playing || section < 0 || section >= Sections.All.Length) return;
        var e = Sections.All[section].Tabs[Math.Clamp(tabIndex, 0, Sections.All[section].Tabs.Length - 1)];
        var want = screenTab ?? e.Tab;
        if (_drawer != null && IsInstanceValid(_drawer) && !_drawer.IsQueuedForDeletion())
        {
            if (_drawer.DrawerSection == section && _drawer.Kind == e.Kind) { _drawer.SelectTab(want); ApplyDrawerOverlay(e.Kind); return; }
            CloseDrawer(keepOverlay: true);
        }
        Modal m = e.Kind switch
        {
            PanelKind.Overview => new OverviewPanel(() => _state, () => _hud?.Goals ?? Array.Empty<(string, bool)>(), () => _hud?.History ?? new List<HudMessage>(), OpenPanel, want) { Fix = FixOutage },
            PanelKind.Company => new CompanyPanel(() => _state, Fail, want),
            PanelKind.Staff => new StaffPanel(() => _state, Fail, want),
            PanelKind.Reputation => new ReputationPanel(() => _state, Fail, want) { ShowFinding = ShowFinding, FixFinding = FixFinding },
            PanelKind.Growth => new GrowthPanel(() => _state.Head, Fail, want) { ConvertSite = ConvertSite, GoToCampus = GoToCampus, NewCampus = OpenNewCampus, Campuses = () => _company, RenameCampus = RenameCampus, ViewCampus = () => _state,
                ShowHall = id => { if (_state.Rooms.FirstOrDefault(r => r.Id == id) is { } hall) { CloseDrawer(); ShowRoom(hall); } } },
            PanelKind.Power => new PowerPanel(() => _state, Fail, want),
            PanelKind.Progress => new ProgressPanel(() => _state.Head, StartPhoto, want) { StartWeekly = OpenWeeklyDialog },
            PanelKind.Hosting => new HostingPanel(() => _state.Head, Fail, want),
            PanelKind.Map => new RegionMapPanel(() => _company, BuyPlot, GoToCampus),
            PanelKind.Building => new BuildingPanel(() => _state, Fail, r => { CloseDrawer(); ShowRoom(r); }, LevelUpHalls),
            _ => new NetworkPanel(() => _state, Fail, want, item => _hud.Pick(item), ShowObject),
        };
        m.Kind = e.Kind;
        m.Dock(Hud.LeftEdge - 2, section, tabIndex, (s, t) => OpenSectionTab(s, t));
        var self = m;
        m.OnClosed = () =>
        {
            if (_drawer != self) return;
            _drawer = null;
            _hud?.SetActiveSection(-1);
            if (_drawerSetOverlay) { SetOverlay(_overlayBeforeDrawer); _drawerSetOverlay = false; }
        };
        _ui.AddChild(m);
        _drawer = m;
        _hud?.SetActiveSection(section);
        ApplyDrawerOverlay(e.Kind);
    }

    /// <summary>A rail button: opens its section, or closes the drawer when that section is already open.</summary>
    void ToggleSection(int section)
    {
        if (_drawer != null && IsInstanceValid(_drawer) && _drawer.DrawerSection == section) { CloseDrawer(); return; }
        OpenSectionTab(section, 0);
    }

    void CloseDrawer(bool keepOverlay = false)
    {
        if (_drawer == null) return;
        var d = _drawer;
        if (keepOverlay) { _drawer = null; d.QueueFree(); _hud?.SetActiveSection(-1); return; }
        d.Close();
        _drawer = null;
    }

    /// <summary>The power and network screens switch on their overlay, and put back the previous one when the drawer closes.</summary>
    void ApplyDrawerOverlay(PanelKind kind)
    {
        var want = kind switch { PanelKind.Power => OverlayMode.Power, PanelKind.Network => OverlayMode.Network, _ => (OverlayMode?)null };
        if (want == null)
        {
            if (_drawerSetOverlay) { SetOverlay(_overlayBeforeDrawer); _drawerSetOverlay = false; }
            return;
        }
        if (!_drawerSetOverlay) { _overlayBeforeDrawer = _world.Overlay.Mode; _drawerSetOverlay = true; }
        SetOverlay(want.Value);
    }

    /// <summary>Bought land: the plot grew, so the world and the people on it are rebuilt and the camera follows the shift.</summary>
    void CheckLand()
    {
        if (_state.LandRevision == _landRev) return;
        _landRev = _state.LandRevision;
        var d = _state.LastLandShift;
        var t = _cam.TargetPoint;
        _sim = new Simulation(_state);
        _world.Build(_state, _sim);
        _cam.Bounds = new Rect2(-30, -30, _state.PlotSize + 60, _state.PlotSize + 60);
        _cam.SetView(_cam.Yaw, _cam.Pitch, _cam.Distance, new Vector3(t.X + d, t.Y, t.Z + d));
    }
    int _landRev;


    bool _bankruptShown;

    /// <summary>Game over: the bank takes the company. Load a savegame or go back to the main menu.</summary>
    void ShowBankrupt()
    {
        if (_bankruptShown) return;
        _bankruptShown = true;
        _speed = 0; _hud.SetSpeed(0);
        var m = new Modal("bankrupt_title", 560);
        m.Body.AddChild(Ui.Text("bankrupt_text", 15, Brand.Ink));
        var h = new HBoxContainer(); h.AddThemeConstantOverride("separation", 8);
        h.AddChild(Ui.Secondary("menu_load", () => { m.Close(); _ui.AddChild(new SaveLoadDialog(false, () => _state, LoadSlot)); }));
        h.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        h.AddChild(Ui.Primary("bankrupt_menu", () => { m.Close(); ShowTitle(); }));
        m.Body.AddChild(h);
        _ui.AddChild(m);
    }


    void SetOverlay(OverlayMode m)
    {
        _world.Overlay.Mode = m;
        _hud?.SetOverlay((int)m);
    }

    void OpenOptions(int tab)
    {
        if (_ui.GetChildren().OfType<OptionsDialog>().Any()) return;
        _ui.AddChild(new OptionsDialog(ApplyDisplay, ApplyOther, SetLanguage, tab));
    }

    void OpenOptions() => OpenOptions(0);

    /// <summary>Window mode, resolution, monitor, V-Sync, frame cap and interface size.</summary>
    void ApplyDisplay() => DisplaySettings.Apply(AppSettings.Instance, GetTree().Root);

    /// <summary>Graphics, visual effects, camera and audio.</summary>
    void ApplyOther()
    {
        var s = AppSettings.Instance;
        _world?.ApplyEffects(s);
        _hud?.SetWorldSwitches(s.DayNight, s.Weather);
        if (_cam != null) _cam.Smooth = s.SmoothCamera;
        AudioMixer.Apply(s);
    }

    void OpenInfo() => _ui.AddChild(new InfoDialog(() => { if (_playing) Autosave(); }));

    /// <summary>The in-game help, on a room or a topic ("redundancy", "power", "cooling", "network").</summary>
    void OpenHelp(RoomType? room = null, string topic = null) => _ui.AddChild(new HelpPanel(room, topic));

    void OpenPause()
    {
        if (!_playing) return;
        var prev = _speed; _speed = 0;
        var m = new PauseMenu(
            save: () => _ui.AddChild(new SaveLoadDialog(true, () => { SyncCamera(); return _state; }, LoadSlot)),
            load: () => _ui.AddChild(new SaveLoadDialog(false, () => _state, LoadSlot)),
            options: OpenOptions,
            info: OpenInfo,
            toMenu: () => { Autosave(); ShowTitle(); },
            quit: () => { Autosave(); GetTree().Quit(); });
        m.OnClosed = () => { _speed = prev; _hud?.SetSpeed(prev); };
        _ui.AddChild(m);
    }

    void ToggleLanguage() => SetLanguage(Loc.Language == "en" ? "nl" : "en");

    void SetLanguage(string lang)
    {
        Loc.SetLanguage(lang);
        _hud?.RefreshLanguage();
        _menu?.Refresh();
        _world.Invalidate();
        if (_state != null && _hud != null) { _hud.UpdateStats(_state); _hud.SetView(_world.ViewFloor, _world.Roofs); UpdateGoals(); }
    }

    void SyncCamera()
    {
        _state.CamYaw = _cam.Yaw; _state.CamPitch = _cam.Pitch; _state.CamDistance = _cam.Distance;
        var t = _cam.TargetPoint; _state.CamTarget = new[] { t.X, t.Y, t.Z };
    }

    void Autosave()
    {
        if (!_playing || _state == null) return;
        SyncCamera();
        SaveSystem.Autosave(_state);
        Profile.Instance.SaveIfChanged();
    }

    async System.Threading.Tasks.Task BackgroundUpdateCheck()
    {
        var r = await UpdateService.CheckAsync(AppSettings.Instance.UpdateChannel);
        if (r.Verdict == UpdateVerdict.NewerAvailable)
        {
            var msg = Loc.T("msg_update_available", r.Release.Version.ToString());
            if (_hud != null) _hud.Notify(msg, Brand.Amber); else GD.Print(msg);
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) Autosave();
        if (what == NotificationApplicationFocusOut) AudioMixer.SetInBackground(true, AppSettings.Instance);
        if (what == NotificationApplicationFocusIn) AudioMixer.SetInBackground(false, AppSettings.Instance);
    }

    // ---------------- loop ----------------
    public override void _Process(double delta)
    {
        if (_cam == null || _state == null) return;
        // a long frame (loading, a hitch) never pushes more than a tenth of a second of game time through at once
        var hours = Math.Min(delta, 0.1) * HoursPerSecond[_playing ? _speed : 1];
        _swSim.Restart();
        if (hours > 0)
        {
            if (_playing) using (Prof.Go("company.Advance")) _company.Advance(hours);
            using (Prof.Go("sim.Tick")) _sim.Tick(hours);
        }
        _swSim.Stop();
        _swWorld.Restart();
        _world.WeatherCenter = _walking ? _fp.Feet : _cam.TargetPoint;
        _world.WeatherRadius = _walking ? 24 : _cam.Distance * 0.75f;
        _world.GameRate = delta > 0 ? hours / Math.Min(delta, 0.1) : 0;
        _world.Sync(delta);
        if (_walking && _walkHint?.GetMeta("badge").AsGodotObject() is Control bh) bh.Visible = _world.CanBadge(_fp.Feet, _fp.Floor);
        using (Prof.Go("main.UpdateInspect")) UpdateInspect(delta);
        _swWorld.Stop();
        _benchSample?.Add(delta, Bench.Ms(_swSim), Bench.Ms(_swWorld));
        using (Prof.Go("main.UpdateSound")) UpdateSound(delta);
        if (!_playing)
        {
            _cam.Yaw += (float)delta * 0.04f; // slow spin behind the title screen
            _cam.SetView(_cam.Yaw, _cam.Pitch, _cam.Distance, _cam.Position);
            _sim.ClearMessages(); _state.ClearNotes(); _company?.Inbox.Clear();
            return;
        }
        if (_sim.Messages.Count > 0 || _state.Notes.Count > 0) ShowNotes();
        _sim.ClearMessages(); _state.ClearNotes();
        // notes from the campuses that are not in view (and from the HQ on behalf of this one)
        _company.CollectAll();
        if (_company.Inbox.Count > 0) ShowCampusNotes();
        if (_state.Head.Bankrupt) ShowBankrupt();
        using (Prof.Go("main.FollowDrag")) FollowDrag(delta);
        using (Prof.Go("main.CheckLand")) CheckLand();
        // the status bar formats a dozen numbers and counts all devices: ten times a second is plenty
        _hudTimer -= delta;
        if (_hudTimer <= 0) { _hudTimer = 0.1; using (Prof.Go("main.HudStats")) _hud.UpdateStats(_state); }
        _goalTimer -= delta;
        if (_goalTimer <= 0)
        {
            using var gt = Prof.Go("main.SecondTimer"); _goalTimer = 1;
            using (Prof.Go("sec.weather")) _hud.SetWeather(_world.Now, AppSettings.Instance.Weather, _state);
            using (Prof.Go("sec.goals")) UpdateGoals();
            using (Prof.Go("sec.projects")) UpdateProjects();
            using (Prof.Go("sec.outages")) CheckOutages();
            using (Prof.Go("sec.weekly")) WeeklyRecord(false);
            using (Prof.Go("sec.inspect")) RefreshInspect();
            _coach?.Refresh(); _planBar?.Refresh();
            using (Prof.Go("sec.campuses")) RefreshCampuses();
        }
        _autosaveTimer += delta;
        if (_autosaveTimer > AppSettings.Instance.AutosaveMinutes * 60) { _autosaveTimer = 0; Autosave(); _hud.Notify(Loc.T("msg_autosaved"), Brand.Ok); }
    }

    /// <summary>Turns this frame's notes from the simulation and the state into toasts (only called when there are any).</summary>
    void ShowNotes()
    {
        var notes = _sim.Messages.Select((m, i) => (m.key, m.arg, at: _sim.Places.TryGetValue(i, out var p) ? p : (NotePlace?)null))
            .Concat(_state.Notes.Select((m, i) => (m.key, m.arg, at: _state.NotePlaces.TryGetValue(i, out var p) ? p : (NotePlace?)null)));
        foreach (var (key, arg, at) in notes)
        {
            ProgressNote(key, arg);
            // hosting phase D: a note with a dry, funny version uses it while funny texts are on
            var shown = AppSettings.Instance.FunnyTexts && Loc.Has(key + "_fun") ? key + "_fun" : key;
            // a single count of 1 picks the singular text where there is one ("a new customer request")
            var text = arg != null && arg.Contains('¦') ? Loc.T(shown, arg.Split('¦').Select(ArgText).ToArray<object>())
                : arg == "1" ? Loc.N(shown, 1, ArgText(arg)) : Loc.T(shown, ArgText(arg));
            Action go = at is { } place ? () => ShowPlace(place) : null;
            // a grid failure jumps to the generators
            if (key is "msg_ev_outage_gen" or "msg_ev_outage_dark") go = ShowGenerators;
            _hud.Notify(text, NoteStyle.Color(key), go, key);
        }
    }

    /// <summary>
    /// Server noise grows as the camera zooms in on live racks that are in view. Counting racks and looking up the
    /// area under the camera walks every device, building and room, so that part runs ten times a second;
    /// the levels and rain follow the camera every frame.
    /// </summary>
    void UpdateSound(double delta)
    {
        var t = _walking ? _fp.Feet : _cam.TargetPoint;
        var reach = _walking ? 9 : 14;
        var floor = _walking ? _fp.Floor : _world.Roofs ? -1 : _world.ViewFloor;
        _soundTimer -= delta;
        var slow = _soundTimer <= 0;
        if (slow)
        {
            using var cnt = Prof.Go("snd.count");
            _soundTimer = 0.1;
            // through the cell index around the camera instead of over every device on the site
            var n = 0;
            int x0 = (int)Math.Floor(t.X - reach) + 1, x1 = (int)Math.Ceiling(t.X + reach) - 1;
            int z0 = (int)Math.Floor(t.Z - reach) + 1, z1 = (int)Math.Ceiling(t.Z + reach) - 1;
            foreach (var f in floor < 0 ? GameState.FloorIds : new[] { floor })
                for (var z = z0; z <= z1; z++)
                    for (var x = x0; x <= x1; x++)
                        if (Math.Abs(x - t.X) < reach && Math.Abs(z - t.Z) < reach && _state.ObjectAt(x, z, f) is { Kind: ObjKind.Rack, Status: ObjStatus.Live } o && o.X == x && o.Z == z) n++;
            _nearRacks = n;
        }
        var near = _nearRacks;
        var zoom = _walking ? 1 : Mathf.Clamp((60 - _cam.Distance) / 45f, 0, 1);
        var open = _walking ? (_world.Indoor ? 1f : 0.3f) : _world.Roofs ? 0.35f : 1f;
        _sound.Level = _playing ? Mathf.Clamp(near / (_walking ? 24f : 40f), 0, 1) * zoom * open : 0;
        // rain is loud outside, a soft drum on the roof inside; thunder follows a lightning flash
        var w = _world.Now;
        var wet = WeatherFxOn && w.Kind is WeatherKind.Rain or WeatherKind.Storm ? (float)(0.45 + 0.55 * w.Intensity) : 0f;
        _sound.Rain = (_playing || _walking ? wet : wet * 0.4f) * (_world.Indoor ? 0.25f : _walking ? 0.9f : Mathf.Clamp(1.1f - _cam.Distance / 140f, 0.35f, 1f));
        if (_world.Flashed) _sound.Thunder(_world.Indoor ? 0.5f : 1f);
        if (slow) using (Prof.Go("snd.area")) AreaSound(t, floor, zoom);
    }

    static readonly HashSet<RoomType> OfficeRooms = new() { RoomType.Office, RoomType.Executive, RoomType.Meeting, RoomType.Canteen, RoomType.Lounge, RoomType.Reception, RoomType.Noc, RoomType.Soc, RoomType.Lab, RoomType.Security, RoomType.SupportFloor, RoomType.Gallery };

    /// <summary>Step 11 round 3: what the area under the camera sounds like, and the music mood that goes with it.</summary>
    void AreaSound(Vector3 t, int floor, float zoom)
    {
        var hour = _state.Date.Hour + _state.Date.Minute / 60f;
        var day = Mathf.Clamp(Mathf.Min((hour - 5.5f) / 1.5f, (21f - hour) / 1.5f), 0, 1);
        _sound.Daylight = day;
        if (!_playing && !_walking) { _sound.Outdoor = 0.5f; _sound.Office = 0; _sound.Site = 0; _music.Mood = MusicMood.Campus; return; }
        var (x, z) = ((int)Math.Floor(t.X), (int)Math.Floor(t.Z));
        var b = _state.BuildingAt(x, z);
        var inside = _walking ? _world.Indoor : b != null && b.Stage == Stage.Done && !_world.Roofs;
        var room = inside ? _state.RoomAt(x, z, Math.Max(0, floor)) : null;
        var office = room != null && OfficeRooms.Contains(room.Type);
        var hall = room?.Type == RoomType.DataHall;
        // building sites nearby: the closer, the louder
        var site = 0f;
        foreach (var sb in _state.Buildings.Where(sb => sb.Stage != Stage.Done && !_state.IsPlanned(sb)))
        {
            var dx = Math.Max(0, Math.Max(sb.X - t.X, t.X - (sb.X + sb.W))); var dz = Math.Max(0, Math.Max(sb.Z - t.Z, t.Z - (sb.Z + sb.D)));
            site = Math.Max(site, Mathf.Clamp(1 - (float)Math.Sqrt(dx * dx + dz * dz) / 25f, 0, 1));
        }
        if (_state.Rooms.Any(r => r.Walled && r.Stage != Stage.Done && !_state.IsPlanned(r) && Math.Abs(r.X + r.W / 2f - t.X) < 12 && Math.Abs(r.Z + r.D / 2f - t.Z) < 12)) site = Math.Max(site, 0.5f);
        var near = _walking ? 1 : 0.35f + 0.65f * zoom;
        _sound.Outdoor = (inside ? 0.08f : 1f) * near;
        _sound.Office = office ? near : 0;
        _sound.Site = site * (inside ? 0.3f : 1f) * near;
        // power rooms: mains hum (loudest by the transformers), fans and inverter whine in UPS rooms
        var power = room != null && World.WorldView.IsPowerRoom(room.Type);
        _sound.Electrical = power ? (room.Type == RoomType.Transformer ? 1f : 0.6f) * near : 0;
        _sound.Inverter = room?.Type == RoomType.UpsRoom ? near : 0;
        // running diesel generators: a deep rumble that carries far outdoors; a fresh start cranks first
        var gen = 0f; var gens = 0; var fresh = false;
        foreach (var (p, secs) in _world.RunningGensets())
        {
            if (secs < 0) continue;
            gens++;
            if (secs < 1.5f) fresh = true;
            gen = Math.Max(gen, Mathf.Clamp(1 - new Vector2(p.X - t.X, p.Z - t.Z).Length() / 70f, 0, 1));
        }
        gen *= (0.75f + 0.25f * Math.Min(gens, 4) / 4f) * (inside ? 0.3f : 1f) * near;
        if (fresh && gen > 0.02f) _sound.StartGenset();
        _sound.Genset = gen;
        _music.Mood = hall ? MusicMood.Hall : office ? MusicMood.Office : site > 0.55f ? MusicMood.Building : day < 0.3f ? MusicMood.Night : MusicMood.Campus;
    }

    static bool WeatherFxOn => AppSettings.Instance.Weather;

    // ---------------- first-person walking ----------------
    /// <summary>Walk around in first person (look and listen only). F or the walker button starts it; Esc or F ends it.</summary>
    void StartWalk()
    {
        if (!_playing || _walking || _state == null) return;
        _walking = true;
        _state.Unlock(Achievements.Walk);
        _beforeWalk = (_world.ViewFloor, _world.Roofs, _world.GridVisible);
        if (_item.Mode != Mode.Select) _hud.Pick(BuildItem.Select);
        _world.ClearGhost();
        _world.GridVisible = false;
        _inspectCell = null; _inspectDoor = -1;
        _fp.Bounds = _cam.Bounds;
        var floor = _world.Roofs ? 0 : _world.ViewFloor;
        _fp.Begin(_state, _sim.Nav, _cam.TargetPoint, floor, _cam.Yaw);
        _world.Walker = _fp;
        _cam.InputEnabled = false;
        _hud.Visible = false;
        _walkHint = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _walkHint.AnchorLeft = _walkHint.AnchorRight = 0.5f; _walkHint.AnchorTop = _walkHint.AnchorBottom = 1;
        _walkHint.OffsetTop = _walkHint.OffsetBottom = -24;
        _walkHint.GrowHorizontal = Control.GrowDirection.Both; _walkHint.GrowVertical = Control.GrowDirection.Begin;
        var hint = Ui.Text(Loc.T("walk_hint"), 15); hint.AutoTranslateMode = Control.AutoTranslateModeEnum.Disabled; hint.AutowrapMode = TextServer.AutowrapMode.Off;
        _walkHint.AddChild(Ui.Pad(hint, 14, 6, 14, 6));
        _ui.AddChild(_walkHint);
        var dot = new ColorRect { Color = new Color(1, 1, 1, 0.55f), CustomMinimumSize = new Vector2(4, 4), MouseFilter = Control.MouseFilterEnum.Ignore, Name = "Dot" };
        dot.AnchorLeft = dot.AnchorRight = dot.AnchorTop = dot.AnchorBottom = 0.5f;
        dot.OffsetLeft = dot.OffsetTop = -2; dot.OffsetRight = dot.OffsetBottom = 2;
        _walkHint.SetMeta("dot", dot);
        _ui.AddChild(dot);
        // "E  badge in" under the crosshair when standing at a closed door with a badge reader
        var badge = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, Name = "BadgeHint" };
        badge.AnchorLeft = badge.AnchorRight = badge.AnchorTop = badge.AnchorBottom = 0.5f;
        badge.OffsetTop = badge.OffsetBottom = 48;
        badge.GrowHorizontal = Control.GrowDirection.Both;
        var bt = Ui.Text(Loc.T("walk_badge"), 16, Brand.Ok); bt.AutoTranslateMode = Control.AutoTranslateModeEnum.Disabled; bt.AutowrapMode = TextServer.AutowrapMode.Off;
        badge.AddChild(Ui.Pad(bt, 12, 5, 12, 5));
        _walkHint.SetMeta("badge", badge);
        _ui.AddChild(badge);
        InspectStart();
        WalkView();
    }

    /// <summary>Inside a building the walker sees full walls and a ceiling on their floor; outside the roofs are on.</summary>
    void WalkView()
    {
        if (!_walking) return;
        var inside = _fp.Inside != null || _fp.Floor != 0;
        _world.Indoor = inside;
        _world.Walking = true;
        _world.FullWalls = inside;
        if (inside)
        {
            if (_world.Roofs) _world.Roofs = false;
            if (_world.ViewFloor != _fp.Floor) _world.ViewFloor = _fp.Floor;
        }
        else
        {
            if (!_world.Roofs) _world.Roofs = true;
            if (_world.ViewFloor != 0) _world.ViewFloor = 0;
        }
    }

    // ---------------- step 11: photo mode, achievements and medals ----------------
    /// <summary>Photo mode: hides the interface, stops the clock and shows the photo bar.</summary>
    void StartPhoto()
    {
        if (!_playing || _photo != null || _state == null) return;
        StopWalk();
        CloseDrawer();
        if (_item.Mode != Mode.Select) _hud.Pick(BuildItem.Select);
        _world.ClearGhost(); _inspectCell = null; _inspectDoor = -1;
        _speedBeforePhoto = _speed; _speed = 0; _hud.SetSpeed(0);
        _gridBeforePhoto = _world.GridVisible; _world.GridVisible = false;
        _hud.Visible = false;
        var env = _world.GetChildren().OfType<WorldEnvironment>().FirstOrDefault()?.Environment;
        _photo = new PhotoMode(_cam, () => _state, env)
        {
            Exit = StopPhoto,
            Saved = _ => _state?.Unlock(Achievements.Photo),
        };
        _ui.AddChild(_photo);
    }

    void StopPhoto()
    {
        if (_photo == null) return;
        _photo.Restore();
        _photo.QueueFree(); _photo = null;
        if (_hud != null) { _hud.Visible = true; _speed = _speedBeforePhoto; _hud.SetSpeed(_speed); }
        _world.GridVisible = _gridBeforePhoto;
    }

    /// <summary>Achievements and medals also go into the profile that spans all savegames.</summary>
    void ProgressNote(string key, string arg)
    {
        if (_state == null || arg == null) return;
        if (key == "msg_achievement" && arg.StartsWith("ach_")) Profile.Instance.Earn(arg[4..], _state.Date.ToString("yyyy-MM-dd"));
        if (key is "msg_medal" or "msg_wk_over" && _state.Head.Weekly != null) { WeeklyRecord(true); return; }
        if (key is "msg_medal" or "msg_scenario_won" or "msg_scenario_over" && _state.ScenarioId != null) Profile.Instance.Medal(_state.ScenarioId, _state.ScenarioMedal);
    }

    void StopWalk()
    {
        if (!_walking) return;
        _walking = false;
        InspectStop();
        _fp.End();
        _world.Walker = null;
        _world.Indoor = false;
        _world.Walking = false;
        _world.FullWalls = false;
        var p = _fp.Feet;
        _cam.SetView(_fp.Yaw, 0.85f, 24, new Vector3(p.X, 0, p.Z));
        _cam.InputEnabled = true;
        var inside = _fp.Floor != 0 || _fp.Inside != null;
        SetView(inside ? _fp.Floor : _beforeWalk.floor, !inside && _beforeWalk.roofs);
        _world.GridVisible = _beforeWalk.grid;
        _hud.Visible = true;
        if (_walkHint != null)
        {
            if (_walkHint.GetMeta("dot").AsGodotObject() is Node d) d.QueueFree();
            if (_walkHint.GetMeta("badge").AsGodotObject() is Node bh) bh.QueueFree();
            _walkHint.QueueFree(); _walkHint = null;
        }
    }

    /// <summary>Message arguments are keys, plain names, or "@key|arg" for translated customer names.</summary>
    public static string ArgText(string arg)
    {
        if (arg == null) return "";
        if (arg.StartsWith('@')) { var p = arg[1..].Split('|'); return Loc.T(p[0], p.Length > 1 ? p[1] : ""); }
        return Loc.T(arg);
    }

    // the checklist is looked at once a second; most of its answers only move when the state changes
    int _goalRev = -1, _goalLayout = -1, _goalHour = -1;
    GameState _goalState;
    bool _gDriveway, _gYard, _gDock;
    (string, bool)[] _goalFlags;

    void UpdateGoals()
    {
        if (_hud == null) return;
        var s = _state;
        if (_goalState != s || _goalLayout != s.LayoutRevision)
        {
            // driveway, yard and dock search the site: only when the layout changed
            _gDriveway = _sim.Entries().Count > 0;
            _gYard = _sim.YardCells().Any();
            _gDock = _sim.Docks().Count > 0;
            _goalLayout = s.LayoutRevision;
        }
        // deals and hires do not always touch the state: look again at least every game hour
        if (_goalState != s || _goalRev != s.Revision || _goalHour != (int)s.Hours || _goalFlags == null)
        {
            bool live = false, switchgear = false, ups = false, battery = false, pdu = false, cooling = false;
            var gens = 0;
            foreach (var o in s.Objects)
            {
                var on = o.Status == ObjStatus.Live;
                if (o.Kind == ObjKind.Rack) live |= on;
                else if (o.Kind == ObjKind.Switchgear) switchgear |= on;
                else if (o.Kind == ObjKind.Ups) ups |= on;
                else if (o.Kind == ObjKind.Battery) battery |= on;
                else if (o.Kind == ObjKind.Generator) gens++;
                if (on && Catalog.IsPdu(o.Kind)) pdu = true;
                if (o.Def.RejectKw > 0) cooling = true;
            }
            _goalFlags = new[]
            {
                ("goal_building", s.Buildings.Any(b => b.Kind == BuildingKind.Datacenter && b.Stage == Stage.Done)),
                ("goal_hall", s.Rooms.Any(r => r.Type == RoomType.DataHall && r.Stage == Stage.Done)),
                ("goal_rack", live),
                ("goal_office", s.Offices > 0),
                ("goal_ceo", s.Has(Exec.Ceo)),
                ("goal_sales", s.Has(Exec.Sales)),
                ("goal_contract", s.Deals.Any(d => d.State == DealState.Active && !d.Legacy)),
                ("goal_switchgear", switchgear),
                ("goal_ups", ups && battery),
                ("goal_pdu", pdu || s.Rooms.Any(r => r.Busbar)),
                ("goal_cooling", cooling),
                ("goal_generators", gens >= 2),
            };
            _goalRev = s.Revision; _goalHour = (int)s.Hours;
        }
        _goalState = s;
        bool G(string key) => _goalFlags.First(g => g.Item1 == key).Item2;
        _hud.UpdateGoals(new[]
        {
            ("goal_driveway", _gDriveway),
            ("goal_yard", _gYard),
            ("goal_building", G("goal_building")),
            ("goal_hall", G("goal_hall")),
            ("goal_dock", _gDock),
            ("goal_rack", G("goal_rack")),
            ("goal_office", G("goal_office")),
            ("goal_ceo", G("goal_ceo")),
            ("goal_sales", G("goal_sales")),
            ("goal_contract", G("goal_contract")),
            ("goal_switchgear", G("goal_switchgear")),
            ("goal_ups", G("goal_ups")),
            ("goal_pdu", G("goal_pdu")),
            ("goal_cooling", G("goal_cooling")),
            ("goal_generators", G("goal_generators")),
            ("goal_fiber", s.Net.Entries.Any(e => e.Connected) && Sim.Network.MmrReady(s)),
            ("goal_carrier", s.Net.Carriers.Count(x => x.Up && !x.Def.Ix) >= 2),
            ("goal_network", s.Net.OnlineRacks > 0),
        });
    }

    void UpdateProjects()
    {
        if (_hud == null) return;
        var list = new List<(int, string, double, int, bool)>();
        foreach (var b in _state.Buildings.Where(b => b.Stage != Stage.Done && !_state.IsPlanned(b)))
            list.Add((b.Id, Catalog.Buildings[b.Kind].NameKey, GameState.Progress(b), b.Priority, false));
        foreach (var r in _state.Rooms.Where(r => r.Stage != Stage.Done && !_state.IsPlanned(r)))
            list.Add((r.Id, Catalog.Rooms[r.Type].NameKey, GameState.StageProgress(r), r.Priority, _state.BuildingOf(r)?.Stage != Stage.Done));
        _hud.UpdateProjects(list.OrderByDescending(p => p.Item4).ThenBy(p => p.Item1).ToList());
    }

    // ---------------- building input ----------------
    float PickHeight => _world.ViewFloor == 0 ? 0.15f : WorldView.Base(_world.ViewFloor);

    Vector2? PointAt(Vector2 screen)
    {
        var p = _cam.GroundAt(screen, PickHeight);
        return p == null ? null : new Vector2(p.Value.X, p.Value.Z);
    }

    /// <summary>Points the build tool at the ground under a screen position (mouse moves, and camera moves during a drag).</summary>
    void HoverAt(Vector2 screen)
    {
        var p = WallTool ? WallPoint(screen) : PointAt(screen);
        if (p == null) return;
        var cell = RoofItem ? RoofCell(screen) ?? CellOf(p.Value) : CellOf(p.Value);
        var doorMoved = _item.Mode == Mode.Door && SnappedDoor(p.Value) is var a && SnappedDoor(_hoverPoint) is var b && (a.X != b.X || a.Z != b.Z || a.Dir != b.Dir);
        _hoverPoint = p.Value;
        if (_item.Mode is Mode.Curve or Mode.Wall) { _hoverCell = cell; UpdateGhost(); }
        else if (cell != _hoverCell || doorMoved) { _hoverCell = cell; UpdateGhost(); }
    }

    bool DragActive => _dragStart != null || _wallStart != null;

    /// <summary>Edge band (HUD units) at the border of the open world area that pans the camera while a drag is held.</summary>
    public const float EdgeBand = 40f;

    /// <summary>
    /// Edge pan direction for a mouse position: -1..1 per axis (screen right/down), stronger closer to and past the
    /// edge of <paramref name="area"/>, zero further inside. Over the HUD (outside the area) it keeps pulling.
    /// </summary>
    public static Vector2 EdgePan(Vector2 mouse, Rect2 area, float band)
    {
        float Push(float inset) => Mathf.Clamp(1 - inset / band, 0, 1);
        var l = Push(mouse.X - area.Position.X); var r = Push(area.End.X - mouse.X);
        var t = Push(mouse.Y - area.Position.Y); var b = Push(area.End.Y - mouse.Y);
        return new Vector2(r - l, b - t);
    }

    Transform3D _dragCamWas;

    /// <summary>
    /// While a build drag is held the camera keeps moving: WASD, the wheel and the edges of the world area
    /// pan/zoom, and the drag start stays put on the ground (it is a world cell), so the far corner follows the
    /// mouse over the moved view.
    /// </summary>
    void FollowDrag(double delta)
    {
        if (!DragActive || _walking || _photo != null || !_cam.InputEnabled) return;
        if (DisplayServer.WindowIsFocused() && Input.IsMouseButtonPressed(MouseButton.Left))
        {
            var dir = EdgePan(_hud.GetLocalMousePosition(), _hud.WorldArea(), EdgeBand);
            if (dir != Vector2.Zero) _cam.Nudge(dir, (float)delta);
        }
        var now = _cam.Camera.GlobalTransform;
        if (!now.IsEqualApprox(_dragCamWas)) { _dragCamWas = now; HoverAt(GetViewport().GetMousePosition()); }
    }

    static Vector2I CellOf(Vector2 p) => new(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y));

    /// <summary>Alt+Enter and F11 switch between windowed and fullscreen, on any screen.</summary>
    public override void _Input(InputEvent e)
    {
        if (_ui == null) return;
        // a drag that ends with the mouse over the HUD (edge panning pulls it there) still ends the drag
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } && DragActive && _playing && !_walking && _photo == null
            && GetViewport().GuiGetHoveredControl() != null)
        {
            _UnhandledInput(e);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (e is InputEventKey { Pressed: true, Echo: false } k && (k.Keycode == Key.F11 || (k.Keycode == Key.Enter && k.AltPressed)))
        {
            DisplaySettings.ToggleFullscreen(AppSettings.Instance, GetTree().Root);
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!_playing || _state == null || _walking || _photo != null) return;
        if (e.IsActionPressed("ui_cancel"))
        {
            if (_curveA != null) { _curveA = _curveB = null; UpdateGhost(); }
            else if (_dragStart != null) { _dragStart = null; UpdateGhost(); }
            else if (_wallStart != null) { _wallStart = null; UpdateGhost(); }
            else if (_item.Mode != Mode.Select) _hud.Pick(BuildItem.Select);
            else OpenPause();
            GetViewport().SetInputAsHandled(); return;
        }
        if (e is InputEventKey { Pressed: true, Echo: false } k)
        {
            if (k.Keycode == Key.R) { _rot = (_rot + 1) % 4; UpdateGhost(); }
            if (k.Keycode == Key.M && _item.Mode == Mode.Blueprint) { _bpMirror = !_bpMirror; UpdateGhost(); }
            // multi-site M2: M opens (or closes) the region map
            else if (k.Keycode == Key.M && !(k.CtrlPressed || k.MetaPressed)) { ToggleMap(); GetViewport().SetInputAsHandled(); return; }
            if (k.Keycode == Key.F) { StartWalk(); GetViewport().SetInputAsHandled(); return; }
            if (k.Keycode == Key.F9) { StartPhoto(); GetViewport().SetInputAsHandled(); return; }
            if (_item.Mode == Mode.Curve && k.Keycode is Key.Bracketleft or Key.Bracketright)
            {
                _curveWidth = Math.Clamp(_curveWidth + (k.Keycode == Key.Bracketright ? 1 : -1), CurvePath.MinWidth, CurvePath.MaxWidth);
                UpdateGhost();
            }
            if (k.Keycode == Key.Space) { var s = _speed == 0 ? 1 : 0; _speed = s; _hud.SetSpeed(s); }
            // multi-site: Ctrl+1..9 shows campus 1..9 (Ctrl+1 = HQ)
            if ((k.CtrlPressed || k.MetaPressed) && k.Keycode is >= Key.Key1 and <= Key.Key9)
            {
                SwitchCampus((int)(k.Keycode - Key.Key1));
                GetViewport().SetInputAsHandled(); return;
            }
            if (k.Keycode is Key.Key1 or Key.Key2 or Key.Key3 or Key.Key4) { _speed = (int)(k.Keycode - Key.Key0); _hud.SetSpeed(_speed); }
            // Cmd on a Mac works like Ctrl
            var ctrl = k.CtrlPressed || k.MetaPressed;
            if (k.Keycode == Key.S && ctrl) { Autosave(); _hud.Notify(Loc.T("msg_autosaved"), Brand.Ok); }
            if (ctrl && (k.Keycode == Key.Y || (k.Keycode == Key.Z && k.ShiftPressed))) { DoRedo(); GetViewport().SetInputAsHandled(); return; }
            if (ctrl && k.Keycode == Key.Z) { DoUndo(); GetViewport().SetInputAsHandled(); return; }
            var sec = Sections.ForKey(k.Keycode);
            if (sec >= 0) { ToggleSection(sec); GetViewport().SetInputAsHandled(); return; }
            if (k.Keycode == Key.Pageup) SetView(StepFloor(1), false);
            if (k.Keycode == Key.Pagedown) SetView(StepFloor(-1), _world.Roofs);
            if (k.Keycode == Key.T) SetView(_world.ViewFloor, !_world.Roofs);
            if (k.Keycode == Key.B && !k.CtrlPressed) TogglePlan();
            if (k.Keycode == Key.P) SetOverlay(_world.Overlay.Mode == OverlayMode.Power ? OverlayMode.None : OverlayMode.Power);
            if (k.Keycode == Key.H) SetOverlay(_world.Overlay.Mode == OverlayMode.Cooling ? OverlayMode.None : OverlayMode.Cooling);
            if (k.Keycode == Key.N) SetOverlay(_world.Overlay.Mode == OverlayMode.Network ? OverlayMode.None : OverlayMode.Network);
        }
        if (e is InputEventMouseMotion mm) HoverAt(mm.Position);
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
        {
            var p = WallTool ? WallPoint(mb.Position) : PointAt(mb.Position);
            if (p == null) return;
            var c = CellOf(p.Value);
            if (mb.Pressed)
            {
                // a click in the world takes the keyboard back from any field in the build bar
                GetViewport().GuiReleaseFocus();
                switch (_item.Mode)
                {
                    case Mode.Select:
                        var roof = _world.Roofs ? RoofCell(mb.Position) : null;
                        if (roof == null && !_world.Roofs && DoorNear(p.Value) is { } near) InspectDoor(near);
                        else Inspect(roof ?? c, roof != null);
                        break;
                    case Mode.Object: PlaceObject(RoofItem ? RoofCell(mb.Position) ?? c : c); break;
                    case Mode.Door: PlaceDoor(SnappedDoor(p.Value)); break;
                    case Mode.Curve: CurveClick(Snap(p.Value)); break;
                    case Mode.Wall: _wallStart = Corner(p.Value); break;
                    case Mode.Blueprint: _hoverCell = c; PlaceHeldBlueprint(); break;
                    default: _dragStart = c; break;
                }
                UpdateGhost();
            }
            else if (_wallStart != null)
            {
                var end = Corner(p.Value);
                PlaceWall(_wallStart.Value, end, p.Value);
                _wallStart = null; UpdateGhost();
            }
            else if (_dragStart != null)
            {
                var r = RectOf(_dragStart.Value, c);
                ApplyDrag(_dragStart.Value, c, r);
                _dragStart = null; UpdateGhost();
            }
        }
    }

    static Rect2I RectOf(Vector2I a, Vector2I b)
    {
        var x0 = Math.Min(a.X, b.X); var z0 = Math.Min(a.Y, b.Y);
        return new Rect2I(x0, z0, Math.Abs(a.X - b.X) + 1, Math.Abs(a.Y - b.Y) + 1);
    }

    /// <summary>The wall edge closest to the mouse, as a door of the chosen type centred on the cursor.</summary>
    Door DoorAt(Vector2 p)
    {
        var type = _item.Mode == Mode.Door ? (DoorType)_item.Arg : DoorType.Single;
        var w = Catalog.Doors[type].Width;
        int cx = Mathf.FloorToInt(p.X), cz = Mathf.FloorToInt(p.Y);
        float fx = p.X - cx, fz = p.Y - cz;
        var d = new[] { fx, 1 - fx, fz, 1 - fz };
        var i = Array.IndexOf(d, d.Min());
        return i switch
        {
            0 => new Door { Type = type, Dir = 0, X = cx, Z = cz - (w - 1) / 2, Floor = _world.ViewFloor },
            1 => new Door { Type = type, Dir = 0, X = cx + 1, Z = cz - (w - 1) / 2, Floor = _world.ViewFloor },
            2 => new Door { Type = type, Dir = 1, X = cx - (w - 1) / 2, Z = cz, Floor = _world.ViewFloor },
            _ => new Door { Type = type, Dir = 1, X = cx - (w - 1) / 2, Z = cz + 1, Floor = _world.ViewFloor },
        };
    }

    string Dim(Rect2I r) => $"{r.Size.X} × {r.Size.Y} m";

    /// <summary>The wall and door tools aim at walls, which are drawn up to 1.5 m tall in the build view.</summary>
    bool WallTool => _item.Mode is Mode.Wall or Mode.Door;

    /// <summary>Wall edges (facades, walled rooms, free walls) of the floor in view, kept until the layout changes.</summary>
    HashSet<(int x, int z, int dir)> ViewWalls()
    {
        var key = (_state.LayoutRevision, _world.ViewFloor, _state.Walls.Count, _state.Rooms.Count, _state.Doors.Count);
        if (_viewWalls == null || !_viewWallsKey.Equals(key)) { _viewWalls = _state.WallEdges(_world.ViewFloor, false).ToHashSet(); _viewWallsKey = key; }
        return _viewWalls;
    }
    HashSet<(int x, int z, int dir)> _viewWalls;
    (int, int, int, int, int) _viewWallsKey;

    /// <summary>
    /// The floor point the wall and door tools work with: where the mouse ray first touches a wall (between the wall top and
    /// the floor), else the floor point under the cursor. Pointing at the top of a wall no longer lands a metre behind it.
    /// </summary>
    Vector2? WallPoint(Vector2 screen)
    {
        var ground = PointAt(screen);
        if (ground == null || _state == null) return ground;
        var h = WorldView.Base(_world.ViewFloor) + WorldView.CutH;
        var top = _cam.GroundAt(screen, h);
        if (top == null) return ground;
        var hit = WallSnap.OnWall(ViewWalls(), (top.Value.X, top.Value.Z), (ground.Value.X, ground.Value.Y));
        return hit is { } w ? new Vector2(w.at.x, w.at.z) : ground;
    }

    /// <summary>The grid corner a wall starts or ends at: the nearest one, or a corner on an existing wall close by.</summary>
    Vector2I Corner(Vector2 p)
    {
        var (x, z) = WallSnap.SnapCorner(ViewWalls(), p.X, p.Y);
        return new Vector2I(x, z);
    }

    /// <summary>The wall being dragged, stretched by a metre at an end that stops just short of another wall.</summary>
    (Vector2I a, Vector2I b) JoinedWall(Vector2I a, Vector2I b)
    {
        var (ja, jb) = WallSnap.Join(ViewWalls(), (a.X, a.Y), (b.X, b.Y));
        return (new Vector2I(ja.x, ja.z), new Vector2I(jb.x, jb.z));
    }

    /// <summary>The edges of the wall being dragged, or the one edge under the mouse before the drag starts.</summary>
    List<(int x, int z, int dir)> WallDrag()
    {
        if (_wallStart is { } s) return DragEdges(s, Corner(_hoverPoint));
        var d = DoorAt(_hoverPoint);
        return new List<(int x, int z, int dir)> { (d.X, d.Z, d.Dir) };
    }

    /// <summary>
    /// The door the door tool shows and places: slid onto the nearest stretch of wall within reach where it fits (or onto
    /// a door it can replace), so it turns green without hunting for the exact edge. Without such a spot: the edge under
    /// the cursor, shown red.
    /// </summary>
    Door SnappedDoor(Vector2 p)
    {
        return SnapOnly(p) ?? DoorAt(p);
    }

    Door SnapOnly(Vector2 p)
    {
        var raw = DoorAt(p);
        var walls = ViewWalls();
        var doorEdges = _state.Doors.Where(o => o.Floor == raw.Floor).SelectMany(o => o.Edges()).ToHashSet();
        var w = Catalog.Doors[raw.Type].Width;
        bool Good(Door d)
        {
            if (WallSnap.Fits(d, walls, doorEdges)) return _state.CanDoor(d) is null or "msg_no_money" or "msg_needs_research";
            return SwapTarget(d) != null;
        }
        return WallSnap.SnapDoor(raw.Type, w, raw.Floor, p.X, p.Y, Good);
    }

    /// <summary>
    /// The new wall edges of a drag from corner a to corner b: the sides of a box when the drag is at least
    /// <see cref="GameState.BoxFrom"/> metres both ways (like the fence tool), else a straight wall joined to the walls it
    /// stops just short of. Edges that already have a wall (or the facade) are left out.
    /// </summary>
    List<(int x, int z, int dir)> DragEdges(Vector2I a, Vector2I b)
    {
        var walls = ViewWalls();
        List<(int x, int z, int dir)> edges;
        if (GameState.WallBox(a.X, a.Y, b.X, b.Y) != null) edges = GameState.WallDragEdges(a.X, a.Y, b.X, b.Y);
        else { var (ja, jb) = JoinedWall(a, b); edges = GameState.WallLine(ja.X, ja.Y, jb.X, jb.Y); }
        return edges.Where(e => !walls.Contains(e)).ToList();
    }

    void PlaceWall(Vector2I a, Vector2I b, Vector2 mouse)
    {
        var glass = _item.Arg == 1;
        var line = DragEdges(a, b);
        if (line.Count == 0) return;
        var floor = _world.ViewFloor;
        _state.Planning = _planMode;
        var why = _state.CanWalls(floor, line, out _, glass);
        _state.Planning = false;
        if (why != null) { if (why != "msg_nothing_changed") Fail(why); return; }
        var before = UndoHistory.Take(_state);
        PlanBegin(true);
        _state.AddWallEdges(floor, line, glass);
        // a room the walls close in gets its door straight away, on the corridor side (playtest 2026-12-05)
        var doors = _state.AutoDoors(floor, GameState.EdgeCells(line), line);
        PlanEnd();
        Record(before, _item.NameKey);
        _hud.UpdateStats(_state);
        AutoDoorsPlaced(doors, floor);
    }

    // ---------------- doors that place themselves ----------------
    /// <summary>Doors the game put in by itself this session, with a cell of the room each one opens (door id -> cell). A
    /// door the player places by hand on that room replaces the automatic one, so moving it is one click.</summary>
    readonly Dictionary<int, (int floor, int x, int z)> _autoDoors = new();

    void AutoDoorsPlaced(List<Door> doors, int floor)
    {
        foreach (var d in doors)
        {
            var e = d.Edges().First();
            var (a, b) = GameState.Sides(e);
            // the room is the side that had no door before: the smaller space of the two
            var m = _state.Spaces(floor, false);
            var la = m.At(a.x, a.z); var lb = m.At(b.x, b.z);
            var inside = la > 0 && (lb == 0 || m.Size[la] <= m.Size[lb]) ? a : b;
            _autoDoors[d.Id] = (floor, inside.x, inside.z);
        }
        if (doors.Count > 0) _hud.Notify(Loc.T("msg_auto_door", Loc.T(Catalog.Doors[doors[0].Type].NameKey).ToLowerInvariant()), Brand.Ok, null, "auto_door");
    }

    /// <summary>The automatic door that a door placed here would replace: one on the same room, or null.</summary>
    Door AutoDoorFor(Door d)
    {
        if (_autoDoors.Count == 0) return null;
        var m = _state.Spaces(d.Floor, false);
        var sides = d.Edges().SelectMany(e => { var (a, b) = GameState.Sides(e); return new[] { m.At(a.x, a.z), m.At(b.x, b.z) }; }).Where(l => l > 0).ToHashSet();
        foreach (var (id, at) in _autoDoors.ToList())
        {
            var auto = _state.Doors.FirstOrDefault(x => x.Id == id);
            if (auto == null || auto.Floor != at.floor) { _autoDoors.Remove(id); continue; }
            if (auto.Floor == d.Floor && sides.Contains(m.At(at.x, at.z)) && !auto.Edges().Intersect(d.Edges()).Any()) return auto;
        }
        return null;
    }

    /// <summary>The cells the paint tool would colour now: the drag, or with "whole space" every cell of the spaces under it.</summary>
    List<(int x, int z)> PaintCells(Rect2I r)
    {
        var f = _world.ViewFloor;
        var m = _state.Spaces(f, false);
        var cells = new List<(int x, int z)>();
        for (var z = r.Position.Y; z < r.End.Y; z++)
            for (var x = r.Position.X; x < r.End.X; x++)
                if (m.At(x, z) != 0) cells.Add((x, z));
        if (!_roomFill) return cells;
        var labels = cells.Select(c => m.At(c.x, c.z)).ToHashSet();
        var all = new List<(int x, int z)>();
        foreach (var b in _state.Buildings.Where(b => b.HasFloor(f)))
            for (var z = b.Z; z < b.Z + b.D; z++)
                for (var x = b.X; x < b.X + b.W; x++)
                    if (labels.Contains(m.At(x, z))) all.Add((x, z));
        return all;
    }

    /// <summary>What a bulldozer drag takes away, in words: "3 objects · 2 doors · 6 m wall".</summary>
    static string EraseText(EraseWhat w)
    {
        var parts = new List<string>();
        if (w.Buildings.Count > 0) parts.Add(Loc.T("erase_buildings", w.Buildings.Count));
        if (w.Rooms > 0) parts.Add(Loc.T("erase_rooms", w.Rooms));
        if (w.Objects.Count > 0) parts.Add(Loc.T("erase_objects", w.Objects.Count));
        if (w.Doors.Count > 0) parts.Add(Loc.T("erase_doors", w.Doors.Count));
        if (w.Walls.Count > 0) parts.Add(Loc.T("erase_walls", w.Walls.Count));
        if (w.Ducts.Count > 0) parts.Add(Loc.T("erase_ducts", w.Ducts.Count));
        if (w.Ground.Count > 0) parts.Add(Loc.T("erase_ground", w.Ground.Count));
        return parts.Count == 0 ? Loc.T("erase_nothing") : string.Join(" · ", parts);
    }

    void UpdateGhost()
    {
        if (_world == null || _state == null) return;
        // in plan mode nothing is paid yet: the ghost does not turn red for money
        _state.Planning = _planMode;
        try { GhostNow(); } finally { _state.Planning = false; }
    }

    void GhostNow()
    {
        var r = RectOf(_dragStart ?? _hoverCell, _hoverCell);
        var y = PickHeight;
        switch (_item.Mode)
        {
            case Mode.Select: _world.ClearGhost(); break;
            case Mode.Blueprint: GhostBlueprint(); break;
            case Mode.Erase:
            {
                // everything the drag would take away glows red (playtest 2026-12-05), also when just hovering
                var what = _state.ErasePreview((EraseKind)_item.Arg, r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, _world.ViewFloor, _world.Roofs && _world.ViewFloor == 0);
                _world.ShowGhostErase(r, _world.ViewFloor, what, _dragStart == null ? null : Dim(r) + " · " + EraseText(what));
                break;
            }
            case Mode.Curve:
                var mouse = Snap(_hoverPoint);
                if (_curveA == null)
                {
                    _world.ShowGhostCurve(new CurvePath { Ax = mouse.X, Az = mouse.Y, Bx = mouse.X + 0.01, Bz = mouse.Y, Cx = mouse.X, Cz = mouse.Y, Width = _curveWidth }, true, Loc.T("curve_width", _curveWidth), null);
                    break;
                }
                var cv = CurveAt(mouse);
                var ccost = _state.CurveCost(cv);
                _world.ShowGhostCurve(cv, _state.Money >= ccost || _state.Creative.UnlimitedMoney, $"{Loc.T("curve_width", _curveWidth)} · {cv.Length:0} m · {Ui.Money(ccost)}", _curveB == null ? null : mouse);
                break;
            case Mode.Surface:
                var sc = Catalog.Surfaces[(Surface)_item.Arg].Cost * r.Size.X * r.Size.Y;
                var bays = "";
                if ((Surface)_item.Arg == Surface.Parking && _dragStart != null)
                {
                    var spots = ParkingLayout.Bays(ParkingLayout.Lines(_state.PlotSize, (x, z) => x >= r.Position.X && x < r.End.X && z >= r.Position.Y && z < r.End.Y));
                    bays = " · " + Loc.T("parking_bays", spots);
                }
                _world.ShowGhostRect(r, Brand.Ok, 0, _dragStart == null ? null : $"{Dim(r)} · {Ui.Money(sc)}{bays}");
                if ((Surface)_item.Arg == Surface.Parking) _world.ShowGhostParking(r);
                break;
            case Mode.Duct:
            {
                var from = _dragStart ?? _hoverCell;
                var duct = FiberDuct.L(from.X, from.Y, _hoverCell.X, _hoverCell.Y, _rot % 2 == 1, _item.Arg);
                var dwhy = _dragStart == null ? null : _state.CanDuct(duct);
                string dtext;
                if (_dragStart == null) dtext = Loc.T("duct_ghost_start", _item.Arg);
                else
                {
                    var (_, end) = (duct.Corner().First(), duct.Corner().Last());
                    var reach = _state.MmrBuildingNear(end.x, end.z) != null || _state.MmrBuildingNear(from.X, from.Y) != null;
                    dtext = Loc.T("duct_ghost", _item.Arg, duct.Length, Ui.Money(_state.DuctCost(duct)), duct.Handholes().Count)
                            + (reach ? "\n" + Loc.T("duct_ghost_mmr") : "") + (dwhy != null ? "\n" + Loc.T(dwhy) : "");
                }
                _world.ShowGhostDuct(duct, dwhy == null, dtext);
                break;
            }
            case Mode.Fence:
                var n = GameState.FenceCells(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y).Count();
                _world.ShowGhostRect(r, Brand.Ok, 0, _dragStart == null ? null : $"{n} m · {Ui.Money(n * Catalog.Fences[(FenceType)_item.Arg].Cost)}", true);
                break;
            case Mode.Building:
                var kind = (BuildingKind)_item.Arg;
                var cellar = _basement && GameState.BasementAllowed(kind);
                var why = _dragStart == null ? null : _state.CanBuild(kind, r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, _floors, cellar);
                var cost = GameState.BuildingCost(kind, r.Size.X, r.Size.Y, _floors, cellar);
                var text = _dragStart == null ? null : $"{Dim(r)} · {Loc.T(_floors == 1 ? "hud_floors_one" : "hud_floors_n", _floors)}" + (cellar ? $" + {Loc.T("hud_floor_basement")}" : "") + $" · {Ui.Money(cost)}" + (why != null ? "\n" + Loc.T(why) : "");
                _world.ShowGhostRect(r, why == null ? Brand.Ok : Brand.Critical, 0, text);
                break;
            case Mode.Room when !_roomWalls && !ZoneDrag(r):
            {
                // the paint tool: tint the cells in the room colour; a room of another type under the brush changes as a whole
                var pt = (RoomType)_item.Arg;
                var pcells = PaintCells(r);
                var under = _state.Rooms.Where(x => x.Floor == _world.ViewFloor && x.Type != pt && pcells.Any(c => x.Contains(c.x, c.z))).ToList();
                var ptext = $"{Loc.T(Catalog.Rooms[pt].NameKey)} · {pcells.Count} m²" + (under.Count > 0 ? "\n" + Loc.T("paint_changes", string.Join(", ", under.Select(x => Loc.T(Catalog.Rooms[x.Type].NameKey)).Distinct())) : "");
                if (pcells.Count == 0) _world.ShowGhostRect(r, Brand.Critical, WorldView.Base(_world.ViewFloor), _dragStart == null ? null : Loc.T("msg_room_in_building"));
                else _world.ShowGhostCells(pcells, new Color(Catalog.Rooms[pt].Color), _world.ViewFloor, _dragStart == null && !_roomFill ? null : ptext);
                break;
            }
            case Mode.Unpaint:
                _world.ShowGhostRect(r, Brand.Critical, WorldView.Base(_world.ViewFloor), _dragStart == null ? null : Loc.T("tool_unpaint") + " · " + Dim(r));
                break;
            case Mode.Wall:
            {
                var line = WallDrag();
                var glass = _item.Arg == 1;
                var wwhy = _state.CanWalls(_world.ViewFloor, line, out var free, glass);
                var boxed = _wallStart is { } ws && Corner(_hoverPoint) is var we && GameState.WallBox(ws.X, ws.Y, we.X, we.Y) != null;
                var wtext = _wallStart == null ? null : (boxed ? Loc.T("hud_wall_box") + "\n" : "") + $"{Loc.T(_item.NameKey)} · {free.Count} m · {Ui.Money(GameState.WallCost(free.Count, glass))}" + (wwhy != null && wwhy != "msg_nothing_changed" ? "\n" + Loc.T(wwhy) : "");
                _world.ShowGhostWalls(line, free.ToHashSet(), _world.ViewFloor, wtext, glass);
                _world.ShowOpenEnds(WallSnap.OpenEnds(ViewWalls()), _world.ViewFloor);
                break;
            }
            case Mode.Room:
                var rt = (RoomType)_item.Arg;
                var rwhy = _dragStart == null ? null : _state.CanRoom(rt, r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, _world.ViewFloor);
                var rtext = _dragStart == null ? null : $"{Loc.T(Catalog.Rooms[rt].NameKey)} · {Dim(r)} · {Ui.Money(Catalog.RoomCost(r.Size.X, r.Size.Y))}"
                    + (rwhy == null && GameState.OwnWalls(rt) ? "\n" + Loc.T("hud_zone_walls") : "") + (rwhy != null ? "\n" + Loc.T(rwhy) : "");
                // rooms are drawn on the building's floor slab, not on the ground under it
                _world.ShowGhostRect(r, rwhy == null ? new Color(Catalog.Rooms[rt].Color) : Brand.Critical, WorldView.Base(_world.ViewFloor), rtext, outline: true);
                break;
            case Mode.Door:
                var door = SnappedDoor(_hoverPoint);
                if (SwapTarget(door) is { } swap)
                    _world.ShowGhostDoor(new Door { Type = door.Type, X = swap.X, Z = swap.Z, Dir = swap.Dir, Floor = swap.Floor }, _state.CanSwapDoor(swap, door.Type) == null);
                else _world.ShowGhostDoor(door, _state.CanDoor(door) == null,
                    _state.CanDoor(door) == null && AutoDoorFor(door) != null ? Loc.T("hud_door_moves") : null);
                break;
            case Mode.Object:
                var gk = (ObjKind)_item.Arg;
                var o = new PlacedObject { Kind = gk, X = _hoverCell.X, Z = _hoverCell.Y, Rot = _rot, Floor = _state.PlaceFloor(gk, _hoverCell.X, _hoverCell.Y, _world.ViewFloor) };
                var gwhy = _state.CanPlace(o);
                _world.ShowGhostObjects(new[] { (o, gwhy == null) }, gwhy == null ? null : Loc.T(gwhy));
                break;
            case Mode.Row:
                var start = _dragStart ?? _hoverCell;
                var kindR = (ObjKind)_item.Arg;
                var cells = GameState.RowBlock(start.X, start.Y, _hoverCell.X, _hoverCell.Y, kindR, _rot, _state.MaxRowLength);
                var objs = cells.Select(c => new PlacedObject { Kind = kindR, X = c.x, Z = c.z, Rot = c.rot, Floor = _world.ViewFloor }).Select(x => (x, _state.CanPlace(x) == null)).ToList();
                var ok = objs.Count(x => x.Item2);
                var rows = cells.Select(c => Math.Abs(_hoverCell.X - start.X) >= Math.Abs(_hoverCell.Y - start.Y) ? c.z : c.x).Distinct().Count();
                var rowText = rows > 1 ? " · " + Loc.T("row_rows", rows) : "";
                var kw = ok * Catalog.Objects[kindR].PowerKw;
                var powerText = kw > 0 ? $" · {kw:0} kW" : "";
                _world.ShowGhostObjects(objs, _dragStart == null ? null : $"{ok} × {Loc.T(Catalog.Objects[kindR].NameKey)}{rowText} · {Dim(RectOf(start, _hoverCell))}{powerText} · {Ui.Money(ok * Catalog.Objects[kindR].Cost)}");
                break;
        }
    }

    // ---------------- undo / redo ----------------
    readonly UndoHistory _history = new();

    void Record(UndoHistory.Snapshot before, string label) { if (_history.Commit(_state, before, label)) RefreshUndo(); }
    void RefreshUndo() => _hud?.SetUndo(_history.NextUndo, _history.NextRedo);

    void DoUndo()
    {
        if (_state == null || !_playing) return;
        var label = _history.Undo(_state);
        if (label == null) { _hud.Notify(Loc.T("msg_nothing_to_undo"), Brand.InkDim); return; }
        _hud.Notify(Loc.T("msg_undone", Loc.T(label)), Brand.Ok);
        _hud.UpdateStats(_state); UpdateGhost(); RefreshUndo();
    }

    void DoRedo()
    {
        if (_state == null || !_playing) return;
        var label = _history.Redo(_state);
        if (label == null) { _hud.Notify(Loc.T("msg_nothing_to_redo"), Brand.InkDim); return; }
        if (label == "msg_no_money") { Fail(label); return; }
        _hud.Notify(Loc.T("msg_redone", Loc.T(label)), Brand.Ok);
        _hud.UpdateStats(_state); UpdateGhost(); RefreshUndo();
    }

    void Fail(string why) { if (why != null) _hud.Notify(Loc.T(why), Brand.Critical); }

    /// <summary>Curve points snap to half metres.</summary>
    static Vector2 Snap(Vector2 p) => new(Mathf.Round(p.X * 2) / 2, Mathf.Round(p.Y * 2) / 2);

    /// <summary>The curve as it would be built with the mouse at <paramref name="mouse"/>.</summary>
    CurvePath CurveAt(Vector2 mouse)
    {
        var a = _curveA ?? mouse;
        var b = _curveB ?? mouse;
        // before the end is set the line is straight; after it, the mouse is the bend
        var c = _curveB == null ? (a + b) / 2 : mouse;
        return new CurvePath { Surface = (Surface)_item.Arg, Ax = a.X, Az = a.Y, Bx = b.X, Bz = b.Y, Cx = c.X, Cz = c.Y, Width = _curveWidth };
    }

    // ---------------- plan mode (step 11) ----------------
    /// <summary>Before a build action in plan mode: remember what exists and let the action cost nothing.</summary>
    void PlanBegin(bool plannable)
    {
        if (!_planMode || !plannable) return;
        _planIds = _state.LayoutIds();
        _state.Planning = true;
    }

    /// <summary>After the action: whatever it added becomes part of the blueprint.</summary>
    void PlanEnd()
    {
        if (_planIds == null) return;
        _state.Planning = false;
        _state.MarkPlanned(_planIds);
        _planIds = null;
        _planBar?.Refresh();
    }

    void TogglePlan()
    {
        if (!_playing) return;
        _planMode = !_planMode;
        _hud?.SetPlan(_planMode);
        _hud?.Notify(Loc.T(_planMode ? "msg_plan_on" : "msg_plan_off"), Brand.Cooling);
        _planBar?.Refresh();
        UpdateGhost();
    }

    void BuildPlan()
    {
        var count = _state.PlanCount; var cost = _state.PlanCost;
        var why = _state.BuildPlan();
        if (why != null) { Fail(why); return; }
        // the history cannot take back half a plan that is now paid for
        _history.Clear(); RefreshUndo();
        _hud.Notify(Loc.T("msg_plan_built", count, Ui.Money(cost)), Brand.Ok);
        if (_planMode) TogglePlan();
        _planBar?.Refresh();
        _hud.UpdateStats(_state);
    }

    void DiscardPlan()
    {
        var n = _state.DiscardPlan();
        _history.Clear(); RefreshUndo();
        if (n > 0) _hud.Notify(Loc.T("msg_plan_discarded", n), Brand.Amber);
        _planBar?.Refresh();
    }

    void CurveClick(Vector2 p)
    {
        if (_curveA == null) { _curveA = p; return; }
        if (_curveB == null) { if ((p - _curveA.Value).Length() >= 1) _curveB = p; return; }
        var before = UndoHistory.Take(_state);
        var why = _state.AddCurve(CurveAt(p));
        Record(before, _item.NameKey);
        if (why is "msg_no_money") Fail(why);
        _curveA = _curveB = null;
        _hud.UpdateStats(_state);
    }

    /// <summary>An office zone dragged with the paint tool on open floor is built with its own walls and door, like
    /// "Room with walls" (painting a space that walls already close in, or over a room, stays painting).</summary>
    bool ZoneDrag(Rect2I r) => _item.Mode == Mode.Room && !_roomFill
        && _state.ZoneWantsWalls((RoomType)_item.Arg, r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, _world.ViewFloor);

    void ApplyDrag(Vector2I a, Vector2I b, Rect2I r)
    {
        var before = UndoHistory.Take(_state);
        PlanBegin(_item.Mode is Mode.Building or Mode.Room or Mode.Row);
        switch (_item.Mode)
        {
            case Mode.Erase:
                var ew = _state.Erase((EraseKind)_item.Arg, r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, _world.ViewFloor, _world.Roofs && _world.ViewFloor == 0);
                if (ew == null) _hud.UpdateStats(_state);
                else if (ew != "msg_nothing_changed") Fail(ew);
                break;
            case Mode.Unpaint:
                var uw = _state.UnpaintRoom(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, _world.ViewFloor);
                if (uw != null && uw != "msg_nothing_changed") Fail(uw);
                else if (uw == null && _state.RefurnishResized(_world.ViewFloor) > 0) _hud.Notify(Loc.T("msg_zone_relaid"), Brand.Ok);
                break;
            case Mode.Room when !_roomWalls && !ZoneDrag(r):
                var pw = _state.PaintAndClose((RoomType)_item.Arg, r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, _world.ViewFloor, _roomFill, out var sealedM, out var pdoors);
                if (pw != null && pw != "msg_nothing_changed") Fail(pw);
                else if (_state.RefurnishResized(_world.ViewFloor) > 0) _hud.Notify(Loc.T("msg_zone_relaid"), Brand.Ok);
                if (sealedM > 0) _hud.Notify(Loc.T("msg_paint_sealed", sealedM), Brand.Ok);
                AutoDoorsPlaced(pdoors, _world.ViewFloor);
                if (pw == null) FocusRoom(_state.RoomAt(r.Position.X + r.Size.X / 2, r.Position.Y + r.Size.Y / 2, _world.ViewFloor));
                break;
            case Mode.Surface:
                var why = _state.PaintSurface(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, (Surface)_item.Arg, out _);
                if (why == "msg_no_money") Fail(why);
                break;
            case Mode.Duct:
            {
                var duct = FiberDuct.L(a.X, a.Y, b.X, b.Y, _rot % 2 == 1, _item.Arg);
                var dw = _state.AddDuct(duct);
                if (dw != null) Fail(dw);
                else _hud.Notify(Loc.T("msg_duct_built", duct.Ways, duct.Length, duct.Handholes().Count), Brand.Fiber);
                break;
            }
            case Mode.Fence:
                var fw = _state.PlaceFence(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, (FenceType)_item.Arg, out _);
                if (fw is "msg_no_money" or "msg_needs_research") Fail(fw);
                break;
            case Mode.Building:
                var kind = (BuildingKind)_item.Arg;
                var withCellar = _basement && GameState.BasementAllowed(kind);
                var bw = _state.CanBuild(kind, r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, _floors, withCellar);
                if (bw != null) { Fail(bw); break; }
                _state.AddBuilding(kind, r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, _floors, _facade, withCellar);
                if (!_sim.YardCells().Any()) _hud.Notify(Loc.T("msg_need_yard"), Brand.Amber);
                break;
            case Mode.Room:
                // a room with its own walls; an office zone also puts its own door in on the corridor side (Sim/OfficeZones.cs)
                var added = _state.DragZone((RoomType)_item.Arg, r.Position.X, r.Position.Y, r.Size.X, r.Size.Y, _world.ViewFloor, out var rw, out var doorless);
                if (added == null) { Fail(rw); break; }
                if (doorless) _hud.Notify(Loc.T("msg_zone_no_door"), Brand.Amber);
                FocusRoom(added);
                break;
            case Mode.Row:
                var k = (ObjKind)_item.Arg;
                var placed = 0; string last = null;
                foreach (var (x, z, rr) in GameState.RowBlock(a.X, a.Y, b.X, b.Y, k, _rot, _state.MaxRowLength))
                {
                    var o = new PlacedObject { Kind = k, X = x, Z = z, Rot = rr, Floor = _world.ViewFloor };
                    last = _state.CanPlace(o);
                    if (last == null && _state.AddObject(k, x, z, rr, _world.ViewFloor) != null) placed++;
                }
                if (placed == 0) Fail(last);
                else _hud.Notify(Loc.T(_planMode ? "msg_racks_planned" : "msg_racks_ordered", placed), _planMode ? Brand.Cooling : Brand.Ok);
                break;
        }
        PlanEnd();
        Record(before, _item.NameKey);
        _hud.UpdateStats(_state);
    }

    void PlaceObject(Vector2I c)
    {
        var k = (ObjKind)_item.Arg;
        var floor = _state.PlaceFloor(k, c.X, c.Y, _world.ViewFloor);
        var o = new PlacedObject { Kind = k, X = c.X, Z = c.Y, Rot = _rot, Floor = floor };
        _state.Planning = _planMode;
        var why = _state.CanPlace(o);
        _state.Planning = false;
        if (why != null) { Fail(why); return; }
        var before = UndoHistory.Take(_state);
        PlanBegin(true);
        _state.AddObject(k, c.X, c.Y, _rot, floor);
        PlanEnd();
        Record(before, _item.NameKey);
        _hud.UpdateStats(_state);
    }

    /// <summary>An existing door under a new door of another type that it can be changed into on the spot.</summary>
    Door SwapTarget(Door d)
    {
        var existing = _state.Doors.FirstOrDefault(o => o.Floor == d.Floor && o.Edges().Intersect(d.Edges()).Any());
        return existing != null && existing.Type != d.Type && _state.DoorSwaps(existing).Contains(d.Type) ? existing : null;
    }

    void PlaceDoor(Door d)
    {
        // a door of another type on top of an existing one: change it on the spot instead of refusing
        if (SwapTarget(d) is { } existing) { SwapDoor(existing, d.Type); return; }
        _state.Planning = _planMode;
        var why = _state.CanDoor(d);
        _state.Planning = false;
        if (why != null) { Fail(why); return; }
        var before = UndoHistory.Take(_state);
        PlanBegin(true);
        // a door by hand on a room that got an automatic door moves that door here (it goes, paid back in full)
        var moved = AutoDoorFor(d);
        if (_state.AddDoor(d.Type, d.X, d.Z, d.Dir, d.Floor) != null && moved != null)
        {
            _state.RemoveDoor(moved, refund: true);
            _autoDoors.Remove(moved.Id);
            _hud.Notify(Loc.T("msg_auto_door_moved"), Brand.Ok);
        }
        PlanEnd();
        Record(before, Catalog.Doors[d.Type].NameKey);
        _hud.UpdateStats(_state);
    }

    bool RoofItem => _item.Mode == Mode.Object && Catalog.Objects[(ObjKind)_item.Arg].Where == Where.OutsideOrRoof;

    /// <summary>The roof cell under the mouse, when a finished building's roof is shown there.</summary>
    Vector2I? RoofCell(Vector2 screen)
    {
        if (_state == null) return null;
        foreach (var b in _state.Buildings.Where(b => b.Stage == Stage.Done).OrderByDescending(b => b.Floors))
        {
            if (!_world.Roofs && b.HasFloor(_world.ViewFloor)) continue;
            var p = _cam.GroundAt(screen, WorldView.Base(b.Floors) + 0.3f);
            if (p == null) continue;
            var c = new Vector2I(Mathf.FloorToInt(p.Value.X), Mathf.FloorToInt(p.Value.Z));
            if (b.Contains(c.X, c.Y)) return c;
        }
        return null;
    }

    Vector2I? _inspectCell;
    bool _inspectRoof;

    void RefreshInspect()
    {
        UpdateRoomNeeds();
        if (_inspectDoor >= 0) { var d = _state.Doors.FirstOrDefault(x => x.Id == _inspectDoor); if (d != null) InspectDoor(d); else { _inspectDoor = -1; _hud.Inspect(null, null); } }
        else if (_inspectCell != null) Inspect(_inspectCell.Value, _inspectRoof);
    }

    /// <summary>The door being shown in the inspector (-1 = none).</summary>
    int _inspectDoor = -1;

    /// <summary>A door on the view floor whose opening lies close to the mouse, or null.</summary>
    Door DoorNear(Vector2 p)
    {
        const float reach = 0.35f;
        foreach (var d in _state.Doors.Where(x => x.Floor == _world.ViewFloor))
            foreach (var (x, z, dir) in d.Edges())
            {
                var near = dir == 0 ? Math.Abs(p.X - x) < reach && p.Y >= z && p.Y <= z + 1 : Math.Abs(p.Y - z) < reach && p.X >= x && p.X <= x + 1;
                if (near) return d;
            }
        return null;
    }

    /// <summary>Door inspector: what the door is, the rooms it joins, and swaps on the spot (badge reader, narrower, fire door).</summary>
    void InspectDoor(Door d)
    {
        _inspectDoor = d.Id; _inspectCell = null;
        var def = Catalog.Doors[d.Type];
        var lines = new List<string>
        {
            Loc.T("inspect_door_width", def.Width, Ui.FloorName(d.Floor)),
            def.Secure ? Loc.T("inspect_door_secure") : Loc.T("inspect_door_open"),
            def.Carry ? Loc.T("inspect_door_racks") : Loc.T("inspect_door_no_racks"),
        };
        var (ex, ez, dir) = d.Edges().First();
        var a = dir == 0 ? _state.RoomAt(ex - 1, ez, d.Floor) : _state.RoomAt(ex, ez - 1, d.Floor);
        var b = _state.RoomAt(ex, ez, d.Floor);
        string Name(Room r) => r == null ? Loc.T("room_none") : Loc.T(Catalog.Rooms[r.Type].NameKey);
        lines.Add(Loc.T("inspect_door_rooms", Name(a) + " ↔ " + Name(b)));
        var actions = new List<(string, Action, bool)>();
        // the badge-reader version first: that is what the player usually comes for
        var swaps = _state.DoorSwaps(d).OrderByDescending(t => GameState.BadgeVersion(d) == t).ThenBy(t => Catalog.Doors[t].Cost).ToList();
        foreach (var t in swaps)
        {
            if (t == DoorType.Mantrap && !_state.Done("sec_mantrap")) continue;
            var cost = _state.DoorSwapCost(d, t);
            var to = t; var door = d;
            var label = cost >= 0 ? Loc.T("action_door_swap", Loc.T(Catalog.Doors[t].NameKey), Ui.Money(cost)) : Loc.T("action_door_swap_back", Loc.T(Catalog.Doors[t].NameKey), Ui.Money(-cost));
            actions.Add((label, () => SwapDoor(door, to), _state.CanSwapDoor(d, t) == null));
        }
        _hud.Inspect(Loc.T(def.NameKey), lines, actions);
    }

    /// <summary>Change a door on the spot, recorded for undo.</summary>
    void SwapDoor(Door d, DoorType t)
    {
        var before = UndoHistory.Take(_state);
        var why = _state.SwapDoor(d, t);
        if (why == null)
        {
            Record(before, Catalog.Doors[t].NameKey);
            _hud.Notify(Loc.T("msg_door_swapped", Loc.T(Catalog.Doors[t].NameKey)), Brand.Ok);
            var now = _state.Doors.FirstOrDefault(x => x.Id == d.Id);
            if (now != null && _inspectDoor == d.Id) InspectDoor(now);
        }
        Act(why);
    }

    static string Kw(double v) => $"{v:0} kW";

    /// <summary>Redraw the inspector right away (a tab of the hall card changed).</summary>
    void RefreshInspectNow() => CallDeferred(nameof(RefreshInspect));

    /// <summary>An upgrade from the hall card: a hall upgrade starts, a device to place picks its build tool.</summary>
    void ApplyHallUpgrade(Room hall, HallUpgrade u)
    {
        switch (u.Kind)
        {
            case HallUpgradeKind.Containment: Act(_state.UpgradeHall(hall, false)); break;
            case HallUpgradeKind.Busbar: Act(_state.UpgradeHall(hall, true)); break;
            default:
                _hud.Pick(new BuildItem(Mode.Object, (int)u.Obj));
                if (_world.ViewFloor != hall.Floor || _world.Roofs) SetView(hall.Floor, false);
                break;
        }
    }

    /// <summary>The building-management screen brings the ticked halls level; says what happened.</summary>
    LevelUpResult LevelUpHalls(LevelUpPlan plan)
    {
        if (plan.Actions.Count == 0) return new(0, 0, 0, "msg_nothing_changed");
        if (!_state.CanAfford(plan.Cost)) return new(0, 0, 0, "msg_no_money");
        // hall upgrades are paid works like the hall card's buttons; the placed devices can be undone
        var a = _state.LevelUp(plan, devices: false);
        var before = UndoHistory.Take(_state);
        var b = _state.LevelUp(plan, upgrades: false);
        if (b.Placed > 0) Record(before, "bms_level_up");
        var res = new LevelUpResult(a.Upgrades, b.Placed, b.NoRoom, null);
        _hud.Notify(Loc.T("msg_level_up", res.Upgrades, res.Placed) + (res.NoRoom > 0 ? " " + Loc.T("msg_level_up_noroom", res.NoRoom) : ""), res.NoRoom > 0 ? Brand.Warning : Brand.Ok);
        _hud.UpdateStats(_state); RefreshInspect();
        return res;
    }

    static void BuildingPanelSelect(params Room[] halls) => BuildingPanel.Select(halls.Select(h => h.Id));

    void Act(string why) { if (why != null) Fail(why); _hud.UpdateStats(_state); RefreshInspect(); }

    /// <summary>Inspector of a main fiber duct: size, length, subducts in use, handholes and where it runs.</summary>
    void InspectDuct(FiberDuct duct)
    {
        var di = _state.Net.DuctOf(duct);
        var lines = new List<string>
        {
            Loc.T("inspect_duct", duct.Ways, duct.Length, duct.Handholes().Count),
            Loc.T("inspect_subducts", di?.Used ?? 0, duct.Ways),
            di?.ToMmr == true ? Loc.T("inspect_duct_mmr") : "⚠ " + Loc.T("inspect_duct_no_mmr"),
        };
        if (di != null && !di.FromEntry) lines.Add("⚠ " + Loc.T("inspect_duct_no_entry"));
        if (di != null && di.Used >= duct.Ways) lines.Add("⚠ " + Loc.T("inspect_duct_full"));
        var actions = new List<(string, Action, bool)>();
        var next = _state.NextWays(duct);
        if (next > 0) actions.Add((Loc.T("action_duct_upgrade", next, Ui.Money(_state.DuctUpgradeCost(duct))), () => Act(_state.UpgradeDuct(duct)), _state.CanUpgradeDuct(duct) == null));
        actions.Add((Loc.T("net_overview"), OpenNetwork, true));
        _hud.Inspect(Loc.T("duct_" + duct.Ways + "way"), lines, actions);
    }

    void AutoDuctFrom(PlacedObject entry)
    {
        var before = UndoHistory.Take(_state);
        var d = _state.AutoDuct(entry, 4);
        Record(before, "action_auto_duct");
        if (d == null) { Fail(_state.CanAfford(1) ? "msg_no_duct_route" : "msg_no_money"); return; }
        _hud.Notify(Loc.T("msg_duct_built", d.Ways, d.Length, d.Handholes().Count), Brand.Fiber);
        _hud.UpdateStats(_state); RefreshInspect();
    }

    void Inspect(Vector2I c, bool roof = false)
    {
        _inspectCell = c; _inspectRoof = roof; _inspectDoor = -1;
        var f = _world.ViewFloor;
        var infra = _state.Infra;
        var o = roof ? _state.ObjectAt(c.X, c.Y, GameState.RoofFloor) : _state.ObjectAt(c.X, c.Y, f);
        if (o == null && roof && !_world.Roofs) o = _state.ObjectAt(c.X, c.Y, f);
        if (o != null)
        {
            var d = o.Def;
            var lines = new List<string>();
            var actions = new List<(string, Action, bool)>();
            if (d.Chain) lines.Add(Loc.T("status_" + o.Status.ToString().ToLowerInvariant()));
            if (o.Broken)
            {
                lines.Add("⚠ " + Loc.T(o.Noticed ? "inspect_broken" : "inspect_broken_unnoticed"));
                var target = o;
                if (o.RepairBy != -1) actions.Add((Loc.T("st_call_contractor", Ui.Money(Staffing.ContractorCost(o.Kind)), Staffing.ContractorDelay), () => Act(_state.CallContractor(target)), true));
                actions.Add((Loc.T("st_tab_incidents"), () => OpenStaff(StaffPanel.TabIncidents), true));
            }
            else if (Staffing.Breaks(o.Kind) && o.Status == ObjStatus.Live && !_state.Creative.NoBreakdowns)
            {
                lines.Add(Loc.T("inspect_wear", Math.Round(o.Wear)));
                if (_state.Aged(o))
                {
                    var target = o;
                    lines.Add("⚠ " + Loc.T("inspect_aged"));
                    actions.Add((Loc.T("st_replace", Ui.Money(_state.ReplaceCost(o))), () => Act(_state.Replace(target)), _state.CanAfford(_state.ReplaceCost(o))));
                }
            }
            if (o.Kind == ObjKind.Rack && o.Status == ObjStatus.Live)
            {
                var hall = _state.RoomAt(o.X, o.Z, o.Floor);
                lines.Add(!infra.Down.Contains(o.Id) ? Loc.T("inspect_running") : infra.Reason(o.Id) switch
                {
                    DownReason.Heat or DownReason.Suppressed => "⚠ " + Loc.T("inspect_down_heat"),
                    DownReason.NoPdu => "⚠ " + Loc.T("inspect_down_nopdu"),
                    DownReason.NoLiquid => "⚠ " + Loc.T("inspect_down_liquid"),
                    DownReason.PduFull => "⚠ " + Loc.T("inspect_down_pdufull"),
                    DownReason.NoHall => "⚠ " + Loc.T("inspect_down_nohall"),
                    DownReason.Chain => "⚠ " + Loc.T("inspect_down_chain"),
                    _ => hall?.Hot == true ? "⚠ " + Loc.T("inspect_down_heat") : "⚠ " + Loc.T("inspect_down_power"),
                });
                var (fa, fb) = infra.Tree?.Feeds(o.Id) ?? (null, null);
                if (fa != null) lines.Add(fb != null ? Loc.T("inspect_rack_feeds_ab", fa.Kind == PowerNodeKind.Busbar ? PowerPanel.NodeName(fa) : fa.Name, fb.Kind == PowerNodeKind.Busbar ? PowerPanel.NodeName(fb) : fb.Name)
                    : Loc.T("inspect_rack_feed_one", fa.Kind == PowerNodeKind.Busbar ? PowerPanel.NodeName(fa) : fa.Name, fa.Side == FeedSide.A ? "B" : "A"));
                if (!infra.Down.Contains(o.Id)) lines.Add(_state.Net.Offline.Contains(o.Id) ? "⚠ " + Loc.T("inspect_offline") : Loc.T("inspect_online"));
                if (hall?.Type == RoomType.DataHall) lines.Add(Loc.T("inspect_hall_code", _state.HallCode(hall)));
                if (_state.HostRackOf(o) == HostRack.Gpu)
                {
                    // phase E: a GPU rack of the hosting company's AI cloud
                    var t = _state.GpuRackTier;
                    lines.Add(Loc.T("inspect_gpu_rack", Loc.T(t.Key), t.Kw.ToString("0"), t.Gpus));
                }
                var outage = OutageFor(o, infra);
                if (outage != null)
                {
                    lines.Add("⚠ " + OutageUi.Text(outage));
                    actions.Add((OutageUi.FixText(outage), () => FixOutage(outage), true));
                }
                var owner = _state.RackOwners().TryGetValue(o.Id, out var dealId) ? _state.DealById(dealId) : null;
                lines.Add(owner != null ? Loc.T("inspect_rented", CompanyPanel.DealName(owner)) : hall?.Zone == HallZone.PerU ? Loc.T("inspect_peru") : Loc.T("inspect_for_sale"));
            }
            if (o.Kind == ObjKind.Cdu && _state.RoomAt(o.X, o.Z, o.Floor) is { } cduHall)
            {
                var hi = infra.Halls.FirstOrDefault(h => h.Room == cduHall);
                lines.Add(Loc.T("inspect_cdu", HostingCatalog.CduKw.ToString("0"), Math.Round(hi?.CduNeedKw ?? 0).ToString("0"), Math.Round(hi?.CduKw ?? 0).ToString("0")));
            }
            if (d.Ports > 0) lines.Add(Loc.T("inspect_ports", d.Ports) + (d.Gbps > 0 ? $" · {d.Gbps:0} Gbit/s" : ""));
            if (o.Kind == ObjKind.FiberPit)
            {
                var ei = _state.Net.EntryOf(o);
                if (ei != null)
                {
                    lines.Add(Loc.T("inspect_entry_side", NetworkPanel.SideName(ei.Side)));
                    lines.Add(ei.Connected ? Loc.T("inspect_entry_route", ei.Ways, ei.Used) : "⚠ " + Loc.T("inspect_entry_no_duct"));
                }
                if (o.Status == ObjStatus.Live && ei?.Connected != true)
                {
                    var entry = o;
                    actions.Add((Loc.T("action_auto_duct"), () => AutoDuctFrom(entry), true));
                }
                actions.Add((Loc.T("net_draw_duct"), () => _hud.Pick(new BuildItem(Mode.Duct, 12)), true));
            }
            if (Catalog.IsHallSwitch(o.Kind) || o.Kind is ObjKind.DistSwitch or ObjKind.CoreRouter) lines.AddRange(NetworkPanel.InspectLines(_state, o));
            if (o.Kind is ObjKind.FiberPit or ObjKind.Odf or ObjKind.NocWall)
                actions.Add((Loc.T("net_overview"), OpenNetwork, true));
            if (Catalog.IsHallSwitch(o.Kind) || o.Kind is ObjKind.DistSwitch or ObjKind.CoreRouter)
                actions.Add((Loc.T("ntree_open"), () => OpenPanel(PanelKind.Network, NetworkPanel.TabTree), true));
            if (d.PowerKw > 0) lines.Add($"{d.PowerKw:0.#} kW");
            if (d.CoolingKw > 0) lines.Add(Loc.T("inspect_cooling", Math.Round(d.CoolingKw * Catalog.LevelFactor(o.Level))));
            if (d.RejectKw > 0) lines.Add(Loc.T("inspect_reject", Math.Round(d.RejectKw * Catalog.LevelFactor(o.Level))));
            if (d.CapacityKw > 0) lines.Add(Loc.T("inspect_capacity", d.CapacityKw));
            if (Catalog.HasFeed(o.Kind))
            {
                var node = infra.Tree?.Node(o);
                lines.Add(Loc.T("inspect_feed_side", o.Feed) + (node != null ? " · " + node.Name : ""));
                if (d.Outlets > 0) lines.Add(Loc.T("inspect_outlets", node?.UsedOutlets ?? 0, d.Outlets, d.FeederAmps));
                if (d.Outputs > 0) lines.Add(Loc.T("inspect_outputs", node?.UsedOutputs ?? 0, d.Outputs));
                if (node != null)
                {
                    lines.Add(Loc.T("inspect_power_load", Kw(node.LoadKw), Kw(node.CapacityKw), Kw(node.FailoverKw)));
                    if (node.Hall != null) lines.Add(Loc.T("inspect_pdu_hall", _state.HallCode(node.Hall)));
                    if (node.Parent != null) lines.Add(Loc.T("ptree_fed_by", PowerPanel.NodeName(node.Parent)));
                    foreach (var tip in PowerPanel.Tips(_state, infra, node)) lines.Add("⚠ " + tip);
                }
                else if (o.Status == ObjStatus.Live) lines.Add("⚠ " + Loc.T("ptree_not_connected"));
                var target = o;
                actions.Add((Loc.T("action_switch_feed", o.Feed == FeedSide.A ? "B" : "A"), () => Act(_state.SwitchFeed(target)), true));
                actions.Add((Loc.T("nav_tab_power_tree"), () => OpenPowerTree(target), true));
            }
            if (d.StorageKwh > 0) lines.Add(Loc.T("inspect_storage", d.StorageKwh));
            if (d.GenKw > 0) lines.Add(Loc.T("inspect_generator", d.GenKw));
            if (d.FuelLitres > 0) lines.Add(Loc.T("inspect_fuel", d.FuelLitres));
            if (o.Floor == GameState.RoofFloor) lines.Add(Loc.T("inspect_on_roof"));
            if (d.MaxLevel > 1 && o.Kind != ObjKind.FiberPit)
            {
                lines.Add(Loc.T("inspect_level", o.Level, d.MaxLevel));
                if (o.Level < d.MaxLevel)
                {
                    var target = o;
                    actions.Add((Loc.T("action_upgrade", o.Level + 1, Ui.Money(Catalog.UpgradeCost(d, o.Level))), () => Act(_state.UpgradeObject(target)), _state.CanUpgrade(o) == null));
                }
            }
            if (d.Rooms != null && o.Kind is ObjKind.Transformer or ObjKind.Battery)
                actions.Add((Loc.T("power_overview"), OpenPower, true));
            _hud.Inspect(Loc.T(d.NameKey), lines, actions);
            return;
        }
        if (!roof && _state.InStation(c.X, c.Y))
        {
            var lv = Catalog.GridLevels[_state.GridLevel];
            var lines = new List<string> { $"{lv.Mva:0} MVA · {Loc.T(lv.NameKey)}" };
            if (_state.GridRequest >= 0) lines.Add(Loc.T("grid_request_running", Catalog.GridLevels[_state.GridRequest].Mva, Math.Ceiling(_state.GridDaysLeft)));
            _hud.Inspect(Loc.T("grid_station"), lines, new List<(string, Action, bool)> { (Loc.T("power_overview"), OpenPower, true) });
            return;
        }
        var duct = roof || f != 0 ? null : _state.DuctAt(c.X, c.Y);
        if (duct != null && _state.BuildingAt(c.X, c.Y) == null)
        {
            InspectDuct(duct);
            return;
        }
        var r = roof ? null : _state.RoomAt(c.X, c.Y, f);
        var b = _state.BuildingAt(c.X, c.Y);
        if (r != null && !_world.Roofs)
        {
            FocusRoom(r);
            var lines = new List<string> { (r.Walled ? $"{r.W} × {r.D} m" : $"{r.Area} m²") + $" · {Ui.FloorName(f)}" };
            var actions = new List<(string, Action, bool)>();
            (string, Func<Control>)? hallBody = null;
            var issue = _state.RoomIssue(r);
            lines.Add(r.Stage == Stage.Done ? Loc.T("inspect_ready")
                : issue != null ? "⚠ " + Loc.T(issue)
                : Loc.T("inspect_building_walls", Mathf.RoundToInt(GameState.StageProgress(r) * 100)));
            // what the room is for, and the help page on it
            lines.Add(HelpPanel.Summary(r.Type));
            // the room's checklist: what its function needs at least (✓ there, ○ still missing)
            lines.Add(Loc.T("inspect_room_needs"));
            foreach (var n in _state.RoomChecklist(r))
                lines.Add((n.Ok ? "✓ " : "○ ") + Loc.T(n.Key) + (n.Need > 1 || n.Have > 1 ? $" ({n.Have}/{n.Need})" : ""));
            if (r.Type is RoomType.DataHall or RoomType.MeetMe)
            {
                var (sec, doors) = _state.RoomBadges(r);
                if (doors > 0) lines.Add((sec == doors ? "✓ " : "• ") + Loc.T("inspect_room_badges", sec, doors));
            }
            if (r.Type == RoomType.DataHall)
            {
                // power, network and cooling against what the racks need, redundancy and upgrades (infra sketch board 6)
                var report = HallReport.Build(_state, r);
                // why racks in this hall are off or offline, each with its fix
                foreach (var outage in Outages.For(_state, infra, _state.Net).Where(x => x.Hall == r))
                {
                    var fix = outage;
                    lines.Add("⚠ " + OutageUi.Text(outage));
                    actions.Add((OutageUi.FixText(outage), () => FixOutage(fix), true));
                }
                var hall = r;
                // multi-site M4: fire protection of the hall
                lines.Add(r.GasSuppression ? "✓ " + Loc.T("inspect_gas") : r.Upgrade == 3 ? "⟳ " + Loc.T("res_gas_busy") : "• " + Loc.T("inspect_no_gas"));
                if (!r.GasSuppression && r.Upgrade != 3 && r.Stage == Stage.Done)
                    actions.Add((Loc.T("action_gas", Ui.Money(GameState.GasCost(r))), () => Act(_state.InstallGas(hall)), _state.CanGas(r) == null));
                hallBody = (report.Sig() + Loc.Language + HallCard.Tab, () => HallCard.Build(_state, report, u => ApplyHallUpgrade(hall, u),
                    () => OpenPowerTree(infra.Tree?.SourcesIn(hall).FirstOrDefault(n => n.Obj != null)?.Obj), () => OpenPanel(PanelKind.Network, NetworkPanel.TabTree), RefreshInspectNow));
                // what the hall is sold as and for whom is set only in Company › Contracts (sketch board 7); here it is shown
                var tenant = _state.HallTenant(r);
                lines.Add(tenant != null ? Loc.T(tenant.State == DealState.Building ? "inspect_hall_reserved" : "inspect_hall_tenant", CompanyPanel.DealName(tenant))
                    : Loc.T("inspect_zone", Loc.T("zone_" + r.Zone.ToString().ToLowerInvariant())) + " · " + Loc.T("inspect_hall_clients", CompanyPanel.ClientsText(r)));
                actions.Add((Loc.T("action_hall_contracts"), () => OpenCompany(CompanyPanel.TabContracts), true));
            }
            // infra sketch board 8: keep this design to place it again
            if (r.Type == RoomType.DataHall)
            {
                var saveHall = r;
                actions.Add((Loc.T("bp_save_hall"), () => SaveHallBlueprint(saveHall), true));
            }
            if (r.Type is RoomType.Executive or RoomType.Office)
            {
                var desks = _state.Objects.Count(x => x.Kind == ObjKind.Desk && x.Floor == r.Floor && r.Contains(x.X, x.Z));
                var chairs = _state.Objects.Count(x => x.Kind == ObjKind.Chair && x.Floor == r.Floor && r.Contains(x.X, x.Z));
                lines.Add(r.Type == RoomType.Executive
                    ? (desks > 0 && chairs > 0 && r.Stage == Stage.Done ? Loc.T("inspect_office_ready") : "⚠ " + Loc.T("inspect_office_needs"))
                    : Loc.N("inspect_workplaces", desks, desks));
                actions.Add((Loc.T("co_tab_org"), () => OpenCompany(CompanyPanel.TabOrg), true));
            }
            if (_state.CanWallZone(r))
            {
                // a zone painted on open floor (before zones built their own walls): give it walls and a door
                var open = r;
                lines.Add("⚠ " + Loc.T("inspect_zone_open"));
                actions.Add((Loc.T("action_zone_walls", Ui.Money(Catalog.RoomCost(r.W, r.D))), () =>
                {
                    var before = UndoHistory.Take(_state);
                    var why = _state.WallZone(open);
                    Record(before, "action_zone_walls");
                    Act(why);
                }, true));
            }
            if (GameState.Furnishable(r.Type) && r.Stage == Stage.Done)
            {
                // interior: style (automatic by default) and the designer's furnishing
                var room = r;
                var style = _state.StyleOf(r);
                lines.Add(Loc.T("inspect_style", Loc.T("style_" + style.ToString().ToLowerInvariant()) + (r.Style == InteriorStyle.Auto ? " (" + Loc.T("style_auto") + ")" : "")));
                var nextStyle = (InteriorStyle)(((int)r.Style + 1) % Enum.GetValues<InteriorStyle>().Length);
                actions.Add((Loc.T("action_style", Loc.T("style_" + nextStyle.ToString().ToLowerInvariant())), () =>
                {
                    // an office laid out by the designer changes layout with its style (Tech = helpdesk rows)
                    var relay = room.Type == RoomType.Office && room.AutoArea > 0 && (_state.StyleOf(room) == InteriorStyle.Tech) != (StyleAfter(room, nextStyle) == InteriorStyle.Tech);
                    var before = UndoHistory.Take(_state);
                    _state.SetStyle(room, nextStyle);
                    if (relay) _state.Refurnish(room);
                    Record(before, "action_style");
                    Act(null);
                }, true));
                if (_state.FurnitureIn(r) == 0)
                    actions.Add((Loc.T("action_furnish"), () => { var before = UndoHistory.Take(_state); var n = _state.AutoFurnish(room); Record(before, "action_furnish"); Act(n > 0 ? null : "msg_nothing_changed"); }, true));
                else if (GameState.IsZone(r.Type))
                    actions.Add((Loc.T("action_refurnish"), () => { var before = UndoHistory.Take(_state); var n = _state.Refurnish(room); Record(before, "action_refurnish"); Act(n > 0 ? null : "msg_nothing_changed"); }, true));
                if (GameState.IsZone(r.Type)) lines.Add(ZoneCapacity(r));
                OfficeChecklist(lines);
            }
            if (r.Type is RoomType.Lab)
            {
                lines.Add(Loc.T("inspect_lab", _state.LabBenches, _state.CountOf(StaffRole.Researcher)));
                actions.Add((Loc.T("rp_tab_research"), () => OpenReputation(ReputationPanel.TabResearch), true));
            }
            if (r.Type == RoomType.Reception && _sim != null)
            {
                var spots = _sim.CheckInSpots(r);
                lines.Add(Loc.T("inspect_lobby", spots.Count(p => p.desk), _state.In(r, ObjKind.CheckInKiosk).Count(), _state.In(r, ObjKind.SpeedGate).Count(),
                    _sim.Agents.Count(a => a.Role == Role.Visitor && a.Phase is 4 or 5)));
            }
            if (r.Type is RoomType.Security or RoomType.Reception)
                actions.Add((Loc.T("rp_tab_security"), () => OpenReputation(ReputationPanel.TabSecurity), true));
            if (r.Type is RoomType.MeetMe or RoomType.Noc)
            {
                var net = _state.Net;
                lines.Add(r.Type == RoomType.MeetMe ? Loc.T("inspect_mmr", net.OdfPorts, net.OdfUsed, net.Cores, _state.CrossConnects) : net.Noc ? Loc.T("net_noc_on") : Loc.T("inspect_noc_needs_wall"));
                actions.Add((Loc.T("net_overview"), OpenNetwork, true));
            }
            var helpRoom = r.Type;
            actions.Add((Loc.T("help_more"), () => OpenHelp(helpRoom), true));
            _hud.Inspect(r.Type == RoomType.DataHall ? _state.HallTitle(r) : Loc.T(Catalog.Rooms[r.Type].NameKey), lines, actions, hallBody);
            return;
        }
        if (b != null)
        {
            var lines = new List<string>
            {
                $"{b.W} × {b.D} m · {Loc.T(b.Floors == 1 ? "hud_floors_one" : "hud_floors_n", b.Floors)}" + (b.Basement ? $" + {Loc.T("hud_floor_basement")}" : "") + $" · {Loc.T("facade_" + b.Facade.ToString().ToLowerInvariant())}",
                b.Stage == Stage.Done ? Loc.T("inspect_ready") : $"{Loc.T("stage_" + b.Stage.ToString().ToLowerInvariant())} · {Mathf.RoundToInt(GameState.Progress(b) * 100)}%",
            };
            if (b.Stage != Stage.Done) lines.Add(Loc.T("inspect_material", b.Material, GameState.MaterialNeed(b)));
            if (b.Raising) lines.Add(Loc.T("inspect_raising", Mathf.RoundToInt(GameState.RaiseProgress(b) * 100)));
            if (b.Kind == BuildingKind.Office) OfficeChecklist(lines);
            var bActions = new List<(string, Action, bool)>();
            if (b.Stage == Stage.Done && !_state.IsPlanned(b))
            {
                var tb = b;
                bActions.Add((b.Floors >= Catalog.MaxFloors ? Loc.T("action_add_level_max") : Loc.T("action_add_level", Ui.Money(GameState.LevelCost(b))),
                    () => Act(_state.AddLevel(tb)), _state.CanAddLevel(b) == null));
                // multi-site M4: lightning rods and flood barriers
                if (b.LightningRods || b.FloodGuard)
                    lines.Add("✓ " + string.Join(" · ", new[] { b.LightningRods ? Loc.T("insp_rods") : null, b.FloodGuard ? Loc.T("insp_guard") : null }.Where(x => x != null)));
                if (!b.LightningRods) bActions.Add((Loc.T("action_rods", Ui.Money(GameState.RodsCost(b))), () => Act(_state.Protect(tb, true)), _state.CanProtect(b, true) == null));
                if (!b.FloodGuard) bActions.Add((Loc.T("action_guard", Ui.Money(_state.GuardCost(b))), () => Act(_state.Protect(tb, false)), _state.CanProtect(b, false) == null));
            }
            _hud.Inspect(Loc.T(Catalog.Buildings[b.Kind].NameKey), lines, bActions);
            return;
        }
        _inspectCell = null;
        _hud.Inspect(null, null);
    }

    InteriorStyle StyleAfter(Room r, InteriorStyle s) { var was = r.Style; r.Style = s; var res = _state.StyleOf(r); r.Style = was; return res; }

    /// <summary>What a laid-out zone holds, in the places that count for the game (desks, seats, consoles, benches).</summary>
    string ZoneCapacity(Room r)
    {
        int N(params ObjKind[] k) => _state.In(r, k).Count();
        static string Cap(string key, int n) => Loc.N(key, n, n);
        return r.Type switch
        {
            RoomType.Office or RoomType.Executive => Cap("zone_cap_desks", N(ObjKind.Desk)),
            RoomType.Meeting or RoomType.Canteen => Cap("zone_cap_seats", N(ObjKind.Chair)),
            RoomType.Lounge => Cap("zone_cap_seats", N(ObjKind.Sofa) * 2 + N(ObjKind.Chair, ObjKind.Armchair)),
            RoomType.Noc or RoomType.Security => Cap("zone_cap_consoles", N(ObjKind.Desk)),
            RoomType.Soc => Cap("zone_cap_consoles", N(ObjKind.SocDesk)),
            RoomType.Lab => Cap("zone_cap_benches", N(ObjKind.LabBench)),
            RoomType.SupportFloor => Cap("zone_cap_desks", N(ObjKind.Desk)),
            RoomType.Gallery => Cap("zone_cap_view", _state.GallerySpots(r).Count),
            RoomType.BurnIn => Cap("zone_cap_burnin", N(ObjKind.BurnInRack) * HostingCatalog.BurnInSlots),
            RoomType.Refurbish => Cap("zone_cap_refurb", N(ObjKind.RefurbBench) * GameState.BenchPerDay),
            _ => "",
        } + " · " + Loc.T("zone_cap_area", r.Area);
    }

    /// <summary>The rooms the offices need, ticked off: what to build next is clear at a glance.</summary>
    void OfficeChecklist(List<string> lines)
    {
        lines.Add(Loc.T("office_needs"));
        foreach (var (key, have, need) in _state.OfficeNeeds)
        {
            var mark = need == 0 ? "·" : have >= need ? "✓" : "○";
            lines.Add($"{mark} {Loc.T(key)}  {have}/{(need == 0 ? "–" : need.ToString())}");
        }
        if (_state.AutoInterior) lines.Add(Loc.T("office_auto_note"));
    }

    // ---------------- dev helpers ----------------
    readonly System.Diagnostics.Stopwatch _swSim = new(), _swWorld = new();
    Bench.Sample _benchSample;

    /// <summary>--bench N [--bench-seconds S] [--bench-speed 1-4] [--bench-out file.json] [--plain-servers]: see <see cref="Bench"/>.</summary>
    async System.Threading.Tasks.Task RunBench(int racks, string[] args)
    {
        var si = Array.IndexOf(args, "--bench-seconds");
        var seconds = si >= 0 ? double.Parse(args[si + 1], System.Globalization.CultureInfo.InvariantCulture) : 8;
        var oi = Array.IndexOf(args, "--bench-out");
        // --plain-servers: a plain server shader, for the cloud's software GPU (see ServerFill.PlainShaders)
        World.ServerFill.PlainShaders = args.Contains("--plain-servers");
        Engine.MaxFps = 0;
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var s = Bench.Build(racks);
        var buildMs = Bench.Ms(sw);
        StartGame(s, false);
        var sp = Array.IndexOf(args, "--bench-speed");
        _speed = sp >= 0 ? Math.Clamp(int.Parse(args[sp + 1]), 1, HoursPerSecond.Length - 1) : 1;
        SetView(0, false);
        for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        // time a full rebuild of the 3D objects, as happens after placing a rack
        // time what placing one more rack costs (state change plus rebuilding the 3D world), as the player feels it
        Prof.On = true; Prof.Reset();
        sw.Restart(); s.AddObject(ObjKind.Rack, 67, 6, 0, 0); _world.Sync(0); var rebuildMs = Bench.Ms(sw);
        var placeProf = Prof.Report(1);
        Prof.Reset();
        sw.Restart(); s.Touch(); _world.Sync(0); var fullMs = Bench.Ms(sw);
        var touchProf = Prof.Report(1);
        Prof.Reset();
        sw.Restart(); s.Touch(false); _world.Sync(0); var stateMs = Bench.Ms(sw);
        var stateProf = Prof.Report(1);
        // a layout change outside the buildings: a strip of road painted next to the hall (paving and meadow redrawn)
        Prof.Reset();
        sw.Restart(); s.PaintSurface(s.PlotSize - 20, 10, 6, 30, Surface.Asphalt, out _); _world.Sync(0); var paintMs = Bench.Ms(sw);
        var paintProf = Prof.Report(1);
        Prof.On = false;
        // one rebuild of each overlay (they rebuild twice a second while shown)
        var overlay = new List<string>();
        Prof.On = true; Prof.Reset();
        foreach (var m in new[] { OverlayMode.Power, OverlayMode.Cooling, OverlayMode.Network })
        {
            _world.Overlay.Mode = m;
            sw.Restart(); _world.Overlay.Sync(s, 0); overlay.Add($"\"{m.ToString().ToLowerInvariant()}\": {Bench.Ms(sw):0}");
        }
        // the refresh every few seconds while an overlay is shown, with nothing built in between
        _world.Overlay.Mode = OverlayMode.Power; _world.Overlay.Sync(s, 0);
        Prof.Reset();
        _world.Overlay.Mode = OverlayMode.Power;
        sw.Restart(); _world.Overlay.Sync(s, 0); overlay.Add($"\"power_refresh\": {Bench.Ms(sw):0}");
        var overlayProf = Prof.Report(1);
        Prof.On = false;
        _world.Overlay.Mode = OverlayMode.None;
        var parts = new List<string>();
        var views = new (string name, float dist, Vector3 target)[]
        {
            ("overview", Math.Max(60, s.PlotSize * 0.9f), new Vector3(s.PlotSize / 2f, 0, s.PlotSize / 2f)),
            ("closeup", 14, new Vector3(20, 0, 12)),
        };
        foreach (var (name, dist, target) in views)
        {
            _cam.SetView(0.6f, 0.85f, dist, target);
            for (var i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            _benchSample = new Bench.Sample();
            Prof.On = true; Prof.Reset();
            var start = Time.GetTicksMsec();
            while (Time.GetTicksMsec() - start < seconds * 1000) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            parts.Add(_benchSample.Report(name));
            parts.Add($"\"{name}_sections\": {Prof.Report(_benchSample.Frame.Count + 1)}");
            parts.Add($"\"{name}_draw_calls\": {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)}, \"{name}_triangles\": {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)}, \"{name}_census\": {Bench.Census(_world)}");
            // the same view without sun shadows: how many of the draw calls are shadow passes
            _world.Sun.ShadowEnabled = false;
            for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            parts.Add($"\"{name}_draw_calls_no_shadow\": {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)}, \"{name}_shadow_census\": {Bench.Census(_world, true)}, \"{name}_shadow_meshes\": {Bench.Census(_world, true, true)}");
            _world.Sun.ShadowEnabled = true;
            Prof.On = false;
            _benchSample = null;
        }
        var live = s.Objects.Count(o => o.Kind == ObjKind.Rack);
        var json = $"{{\"racks\": {live}, \"state_build_ms\": {buildMs:0}, \"place_rack_ms\": {rebuildMs:0}, \"full_touch_ms\": {fullMs:0}, \"place_sections\": {placeProf}, \"touch_sections\": {touchProf}, \"state_touch_ms\": {stateMs:0}, \"state_sections\": {stateProf}, \"paint_road_ms\": {paintMs:0}, \"paint_sections\": {paintProf}, \"overlay_rebuild_ms\": {{{string.Join(", ", overlay)}}}, \"overlay_sections\": {overlayProf}, \"draw_calls\": {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)}, \"objects_in_frame\": {Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame)}, \"nodes\": {Performance.GetMonitor(Performance.Monitor.ObjectNodeCount)}, {string.Join(", ", parts)}}}";
        GD.Print(json);
        if (oi >= 0) System.IO.File.WriteAllText(args[oi + 1], json);
        GetTree().Quit();
    }
    /// <summary>--screenshot path [--in-game] [--interior] [--new-game] [--info] [--options TAB] [--company TAB] [--category cat_x] [--nl] [--hours N] [--driveway] [--curves] [--curvetool] [--gate] [--barrier] [--duct-demo [--ghost|--inspect]] [--vapor-demo] [--preset 0-3] [--cam yaw,pitch,dist,x,z]</summary>
    async System.Threading.Tasks.Task Screenshot(string path, string[] args)
    {
        if (args.Contains("--nl")) Loc.SetLanguage("nl");
        var hi = Array.IndexOf(args, "--hours");
        var hours = hi >= 0 ? double.Parse(args[hi + 1], System.Globalization.CultureInfo.InvariantCulture) : 6;
        if (args.Contains("--raise-demo"))
        {
            // playtest: an extra storey going up on a finished office, with the building inspector open on it
            var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
            var ob = g.AddBuilding(BuildingKind.Office, 6, 6, 18, 12, 1, Facade.Brick);
            g.AddDoor(DoorType.Double, 14, 18, 1, 0);
            g.Options.CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true };
            g.AddLevel(ob);
            g.UpdateInfra(GameState.LevelHours(ob) * 0.55);
            StartGame(g, false);
            _speed = 0;
            _cam.SetView(0.6f, 0.75f, 34, new Vector3(15, 3, 12));
            Inspect(new Vector2I(10, 10));
        }
        else if (args.Contains("--basement-demo"))
        {
            // playtest: a datacenter with a basement for the power plant; --tool shows the build option instead
            var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true, NoPowerLimit = true } });
            const int B = GameState.BasementFloor;
            g.AddBuilding(BuildingKind.Datacenter, 4, 4, 24, 16, 1, null, true);
            g.AddRoom(RoomType.DataHall, 4, 4, 16, 12, 0);
            g.AddRoom(RoomType.Transformer, 4, 4, 8, 6, B); g.AddRoom(RoomType.Switchgear, 12, 4, 6, 6, B); g.AddRoom(RoomType.UpsRoom, 18, 4, 10, 6, B);
            g.AddRoom(RoomType.Corridor, 4, 10, 24, 2, B);
            g.AddRoom(RoomType.Battery, 4, 12, 8, 8, B); g.AddRoom(RoomType.Storage, 12, 12, 8, 8, B);
            foreach (var x in new[] { 7, 14, 22 }) g.AddDoor(DoorType.Double, x, 10, 1, B);
            foreach (var x in new[] { 7, 15 }) g.AddDoor(DoorType.Double, x, 12, 1, B);
            foreach (var x in new[] { 5, 8 }) g.AddObject(ObjKind.Transformer, x, 6, 0, B);
            foreach (var x in new[] { 13, 15 }) g.AddObject(ObjKind.Switchgear, x, 5, 0, B);
            foreach (var x in new[] { 19, 22, 25 }) g.AddObject(ObjKind.Ups, x, 5, 0, B);
            foreach (var z in new[] { 7, 8 }) g.AddObject(ObjKind.Battery, 27, z, 1, B);   // lithium-ion cabinets beside the UPSs
            for (var x = 5; x <= 10; x += 2) for (var z = 14; z <= 18; z += 2) g.AddObject(ObjKind.Battery, x, z, 0, B);
            g.AddObject(ObjKind.Stairs, 22, 12, 1, 0);
            g.AddObject(ObjKind.Lift, 25, 17, 0, 0);
            g.AddDoor(DoorType.Double, 23, 20, 1, 0);
            StartGame(g, false);
            _speed = 0;
            if (args.Contains("--tool"))
            {
                SetView(0, true);
                _hud.OpenCategory("cat_buildings");
                _hud.Pick(new BuildItem(Mode.Building, (int)BuildingKind.Datacenter));
                _hud.TickBasement(true);
                _cam.SetView(0.5f, 0.9f, 40, new Vector3(16, 0, 12));
            }
            else
            {
                SetView(B, false);
                _cam.SetView(0.35f, 0.95f, 30, new Vector3(16, WorldView.Base(B), 12));
                if (args.Contains("--close")) _cam.SetView(0.6f, 0.7f, 13, new Vector3(10, WorldView.Base(B), 8));
            }
        }
        else if (args.Contains("--people-demo")) PeopleDemo(args);
        else if (args.Contains("--office-life"))
        {
            // office model: CEO's office, shared directors' room, open-plan offices with teams, meeting room and canteen (use with --time and --rush-hour)
            StartGame(Demo.Office(), false);
            SetView(0, false);
            _speed = 0;
        }
        else if (args.Contains("--zones-demo"))
        {
            // office zones: every type dragged along a corridor, each with its own door and a layout for its size;
            // --close looks into the team office, --inspect opens the team office inspector
            var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
            g.Options.Events = false;
            g.AddBuilding(BuildingKind.Office, 4, 6, 44, 24, 1);
            g.AddRoom(RoomType.Corridor, 4, 17, 44, 2, 0);
            var x = 4;
            foreach (var (t, w) in new[] { (RoomType.Office, 14), (RoomType.Executive, 6), (RoomType.Executive, 9), (RoomType.Meeting, 8), (RoomType.Lounge, 7) })
            { g.PlaceZoneDoors(g.AddRoom(t, x, 6, w, 11, 0)); x += w; }
            x = 4;
            foreach (var (t, w) in new[] { (RoomType.Canteen, 10), (RoomType.Noc, 9), (RoomType.Soc, 9), (RoomType.Security, 7), (RoomType.Lab, 9) })
            { g.PlaceZoneDoors(g.AddRoom(t, x, 19, w, 11, 0)); x += w; }
            g.AddDoor(DoorType.Double, 4, 17, 0, 0);
            StartGame(g, false);
            SetView(0, false);
            _speed = 0;
            _cam.SetView(0.25f, 1.05f, 44, new Vector3(26, 0, 18));
            if (args.Contains("--close")) _cam.SetView(0.5f, 0.8f, 16, new Vector3(11, 0, 12));
            // --glass: low along the corridor, at the glass fronts of the team office, directors' room and meeting room
            if (args.Contains("--glass")) _cam.SetView(0.35f, 0.42f, 13, new Vector3(22, 0.8f, 15));
            if (args.Contains("--inspect")) Inspect(new Vector2I(10, 10));
        }
        else if (args.Contains("--tour-demo")) TourDemo(args);
        else if (args.Contains("--lobby-demo"))
        {
            // the lobby at the main entrance: counter facing the doors, logo wall, kiosk, waiting corner, speed gates and a guard
            // podium in front of the door to the corridor; receptionists at their posts, visitors checking in, one passing a gate
            var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
            g.AddBuilding(BuildingKind.Office, 4, 4, 22, 14, 1);
            g.AddRoom(RoomType.Office, 4, 4, 11, 4, 0); g.AddRoom(RoomType.Meeting, 15, 4, 11, 4, 0);
            g.AddRoom(RoomType.Corridor, 4, 8, 22, 2, 0);
            g.AddRoom(RoomType.Lounge, 18, 10, 8, 8, 0);
            g.AddDoor(DoorType.Single, 8, 8, 1, 0); g.AddDoor(DoorType.Single, 19, 8, 1, 0); g.AddDoor(DoorType.Single, 21, 10, 1, 0);
            g.AddRoom(RoomType.Reception, 4, 10, 14, 8, 0);
            g.AddDoor(DoorType.BadgeDouble, 12, 10, 1, 0);
            g.AddDoor(DoorType.Double, 8, 18, 1, 0);
            g.PaintSurface(8, 18, 2, 6, Surface.Footpath, out _);
            StartGame(g, false);
            SetView(0, false);
            _speed = 0;
            var id = 991000;
            foreach (var (pt, i) in _sim.Posts(StaffRole.Receptionist).Select((p, i) => (p, i)))
                _sim.Agents.Add(new Agent { Id = id++, Role = Role.Staff, Staff = StaffRole.Receptionist, EmpId = 9100 + i, X = pt.x + 0.5, Z = pt.z + 0.5, Floor = pt.f, Heading = pt.heading, Phase = 2, AtPost = true });
            foreach (var pt in _sim.Posts(StaffRole.Guard).Take(1))
                _sim.Agents.Add(new Agent { Id = id++, Role = Role.Staff, Staff = StaffRole.Guard, EmpId = 9200, X = pt.x + 0.5, Z = pt.z + 0.5, Floor = pt.f, Heading = pt.heading, Phase = 2, AtPost = true });
            var lobby = g.Lobbies.First();
            foreach (var sp in _sim.CheckInSpots(lobby).Where(s => s.desk).Take(2))
                _sim.Agents.Add(new Agent { Id = id++, Role = Role.Visitor, X = sp.x + 0.5, Z = sp.z + 0.5, Heading = sp.heading, Phase = 5, Timer = 1 });
            if (g.In(lobby, ObjKind.SpeedGate).FirstOrDefault() is { } gate)
                _sim.Agents.Add(new Agent { Id = id++, Role = Role.Staff, Staff = StaffRole.Support, EmpId = 9300, X = gate.X + 0.5, Z = gate.Z + 0.6, Heading = Math.PI });
            _cam.SetView(0.35f, 1.0f, 24, new Vector3(13, 0, 12));
            if (args.Contains("--close")) _cam.SetView(0.55f, 0.72f, 12, new Vector3(11, 0, 13.5f));
        }
        else if (args.Contains("--office-demo"))
        {
            // playtest: an office building whose rooms the interior designer furnished by itself, in the three styles
            var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
            g.Staff.Add(new Employee { Id = 900, Name = "Helpdesk", Role = StaffRole.Helpdesk });
            g.AddBuilding(BuildingKind.Office, 4, 4, 20, 12, 1);
            g.AddRoom(RoomType.Executive, 4, 4, 6, 5, 0); g.AddRoom(RoomType.Office, 10, 4, 8, 5, 0); g.AddRoom(RoomType.Meeting, 18, 4, 6, 5, 0);
            g.AddRoom(RoomType.Corridor, 4, 9, 20, 2, 0);
            g.AddRoom(RoomType.Canteen, 4, 11, 8, 5, 0); g.AddRoom(RoomType.Lounge, 12, 11, 6, 5, 0); g.AddRoom(RoomType.Reception, 18, 11, 6, 5, 0);
            foreach (var x in new[] { 6, 13, 20 }) { g.AddDoor(DoorType.Single, x, 9, 1, 0); g.AddDoor(DoorType.Single, x + 1, 11, 1, 0); }
            g.AddDoor(DoorType.Double, 20, 16, 1, 0);
            StartGame(g, false);
            SetView(0, false);
            _speed = 0;
            _cam.SetView(0.35f, 1.05f, 26, new Vector3(14, 0, 10));
            if (args.Contains("--close")) _cam.SetView(0.5f, 0.75f, 11, new Vector3(9, 0, 6.5f));
            if (args.Contains("--doors"))
            {
                // two people stepping through doorways: their doors swing open, the others stay closed
                _sim.Agents.Add(new Agent { Id = 990001, Role = Role.Engineer, X = 13.5, Z = 9.2, Heading = 0 });
                _sim.Agents.Add(new Agent { Id = 990002, Role = Role.Staff, X = 20.5, Z = 8.6, Heading = Math.PI });
                _cam.SetView(0.45f, 0.62f, 13, new Vector3(16, 0, 9));
            }
            if (args.Contains("--badge-door"))
            {
                // first person: the office door gets a badge reader; with --badged the walker has just held up their pass
                g.SwapDoor(g.Doors.First(d => d.X == 13 && d.Z == 9), DoorType.Badge);
                _world.Invalidate();
            }
            if (args.Contains("--door-inspect"))
            {
                // doors changed on the spot: the front door gets a badge reader, the inspector shows a single door's swaps
                var front = g.Doors.First(d => d.Type == DoorType.Double);
                g.SwapDoor(front, DoorType.BadgeDouble);
                InspectDoor(g.Doors.First(d => d.X == 13 && d.Z == 9));
                _cam.SetView(0.45f, 0.75f, 15, new Vector3(16, 0, 11));
            }
        }
        else if (args.Contains("--rooms-demo"))
        {
            // rooms by walls and paint: a datacenter split by a solid and a glass wall, painted as hall, UPS room and MMR
            var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
            g.AddBuilding(BuildingKind.Datacenter, 4, 4, 24, 14, 1);
            g.AddWalls(0, 16, 4, 16, 18);
            g.AddWalls(0, 16, 11, 28, 11, glass: true);
            g.PaintRoom(RoomType.DataHall, 4, 4, 12, 14, 0, fill: true);
            g.PaintRoom(RoomType.UpsRoom, 16, 4, 12, 7, 0, fill: true);
            g.PaintRoom(RoomType.MeetMe, 16, 11, 12, 7, 0, fill: true);
            g.AddDoor(DoorType.BadgeDouble, 8, 18, 1, 0);
            g.AddDoor(DoorType.Single, 16, 7, 0, 0);
            g.AddDoor(DoorType.Badge, 16, 14, 0, 0);
            g.Touch(); g.RefreshRooms();
            for (var x = 6; x <= 13; x++) { g.AddObject(ObjKind.Rack, x, 8, 0, 0); g.AddObject(ObjKind.Rack, x, 12, 2, 0); }
            g.AddObject(ObjKind.Crah, 5, 16, 0, 0);
            g.AddObject(ObjKind.Ups, 19, 5, 0, 0); g.AddObject(ObjKind.Battery, 24, 6, 0, 0);
            g.AddObject(ObjKind.Odf, 20, 15, 0, 0);
            StartGame(g, false);
            SetView(0, false);
            _speed = 0;
            _cam.SetView(0.4f, 0.95f, 24, new Vector3(16, 0, 11));
            var mode = Array.IndexOf(args, "--rooms-demo") + 1 < args.Length ? args[Array.IndexOf(args, "--rooms-demo") + 1] : "";
            switch (mode)
            {
                case "wall":
                    _hud.OpenCategory("cat_rooms");
                    _hud.Pick(new BuildItem(Mode.Wall, 0));
                    _wallStart = new Vector2I(4, 15); _hoverPoint = new Vector2(16, 15);
                    UpdateGhost();
                    break;
                case "join":
                    // forgiving walls: the drag stops a metre short at both ends and is joined to the facade and the cross wall
                    _hud.OpenCategory("cat_rooms");
                    _hud.Pick(new BuildItem(Mode.Wall, 0));
                    _wallStart = new Vector2I(5, 15); _hoverPoint = new Vector2(15.1f, 15.3f);
                    UpdateGhost();
                    break;
                case "box":
                    // walls as a box: corner to corner in the hall's corner, only the two missing sides go up
                    _hud.OpenCategory("cat_rooms");
                    _hud.Pick(new BuildItem(Mode.Wall, 0));
                    _wallStart = new Vector2I(4, 4); _hoverPoint = new Vector2(10.1f, 7.1f);
                    UpdateGhost();
                    break;
                case "offer":
                    // the box is up and its door went in by itself
                    _hud.OpenCategory("cat_rooms");
                    _hud.Pick(new BuildItem(Mode.Wall, 0));
                    PlaceWall(new Vector2I(4, 4), new Vector2I(10, 7), new Vector2(10.1f, 7.1f));
                    _hoverPoint = new Vector2(10.1f, 7.1f);
                    UpdateGhost();
                    _cam.SetView(0.4f, 0.95f, 15, new Vector3(9, 0, 7));
                    break;
                case "door":
                    // forgiving doors: the cursor is half a metre off the wall, the door slides onto it and shows green
                    _hud.OpenCategory("cat_rooms");
                    _hud.Pick(new BuildItem(Mode.Door, (int)DoorType.Double));
                    _hoverPoint = new Vector2(15.4f, 9.8f);
                    UpdateGhost();
                    break;
                case "corridor":
                    // corridors are painted in a light green so they stand out from the pale floor of an empty building
                    g.AddBuilding(BuildingKind.Office, 4, 22, 24, 12, 1);
                    g.PaintRoom(RoomType.Corridor, 4, 27, 24, 2, 0);
                    g.Touch(true); g.RefreshRooms();
                    _hud.OpenCategory("cat_rooms");
                    _hud.Pick(new BuildItem(Mode.Room, (int)RoomType.Corridor));
                    _dragStart = new Vector2I(15, 22); _hoverCell = new Vector2I(16, 26);
                    UpdateGhost();
                    _cam.SetView(0.4f, 0.95f, 24, new Vector3(16, 0, 28));
                    break;
                case "paint":
                    _hud.OpenCategory("cat_rooms");
                    _hud.Pick(new BuildItem(Mode.Room, (int)RoomType.Battery));
                    _dragStart = new Vector2I(22, 5); _hoverCell = new Vector2I(26, 9);
                    UpdateGhost();
                    break;
                case "erase":
                    // the bulldozer shows in red what goes: here the whole UPS room with its equipment and walls
                    _hud.Pick(new BuildItem(Mode.Erase, args.Contains("--everything") ? (int)EraseKind.All : args.Contains("--wall") ? (int)EraseKind.Wall : (int)EraseKind.Room));
                    _dragStart = args.Contains("--wall") ? new Vector2I(15, 5) : new Vector2I(20, 6);
                    _hoverCell = args.Contains("--wall") ? new Vector2I(16, 10) : new Vector2I(22, 7);
                    UpdateGhost();
                    break;
                case "gap":
                    // a wall that stops short: the wall tool marks its loose end in amber
                    g.AddWalls(0, 4, 11, 12, 11);
                    _hud.OpenCategory("cat_rooms");
                    _hud.Pick(new BuildItem(Mode.Wall, 0));
                    _hoverPoint = new Vector2(13.4f, 13.2f);
                    UpdateGhost();
                    break;
                case "needs":
                    // build-bar help: the hall still misses a PDU and a hall switch, the bar frames them
                    Inspect(new Vector2I(10, 10));
                    _hud.OpenCategory(args.Contains("--power") ? "cat_power" : "cat_halls");
                    break;
                case "inspect":
                    Inspect(new Vector2I(22, 15));
                    _cam.SetView(0.7f, 0.8f, 15, new Vector3(20, 0, 13));
                    break;
            }
        }
        else if (args.Contains("--facade-demo"))
        {
            // building exteriors: an office in each facade (brick, precast concrete, curtain wall), a datacenter and a warehouse
            var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true, InstantBuild = true } });
            g.AddBuilding(BuildingKind.Office, 4, 6, 16, 10, 2, Facade.Brick);
            g.AddBuilding(BuildingKind.Office, 24, 6, 14, 10, 3, Facade.Concrete);
            g.AddBuilding(BuildingKind.Office, 42, 6, 16, 10, 4, Facade.Glass);
            g.AddBuilding(BuildingKind.Datacenter, 4, 24, 30, 14, 1);
            g.AddBuilding(BuildingKind.Warehouse, 40, 24, 16, 12, 1);
            g.AddDoor(DoorType.Double, 11, 16, 1, 0); g.AddDoor(DoorType.Double, 30, 16, 1, 0); g.AddDoor(DoorType.Double, 49, 16, 1, 0);
            g.AddDoor(DoorType.BadgeDouble, 10, 38, 1, 0); g.AddDoor(DoorType.Single, 26, 38, 1, 0);
            g.AddDoor(DoorType.Single, 44, 36, 1, 0);
            g.PaintSurface(0, 17, 62, 5, Surface.Asphalt, out _);
            g.PaintSurface(0, 39, 62, 4, Surface.Asphalt, out _);
            StartGame(g, false);
            SetView(0, true);
            _speed = 0;
            _cam.SetView(0.35f, 0.42f, 78, new Vector3(31, 0, 22));
            if (args.Contains("--close")) _cam.SetView(0.2f, 0.18f, 28, new Vector3(30, 4, 16));
            if (args.Contains("--dc")) _cam.SetView(-0.3f, 0.22f, 32, new Vector3(22, 2, 38));
        }
        else if (args.Contains("--site-demo"))
        {
            StartGame(SiteDemoGame(), false);
            SiteDemoView(args);
        }
        else if (args.Contains("--showcase"))
        {
            // playtest batch 1: a big building site with several cranes, an excavator, a parking lot with bays and the three trucks
            var g = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true } });
            g.AddBuilding(BuildingKind.Datacenter, 3, 3, 40, 30, 1);
            g.PaintSurface(46, 10, 5, g.PlotSize - 10, Surface.Asphalt, out _);
            g.PaintSurface(51, 14, 13, 12, Surface.Parking, out _);
            g.PaintSurface(51, 28, 11, 6, Surface.Parking, out _);
            StartGame(g, false);
            var loads = new[] { TruckLoad.Material, TruckLoad.Equipment, TruckLoad.Customer };
            for (var i = 0; i < loads.Length; i++)
            {
                var t = _world.Livery(Models.Truck(loads[i]), loads[i]);
                t.Position = new Vector3(48.5f, 0, 26 + i * 14);
                t.RotationDegrees = new Vector3(0, 180, 0);
                _world.AddChild(t);
            }
            // --lineup: one of each kind of person in a row on the parking lot, to judge the figures up close
            var people = new (Role role, int id, StaffRole staff)[]
            {
                (Role.Builder, 1, default), (Role.Fitter, 2, default), (Role.Engineer, 3, default), (Role.Visitor, 4, default), (Role.Visitor, 5, default),
                (Role.Visitor, 6, default), (Role.Staff, 7, StaffRole.Guard), (Role.Staff, 8, StaffRole.Cooling), (Role.Staff, 9, StaffRole.Canteen),
            };
            // --wardrobe N [--back]: a row of nine people per set to judge the clothes per role (people HD pass)
            var wardrobe = Array.IndexOf(args, "--wardrobe");
            if (wardrobe >= 0)
            {
                var set = wardrobe + 1 < args.Length && int.TryParse(args[wardrobe + 1], out var ws) ? ws : 0;
                const int ex = Simulation.ExecEmpBase;
                people = set switch
                {
                    1 => new (Role, int, StaffRole)[]
                    {
                        (Role.Staff, ex + (int)Exec.Ceo, StaffRole.Helpdesk), (Role.Staff, ex + (int)Exec.Cfo + 3, StaffRole.Helpdesk), (Role.Staff, ex + (int)Exec.Operations, StaffRole.Helpdesk),
                        (Role.Staff, Simulation.RepEmpBase + 1, StaffRole.Helpdesk), (Role.Staff, Simulation.TeamEmpBase + 12, StaffRole.Helpdesk), (Role.Staff, 31, StaffRole.Noc),
                        (Role.Staff, 32, StaffRole.Receptionist), (Role.Staff, 33, StaffRole.Guard), (Role.Staff, 34, StaffRole.Guard),
                    },
                    2 => new (Role, int, StaffRole)[]
                    {
                        (Role.Staff, 41, StaffRole.Cleaner), (Role.Staff, 42, StaffRole.Canteen), (Role.Staff, 43, StaffRole.Gardener), (Role.Visitor, 44, default), (Role.Visitor, 45, default),
                        (Role.Visitor, 48, default), (Role.Staff, 46, StaffRole.Support), (Role.Staff, 47, StaffRole.SocAnalyst), (Role.Staff, 49, StaffRole.Researcher),
                    },
                    _ => new (Role, int, StaffRole)[]
                    {
                        (Role.Builder, 21, default), (Role.Fitter, 22, default), (Role.Engineer, 23, default), (Role.Staff, 24, StaffRole.Electrical), (Role.Staff, 25, StaffRole.Cooling),
                        (Role.Staff, 26, StaffRole.NetworkEng), (Role.Staff, 27, StaffRole.FireSafety), (Role.Staff, 28, StaffRole.Logistics), (Role.Staff, 29, StaffRole.GeneratorTech),
                    },
                };
            }
            for (var i = 0; i < people.Length; i++)
            {
                var p = Models.Person(people[i].role, people[i].id, people[i].staff);
                p.Position = new Vector3(54 + i * 1.0f, 0, 20);
                if (wardrobe >= 0 && args.Contains("--back")) p.RotationDegrees = new Vector3(0, 180, 0);
                _world.AddChild(p);
                // a mix of poses: standing, walking, carrying a crate, pushing a trolley, holding a cable reel
                var pose = wardrobe >= 0 ? (i % 3 == 1 ? PersonPose.Walk : PersonPose.Idle)
                    : i switch { 0 => PersonPose.Carry, 2 => PersonPose.Reel, 4 => PersonPose.Push, 1 or 5 or 7 => PersonPose.Walk, _ => PersonPose.Idle };
                if (pose == PersonPose.Carry) p.GetNode<Node3D>("Crate").Visible = true;
                if (pose == PersonPose.Push) p.GetNode<Node3D>("Cart").Visible = true;
                if (pose == PersonPose.Reel) p.GetNode<Node3D>("ReelP").Visible = true;
                if (p is PersonFigure f) f.Animate(0.4 + i * 0.13, new Motion { Pose = pose, Speed = pose == PersonPose.Walk ? 1.2f : 0, Detail = true });
            }
            _cam.SetView(0.75f, 0.85f, 62, new Vector3(36, 0, 32));
            if (args.Contains("--close")) _cam.SetView(1.1f, 0.5f, 22, new Vector3(48.5f, 0, 42));
            if (args.Contains("--lineup") || wardrobe >= 0) _cam.SetView(0.05f, 0.22f, 7.5f, new Vector3(58, 0.9f, 20));
            // --faces [N]: close on the heads of person N and N+1 (from 0)
            var faces = Array.IndexOf(args, "--faces");
            if (faces >= 0)
            {
                var from = faces + 1 < args.Length && int.TryParse(args[faces + 1], out var fi) ? fi : 1;
                _cam.SetView(0.02f, 0.08f, 2.8f, new Vector3(54.5f + from, 1.6f, 20));
            }
            _speed = 0;
        }
        else if (args.Contains("--in-game") || args.Contains("--interior"))
        {
            StartGame(Demo.Build(), false);
            for (var i = 0; i < hours * 20; i++) _sim.Tick(0.05);
            if (args.Contains("--interior"))
            {
                SetView(0, false);
                _cam.SetView(0.35f, 0.8f, 30, new Vector3(22, 0, 28));
                Inspect(new Vector2I(16, 22));
                if (args.Contains("--corridor")) { foreach (var hr in _state.Rooms) hr.Containment = Containment.ColdCorridor; _state.Touch(); }
                if (args.Contains("--overlay-power")) SetOverlay(OverlayMode.Power);
                if (args.Contains("--overlay-cooling")) SetOverlay(OverlayMode.Cooling);
                if (args.Contains("--overlay-network")) SetOverlay(OverlayMode.Network);
            }
            else
            {
                _cam.SetView(0.62f, 0.78f, 78, new Vector3(30, 0, 34));
                Inspect(new Vector2I(44, 34));
                if (args.Contains("--driveway")) _cam.SetView(0.5f, 0.75f, 16, new Vector3(29.5f, 0, 64));
                if (args.Contains("--gate") || args.Contains("--barrier"))
                {
                    // run until a truck is at the gate (or barrier) and it is half open
                    var kind = args.Contains("--gate") ? ObjKind.SlidingGate : ObjKind.Barrier;
                    var g = _state.Objects.First(o => o.Kind == kind);
                    for (var i = 0; i < 4000; i++)
                    {
                        _sim.Tick(0.005);
                        if (_sim.GateOpen.TryGetValue(g.Id, out var v) && v > 0.45 && v < 0.75 && _sim.Agents.Any(a => a.Role == Role.Truck && a.Phase == 1)) break;
                    }
                    _cam.SetView(0.9f, 0.7f, 22, new Vector3(g.X + 1.5f, 0, g.Z + 1));
                }
                if (args.Contains("--curvetool"))
                {
                    // a curved road off the driveway and a winding footpath, plus one being drawn
                    _state.AddCurve(new CurvePath { Surface = Surface.Asphalt, Ax = 28, Az = 52.5, Cx = 11, Cz = 52.5, Bx = 11, Bz = 38, Width = 4 });
                    _state.AddCurve(new CurvePath { Surface = Surface.Footpath, Ax = 14, Az = 35, Cx = 5, Cz = 35, Bx = 6, Bz = 50, Width = 2 });
                    _state.AddCurve(new CurvePath { Surface = Surface.BikePath, Ax = 7, Az = 52, Cx = 8, Cz = 58.5, Bx = 16, Bz = 58.5, Width = 2 });
                    _hud.Pick(new BuildItem(Mode.Curve, (int)Surface.Asphalt));
                    _curveA = new Vector2(31, 38); _curveB = new Vector2(50, 30); _hoverPoint = new Vector2(48, 40);
                    UpdateGhost();
                    _cam.SetView(0.6f, 1.0f, 52, new Vector3(26, 0, 46));
                }
                if (args.Contains("--curves"))
                {
                    // a winding footpath and an L-shaped road to show the rounded edges
                    for (var i = 0; i < 8; i++) _state.PaintSurface(46 + i, 52 + i / 2, 2, 2, Surface.Footpath, out _);
                    _state.PaintSurface(40, 56, 3, 8, Surface.Asphalt, out _);
                    _state.PaintSurface(40, 53, 12, 3, Surface.Asphalt, out _);
                    _cam.SetView(0.6f, 0.85f, 26, new Vector3(46, 0, 57));
                }
            }
            _hud.Notify(Loc.T("msg_building_done", Loc.T("bld_office")), Brand.Ok);
            _hud.Notify(Loc.T("msg_first_rack_live"), Brand.Ok);
            UpdateGoals(); UpdateProjects();
            _speed = 0;
        }
        // --gallery a.glb,b.glb: models from assets/models in a row on an empty plot, to judge them in the game's light
        var gal = Array.IndexOf(args, "--gallery");
        if (gal >= 0 && gal + 1 < args.Length)
        {
            if (_state == null || !_playing) StartGame(GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true }), false);
            var x = 6f;
            foreach (var f in args[gal + 1].Split(','))
            {
                var mesh = Assets.Mesh(f, Foliage.ByName);
                if (mesh == null) continue;
                var w = Math.Max(mesh.GetAabb().Size.X, 1f);
                x += w / 2;
                _world.AddChild(new MeshInstance3D { Mesh = mesh, Position = new Vector3(x, 0, 20) });
                x += w / 2 + 1.5f;
            }
            _cam.SetView(0.25f, 0.4f, Math.Max(7, (x - 6) * 0.62f), new Vector3((6 + x) / 2, 1.2f, 20));
        }
        var cami = Array.IndexOf(args, "--cam");
        if (cami >= 0 && cami + 1 < args.Length)
        {
            // --cam yaw,pitch,distance,x,z
            var v = args[cami + 1].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            _cam.SetView(v[0], v[1], v[2], new Vector3(v[3], 0, v[4]));
        }
        // --road-demo: a new site with a 6 m road from the street, a bend and a narrow driveway
        if (args.Contains("--road-demo"))
        {
            var rs = GameState.New(new NewGameOptions());
            rs.Creative.UnlimitedMoney = true;
            rs.PaintSurface(28, 20, 6, rs.PlotSize - 20, Surface.Asphalt, out _);
            rs.PaintSurface(8, 20, 26, 6, Surface.Asphalt, out _);
            rs.PaintSurface(44, 30, 3, rs.PlotSize - 30, Surface.Asphalt, out _);
            StartGame(rs, false);
            _cam.SetView(0.5f, 0.9f, 55, new Vector3(30, 0, 38));
        }
        if (args.Contains("--drive-demo")) DriveDemo(args);
        if (args.Contains("--vehicle-demo")) VehicleDemo(args);
        // --drag-demo: an empty demo hall with a smart-drag rack block in progress
        if (args.Contains("--drag-demo"))
        {
            _state.Objects.RemoveAll(o => o.Kind == ObjKind.Rack); _state.Touch();
            _hud.Pick(new BuildItem(Mode.Row, (int)ObjKind.Rack));
            _dragStart = new Vector2I(12, 16); _hoverCell = new Vector2I(24, 30);
            UpdateGhost();
        }
        // --duct-demo [--ghost|--inspect]: the network view over the site with both cable entries and their main ducts;
        // --ghost draws a third route from a new entry on the west border, --inspect opens a duct in the inspector
        if (args.Contains("--duct-demo"))
        {
            SetView(0, true);
            _cam.SetView(0.62f, 0.95f, 82, new Vector3(34, 0, 36));
            SetOverlay(OverlayMode.Network);
            if (args.Contains("--ghost"))
            {
                var w = _state.AddObject(ObjKind.FiberPit, 0, 50, 0, 0);
                if (w != null) w.Status = ObjStatus.Live;
                _hud.Pick(new BuildItem(Mode.Duct, 7));
                _dragStart = new Vector2I(1, 50); _hoverCell = new Vector2I(7, 30);
                UpdateGhost();
            }
            if (args.Contains("--inspect") && _state.Ducts.Count > 0)
            {
                var c = _state.Ducts[0].Cells()[_state.Ducts[0].Length / 2];
                Inspect(new Vector2I(c.x, c.z));
            }
        }
        // --ghost-demo: one rack about to be placed, showing its front arrow and the aisles it needs
        var ghi = Array.IndexOf(args, "--ghost-demo");
        if (ghi >= 0 && ghi + 1 < args.Length)
        {
            var g = args[ghi + 1].Split(',').Select(int.Parse).ToArray();
            SetView(0, false);
            _state.Objects.RemoveAll(o => o.Kind == ObjKind.Rack && o.Z >= 30); _state.Touch();
            _hud.Pick(new BuildItem(Mode.Object, (int)ObjKind.Rack));
            _hoverCell = new Vector2I(g[0], g[1]);
            UpdateGhost();
            _cam.SetView(3.5f, 0.95f, 13, new Vector3(g[0], 0, g[1] - 1));
        }
        // --commute-demo: bike shed, bike racks and charging points by the parking, two loading bays, cyclists riding in
        if (args.Contains("--commute-demo"))
        {
            _state.AddObject(ObjKind.BikeShed, 17, 35, 0, 0);
            _state.AddObject(ObjKind.EvCharger, 43, 41, 3, 0);
            _state.AddObject(ObjKind.EvCharger, 43, 44, 3, 0);
            _state.AddDoor(DoorType.RollUp, 31, 34, 1, 0);
            for (var i = 0; i < 24; i++)
                _state.Staff.Add(new Employee { Id = 500 + i, Name = "Demo " + i, Role = StaffRole.Cleaner, Shift = _state.CurrentShift });
            foreach (var o in _state.Objects) o.Status = ObjStatus.Live;
            _state.Touch();
            for (var i = 0; i < 3; i++)
            {
                var p = Models.Person(Role.Staff, 600 + i, StaffRole.Support);
                var bike = new Node3D { Name = "Bike" };
                Assets.Place(bike, "made/" + WorldView.BikeModels[i] + ".glb", Vector3.Zero, 1, 0, Models.MadeMat);
                p.AddChild(bike);
                p.Position = new Vector3(28.6f + (i % 2) * 0.9f, 0, 46 + i * 3.2f);
                p.RotationDegrees = new Vector3(0, 180, 0);
                _world.AddChild(p);
                if (p is PersonFigure f) f.Animate(0.3 + i * 0.21, new Motion { Pose = PersonPose.Ride, Detail = true });
            }
            _speed = 0;
            _cam.SetView(0.9f, 0.75f, 30, new Vector3(28, 0, 40));
            if (args.Contains("--bikes")) _cam.SetView(0.5f, 0.6f, 9, new Vector3(19, 0, 36));
            if (args.Contains("--ev")) _cam.SetView(-0.9f, 0.7f, 14, new Vector3(41, 0, 43));
        }
        // --build-menu cat_x: open that build menu category (thumbnail screenshots)
        var bmi = Array.IndexOf(args, "--build-menu");
        if (bmi >= 0 && bmi + 1 < args.Length) _hud.OpenCategory(args[bmi + 1]);
        // --floor N: look at floor N with the roofs off (stairs and lifts screenshots)
        var fli = Array.IndexOf(args, "--floor");
        if (fli >= 0 && fli + 1 < args.Length) SetView(int.Parse(args[fli + 1]), false);
        // step 10: --time 2027-12-20T21:00 --weather snow|rain|storm|fog|cloudy|clear --snow 0..1 --walk x,z,floor,yaw,pitch --migration
        var tmi = Array.IndexOf(args, "--time");
        if (tmi >= 0 && tmi + 1 < args.Length) _state.Hours = (DateTime.Parse(args[tmi + 1], System.Globalization.CultureInfo.InvariantCulture) - GameState.Epoch).TotalHours;
        // --rush-hour H: run the site for H game hours from the --time given (people driving in, parking, walking to their desks)
        var rhi = Array.IndexOf(args, "--rush-hour");
        if (rhi >= 0 && rhi + 1 < args.Length && _sim != null)
        {
            if (_state.Staff.Count == 0)
            {
                // a day shift to bring in: technicians, cleaners and a helpdesk
                var roles = new[] { StaffRole.Cleaner, StaffRole.Support, StaffRole.RemoteHands, StaffRole.Electrical, StaffRole.Cooling, StaffRole.NetworkEng, StaffRole.Helpdesk, StaffRole.Logistics };
                for (var i = 0; i < 18; i++) _state.Staff.Add(new Employee { Id = 3000 + i * 7, Name = "Demo " + i, Role = roles[i % roles.Length], Shift = Shift.Day });
                if (args.Contains("--busy-park"))
                {
                    // a shift change on a site with a big car park and a two-lane driveway (the parking jam test's layout)
                    _state.PaintSurface(10, 38, 18, 16, Surface.Parking, out _);
                    _state.PaintSurface(10, 36, 18, 2, Surface.Asphalt, out _);
                    _state.PaintSurface(25, 34, 3, 26, Surface.Asphalt, out _);
                    for (var i = 0; i < 16; i++) _state.Staff.Add(new Employee { Id = 4000 + i * 7, Name = "Night " + i, Role = roles[i % roles.Length], Shift = Shift.Night });
                }
            }
            _sim.ResetCommute();
            for (var left = double.Parse(args[rhi + 1], System.Globalization.CultureInfo.InvariantCulture); left > 1e-9; left -= 0.05)
            {
                var step = Math.Min(0.05, left);
                _state.Hours += step;
                _sim.Tick(step);
            }
            _speed = 0;
            _cam.SetView(0.55f, 0.8f, 40, new Vector3(36, 0, 46));
            if (args.Contains("--close")) _cam.SetView(0.6f, 0.75f, 22, new Vector3(33, 0, 50));
            if (args.Contains("--busy-park")) _cam.SetView(0.7f, 0.85f, 30, new Vector3(22, 0, 48));
            if (args.Contains("--desks")) { SetView(0, false); _cam.SetView(0.3f, 0.95f, 20, new Vector3(45, 0, 19)); }
        }
        if (args.Contains("--office-life"))
        {
            SetView(0, false);
            _cam.SetView(0.3f, 1.0f, 30, new Vector3(19, 0, 12));
            if (args.Contains("--close")) _cam.SetView(0.45f, 0.8f, 14, new Vector3(19, 0, 15));
        }
        var wxi = Array.IndexOf(args, "--weather");
        if (wxi >= 0 && wxi + 1 < args.Length) _world.ForceWeather = Enum.Parse<WeatherKind>(args[wxi + 1], true);
        var sni = Array.IndexOf(args, "--snow");
        if (sni >= 0 && sni + 1 < args.Length) _world.ForceSnow = double.Parse(args[sni + 1], System.Globalization.CultureInfo.InvariantCulture);
        _world.SnapFrames = 100000;
        if (args.Contains("--migration")) MigrationDemo(args.Contains("--movers"));
        if (args.Contains("--cables")) CableDemo(args.Contains("--at-work"));
        var pri = Array.IndexOf(args, "--preset");
        if (pri >= 0 && pri + 1 < args.Length)
        {
            // graphics preset for this run only (0 performance .. 3 ultra); not saved
            OptionsDialog.ApplyPreset(AppSettings.Instance, int.Parse(args[pri + 1]));
            _world.ApplyEffects(AppSettings.Instance);
        }
        if (args.Contains("--vapor-demo") && _state != null)
        {
            // two cooling towers next to the chillers on the datacenter roof, running, so the vapour plumes show
            foreach (var x in new[] { 24, 28 })
                if (_state.AddObject(ObjKind.CoolingTower, x, 16, 0, GameState.RoofFloor) is { } ct) ct.Status = ObjStatus.Live;
            _state.Touch();
        }
        // --fence-demo: close-up of the main gate (sliding gate, access pillar, personnel gate) with chain-link and
        // weld-mesh runs and street lamps, for the night-and-weather and fence HD screenshots
        if (args.Contains("--fence-demo") && _state != null)
        {
            _state.AddObject(ObjKind.PedGate, 22, 60, 0, 0);
            _state.PlaceFence(14, 50, 7, 6, FenceType.Mesh, out _);
            _state.PlaceFence(4, 44, 8, 7, FenceType.Welded, out _);
            foreach (var x in new[] { 20, 33 }) _state.AddObject(ObjKind.LampPost, x, 58, 0, 0);
            _state.Touch();
            _cam.SetView(0.55f, 0.32f, 17, new Vector3(25, 1, 59));
            if (args.Contains("--close")) _cam.SetView(-0.45f, 0.2f, 7.5f, new Vector3(21.5f, 1.2f, 60));
        }
        var cli0 = Array.IndexOf(args, "--clip");
        if (args.Contains("--cooling-demo") && _state != null) CoolingDemo();
        if (args.Contains("--dock-demo") && _state != null) DockDemo(args);
        if (args.Contains("--no-ui") && cli0 < 0) _ui.Visible = false;
        var gdi = Array.IndexOf(args, "--genset-demo");
        if (gdi >= 0 && _state != null)
        {
            // --genset-demo [seconds after the start]: a city power cut with the generators running and their smoke in the air
            var secs = gdi + 1 < args.Length && float.TryParse(args[gdi + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var gs) ? gs : 2.5f;
            foreach (var g in _state.Objects.Where(o => o.Kind is ObjKind.Generator or ObjKind.Switchgear or ObjKind.Transformer)) g.Status = ObjStatus.Live;
            _state.Options.Events = false;
            _state.StartEvent(EventKind.CityOutage, 6);
            _world.SmokeDemo(secs);
            _state.Touch();
        }
        if (args.Contains("--mmr-demo"))
        {
            // the demo MMR frames face the walls; turn them round so a walk shows the patch fields and router cards
            foreach (var o in _state.Objects.Where(o => o.Kind is ObjKind.Odf or ObjKind.CoreRouter or ObjKind.DistSwitch))
                o.Rot = o.Kind == ObjKind.CoreRouter ? 1 : 2;
            foreach (var o in _state.Objects.Where(o => o.Kind is ObjKind.Odf or ObjKind.CoreRouter or ObjKind.DistSwitch or ObjKind.Rack))
                o.Status = ObjStatus.Live;
            _state.Touch();
        }
        if (args.Contains("--walls-demo"))
        {
            // control rooms upstairs in the demo office: a security room with its video wall and a SOC with an analyst desk
            _state.Rooms.RemoveAll(r => r.Type == RoomType.Lab && r.Floor == 1);
            _state.Objects.RemoveAll(o => o.Kind == ObjKind.LabBench && o.Floor == 1);
            _state.AddRoom(RoomType.Security, 46, 12, 8, 8, 1);
            _state.AddRoom(RoomType.Soc, 38, 20, 8, 6, 1);
            _state.AddObject(ObjKind.SecurityWall, 49, 12, 0, 1);
            _state.AddObject(ObjKind.SocDesk, 40, 22, 0, 1);
            foreach (var r in _state.Rooms) if (r.Floor == 1) r.Stage = Stage.Done;
            foreach (var o in _state.Objects.Where(o => o.Floor == 1)) o.Status = ObjStatus.Live;
            _state.Touch();
        }
        var wki = Array.IndexOf(args, "--walk");
        if (wki >= 0 && wki + 1 < args.Length)
        {
            var v = args[wki + 1].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            SetView((int)v[2], v[2] < 0.5f);
            _cam.SetView(v[3], 0.8f, 20, new Vector3(v[0], 0, v[1]));
            StartWalk();
            _fp.Yaw = v[3]; _fp.Pitch = v.Length > 4 ? v[4] : -0.1f;
            if (args.Contains("--badged")) { _world.Sync(0); _world.Badge(_fp.Feet, _fp.Floor); }
        }
        // --inspect-demo [card|fault|thermal|locked]: round Z3, rack inspection in first person
        if (args.Contains("--inspect-demo") && _state != null) InspectDemo(args);
        if (args.Contains("--rack-closeup") && _state != null)
        {
            // first person in front of a rack that stands with its front door open (cold aisle side), looking at the servers
            var open = _state.Objects.FirstOrDefault(o => o.Kind == ObjKind.Rack && o.Rot == 0 && o.Status == ObjStatus.Live && World.RackRenderer.DoorOpen(o.Id))
                ?? _state.Objects.First(o => o.Kind == ObjKind.Rack && o.Rot == 0);
            SetView(open.Floor, open.Floor == 0);
            _cam.SetView(0.6f, 0.8f, 20, new Vector3(open.X + 1.5f, 0, open.Z + 1.5f));
            StartWalk();
            _fp.Position = new Vector3(open.X + 1.35f, _fp.Position.Y, open.Z + 1.6f);
            _fp.Yaw = 0.62f; _fp.Pitch = -0.14f;
        }
        if (args.Contains("--staff-demo"))
        {
            // a few days of automatic hiring, then a broken CRAH with a technician on the way and a city power cut
            _state.Hours = Math.Floor(_state.Hours / 24) * 24 + 33;
                        for (var d = 0; d < 3; d++) _state.Advance(24);
            _state.Support247 = true; _state.Noc247 = true; _state.Advance(24);
            var crah = _state.Objects.First(o => o.Kind == ObjKind.Crah);
            if (!args.Contains("--no-break")) { crah.Wear = 0; _state.Break(crah); var ups = _state.Objects.First(o => o.Kind == ObjKind.Ups); _state.Break(ups); }
            if (!args.Contains("--no-outage")) _state.StartEvent(EventKind.CityOutage, 5);
            foreach (var o in _state.Objects.Where(o => Staffing.Breaks(o.Kind)).Take(12)) o.Wear = 55;
            _state.Advance(0.5);
            for (var i = 0; i < 60; i++) _sim.Tick(0.05);
            if (args.Contains("--interior")) { _cam.SetView(0.35f, 0.75f, 22, new Vector3((float)crah.X, 0, (float)crah.Z + 2)); Inspect(new Vector2I(crah.X, crah.Z)); }
        }
        if (args.Contains("--rep-demo")) RepDemo();
        if (args.Contains("--growth-demo")) GrowthDemo();
        if (args.Contains("--hosting-demo"))
        {
            HostingDemo(args.Contains("--hosting-hall"));
            // hosting phase D: --hosting-event Viral|Miner|DnsIntern|Oops|RivalDown puts an event on the overview,
            // --host-vans x[,x..] puts the hosting company's vans on the public road
            var hev = Array.IndexOf(args, "--hosting-event");
            if (hev >= 0 && hev + 1 < args.Length && Enum.TryParse<HostEventKind>(args[hev + 1], out var hk)) { _state.TriggerHostEvent(hk, 3); _state.ClearNotes(); }
            var hvi = Array.IndexOf(args, "--host-vans");
            if (hvi >= 0 && hvi + 1 < args.Length)
                foreach (var (x, i) in args[hvi + 1].Split(',').Select((v, i) => (float.Parse(v, System.Globalization.CultureInfo.InvariantCulture), i))) _world.DemoVan(x, i % 2 == 0);
            if (args.Contains("--overlay-network")) SetOverlay(OverlayMode.Network);
            // the demo resets the camera: --cam yaw,pitch,distance,x,z wins again
            var hci = Array.IndexOf(args, "--cam");
            if (hci >= 0 && hci + 1 < args.Length)
            {
                var v = args[hci + 1].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                _cam.SetView(v[0], v[1], v[2], new Vector3(v[3], 0, v[4]));
            }
        }
        if (args.Contains("--progress-demo")) await ProgressDemo();
        var wdi = Array.IndexOf(args, "--weekly-demo");
        if (wdi >= 0 && _state != null) WeeklyDemo(wdi + 1 < args.Length ? args[wdi + 1] : "panel");
        if (args.Contains("--photo")) StartPhoto();
        if (args.Contains("--award-demo")) AwardDemo(args.Contains("--close"));
        if (args.Contains("--plan-demo")) PlanDemo();
        var bpi = Array.IndexOf(args, "--blueprint-demo");
        if (bpi >= 0) BlueprintDemo(bpi + 1 < args.Length && !args[bpi + 1].StartsWith("--") ? args[bpi + 1] : "");
        var bdi = Array.IndexOf(args, "--brand-demo");
        if (bdi >= 0)
        {
            // step 11 round 3: a company logo; "facade" or "racks" frames it in the world
            _state.Logo = new CompanyLogo { Shape = 2, Primary = "#38c6f4", Secondary = "#111d2b" };
            _state.Touch();
            var mode = bdi + 1 < args.Length ? args[bdi + 1] : "";
            if (mode == "facade") _cam.SetView(0.25f, 0.3f, 20, new Vector3(14, 3f, 34));
            if (mode == "racks") { SetView(0, false); _cam.SetView(0.5f, 0.55f, 8, new Vector3(16, 1.2f, 22)); }
        }
        var tui = Array.IndexOf(args, "--tutorial");
        if (tui >= 0)
        {
            StartNew(new NewGameOptions { Tutorial = true, GridQueue = true });
            var skip = tui + 1 < args.Length && int.TryParse(args[tui + 1], out var n) ? n : 0;
            if (skip > 0) _state.TutorialSkipped.Add(Tutorial.Welcome);
            for (var i = 1; i < skip; i++) _state.TutorialSkipped.Add(Tutorial.Steps[i - 1].Goal);
            UpdateGoals(); _coach?.Refresh();
        }
        var gri = Array.IndexOf(args, "--growth");
        if (gri >= 0 && gri + 1 < args.Length) { _playing = true; OpenGrowth(int.Parse(args[gri + 1])); }
        var rpi = Array.IndexOf(args, "--reputation");
        if (rpi >= 0 && rpi + 1 < args.Length) { _playing = true; OpenReputation(int.Parse(args[rpi + 1])); }
        var sti = Array.IndexOf(args, "--staff");
        if (sti >= 0 && sti + 1 < args.Length) { _playing = true; OpenStaff(int.Parse(args[sti + 1])); }
        if (args.Contains("--new-game")) _ui.AddChild(new NewGameDialog(_ => { }));
        if (args.Contains("--start-new")) StartNew(new NewGameOptions());
        var ci = Array.IndexOf(args, "--category");
        if (ci >= 0 && ci + 1 < args.Length) _hud?.ShowCategory(args[ci + 1]);
        if (args.Contains("--info")) OpenInfo();
        // --help-page DataHall|redundancy|...: the in-game help on a room or a topic
        var hpi = Array.IndexOf(args, "--help-page");
        if (hpi >= 0 && hpi + 1 < args.Length)
        {
            if (Enum.TryParse<RoomType>(args[hpi + 1], out var hr)) OpenHelp(hr);
            else OpenHelp(topic: args[hpi + 1]);
        }
        var oi = Array.IndexOf(args, "--options");
        if (oi >= 0) OpenOptions(oi + 1 < args.Length && int.TryParse(args[oi + 1], out var tab) ? tab : 0);
        if (args.Contains("--power")) { _playing = true; OpenPower(); }
        if (args.Contains("--network")) { _playing = true; OpenNetwork(); }
        // --pit-link: what a click on a pit line in the network screen does (screenshots)
        if (args.Contains("--pit-link") && _state != null) ShowObject(_state.Objects.LastOrDefault(o => o.Kind == ObjKind.FiberPit));
        // --power-tree [msb|ups|pdu]: the power tree with that kind of device selected
        var pti = Array.IndexOf(args, "--power-tree");
        if (pti >= 0 && _state != null)
        {
            _playing = true;
            var what = pti + 1 < args.Length ? args[pti + 1] : "msb";
            var pick = _state.Objects.Where(o => what == "pdu" ? Catalog.IsPdu(o.Kind) : o.Kind == (what == "ups" ? ObjKind.Ups : ObjKind.Switchgear)).OrderBy(o => o.Id).FirstOrDefault();
            OpenPowerTree(pick);
        }
        // --hall-clients: keep the first hall for banks and government and the second for AI companies (screenshots)
        if (args.Contains("--hall-clients") && _state != null)
        {
            var hs = _state.Rooms.Where(r => r.Type == RoomType.DataHall).ToList();
            if (hs.Count > 0) _state.SetHallClients(hs[0], new[] { CustomerType.Bank, CustomerType.Government });
            if (hs.Count > 1) _state.SetHallClients(hs[1], new[] { CustomerType.Ai });
        }
        // --hall-names: name the halls and rent the first one whole to a customer (sketch board 7 screenshots)
        if (args.Contains("--hall-names") && _state != null) HallNamesDemo();
        // --outage-demo: the demo hall loses its busbar and most PDUs and switches, so warnings show their cause and fix
        if (args.Contains("--outage-demo") && _state != null)
        {
            foreach (var h in _state.Rooms.Where(r => r.Type == RoomType.DataHall)) h.Busbar = false;
            var pdus = _state.Objects.Where(o => Catalog.IsPdu(o.Kind)).OrderBy(o => o.Id).ToList();
            if (pdus.Count > 0) { pdus[0].Kind = ObjKind.Pdu300; _state.Objects.RemoveAll(o => Catalog.IsPdu(o.Kind) && o != pdus[0]); }
            var edges = _state.Objects.Where(o => Catalog.IsHallSwitch(o.Kind)).OrderBy(o => o.Id).ToList();
            if (edges.Count > 0) { edges[^1].Kind = ObjKind.EdgeSwitch24; _state.Objects.RemoveAll(o => Catalog.IsHallSwitch(o.Kind) && o != edges[^1]); }
            _state.Touch();
            _world.Build(_state, _sim);
            _outagesSeen.Clear(); _outagesPrimed = true;
            CheckOutages();
            // --outage-fix: press the fix of the first warning (camera jump, hall inspector, tool in hand)
            if (args.Contains("--outage-fix")) { _playing = true; FixOutage(Outages.For(_state).FirstOrDefault()); }
        }
        // --toast-demo: a burst of notes, so grouped toasts ("+2 more"), colours and clickable places show
        if (args.Contains("--toast-demo") && _state != null)
        {
            var hall = _state.Rooms.First(r => r.Type == RoomType.DataHall);
            foreach (var o in _state.Objects.Where(o => o.Kind == ObjKind.Crah).Take(3)) _state.Note("msg_fault", o.Def.NameKey, NotePlace.Of(o));
            _state.Notes.Add(("msg_cooling_short", null));
            _state.Note("msg_hall_hot", null, NotePlace.Of(hall));
        }
        // --energy-demo: solar fields, wind turbines and batteries, 45 measured days and the green label (screenshots)
        if (args.Contains("--energy-demo") && _state != null) EnergyDemo(_state);
        if (args.Contains("--env-demo")) EnvDemo(args.Contains("--close"));
        if (args.Contains("--outdoor-demo")) OutdoorDemo(args.Contains("--close") ? 1 : args.Contains("--gate") ? 2 : args.Contains("--seats") ? 3 : args.Contains("--yard") ? 4 : args.Contains("--trees") ? 5 : 0);
        // these demos set their own summer afternoon: --time still wins (winter trees, night)
        if ((args.Contains("--env-demo") || args.Contains("--outdoor-demo")) && tmi >= 0 && tmi + 1 < args.Length)
            _state.Hours = (DateTime.Parse(args[tmi + 1], System.Globalization.CultureInfo.InvariantCulture) - GameState.Epoch).TotalHours;
        if (args.Contains("--nettree-demo") && _state != null)
        {
            // network tree: without the spine the demo hall runs on two Edge 48s, not every rack gets a B port
            _state.Objects.RemoveAll(o => o.Kind == ObjKind.Spine);
            _state.Touch();
        }
        // --hall-demo [--upgrades]: click on the demo's data hall and show the hall card (infra sketch board 6)
        if (args.Contains("--hall-demo") && _state != null)
        {
            _playing = true;
            var hall = _state.Rooms.Where(r => r.Type == RoomType.DataHall).OrderByDescending(r => _state.Objects.Count(o => o.Kind == ObjKind.Rack && o.Floor == r.Floor && r.Contains(o.X, o.Z))).FirstOrDefault();
            if (hall != null)
            {
                HallCard.Tab = args.Contains("--upgrades") ? HallCard.TabUpgrades : HallCard.TabCapacity;
                SetView(hall.Floor, false);
                var free = Enumerable.Range(hall.X, hall.W).SelectMany(x => Enumerable.Range(hall.Z, hall.D).Select(z => new Vector2I(x, z)))
                    .FirstOrDefault(c => hall.Contains(c.X, c.Y) && _state.ObjectAt(c.X, c.Y, hall.Floor) == null);
                _cam.SetView(0.6f, 0.95f, Math.Max(hall.W, hall.D) * 1.3f, new Vector3(hall.X + hall.W / 2f - 4, WorldView.Base(hall.Floor), hall.Z + hall.D / 2f));
                Inspect(free);
            }
        }
        // --campus-demo [map|growth|switched]: multi-site M1/M2, a second campus in Frankfurt being built (tabs, region map, Growth › Locations);
        // --map-city <id> and --map-plot <id> open the map on a city or plot, --map-layers plots,power,fiber,rivals picks the layers, --map-hour H sets the clock
        if (args.Contains("--campus-demo") && _state != null) CampusDemo(args);
        // --backbone-demo [map|card|plan|contracts|mmr|post]: multi-site M3, the backbone between campuses and geo contracts
        if (args.Contains("--backbone-demo") && _state != null) BackboneDemo(args);
        // --disaster-demo [flood|lightning|fire|gas|drill|map|panel]: multi-site M4, disasters and the DR test
        if (args.Contains("--disaster-demo") && _state != null) DisasterDemo(args);
        // --audit-demo [card|plaque]: round Z1, the inspector's red flags and the findings card; --tour-demo is a new site (above)
        if (args.Contains("--audit-demo") && _state != null) AuditDemo(args);
        // --heat-demo [panel|map] and --lifecycle-demo [panel|racks|ewaste|pickup]: round Z2, waste heat and the server lifecycle
        if (args.Contains("--heat-demo") && _state != null) HeatDemo(args);
        if (args.Contains("--lifecycle-demo") && _state != null) LifecycleDemo(args);
        // --bms-demo: a second datacenter with three more halls in different states, then building management (infra sketch board 9)
        if (args.Contains("--bms-demo") && _state != null)
        {
            _playing = true;
            var st = _state;
            st.Money += 40_000_000;
            Building dc = null;
            st.Grow(st.PlotSize + 20);
            CheckLand();
            for (var z = 2; z < st.PlotSize - 14 && dc == null; z++)
                for (var x = 2; x < st.PlotSize - 30 && dc == null; x++)
                    dc = st.AddBuilding(BuildingKind.Datacenter, x, z, 30, 14, 2);
            GD.Print(dc == null ? "bms-demo: no room for a second datacenter" : $"bms-demo: datacenter at {dc.X},{dc.Z}");
            if (dc != null)
            {
                dc.Stage = Stage.Done;
                PlacedObject Raw(ObjKind k, int x, int z, int f = 0) { var o = new PlacedObject { Id = st.NextId++, Kind = k, X = x, Z = z, Floor = f, Status = ObjStatus.Live }; if (Catalog.HasFeed(k)) o.Feed = st.NextFeed(o); st.Objects.Add(o); return o; }
                var south = st.AddRoom(RoomType.DataHall, dc.X, dc.Z, 15, 14, 0);
                var cage = st.AddRoom(RoomType.DataHall, dc.X + 15, dc.Z, 15, 14, 0);
                var east = st.AddRoom(RoomType.DataHall, dc.X, dc.Z, 15, 14, 1);
                if (south != null && cage != null)
                {
                    south.Stage = cage.Stage = Stage.Done;
                    south.Name = "South"; cage.Name = "Cages"; cage.Zone = HallZone.Cage;
                    for (var i = 0; i < 24; i++) Raw(ObjKind.Rack, south.X + 2 + i % 12, south.Z + 4 + i / 12 * 4);
                    Raw(ObjKind.Pdu300, south.X, south.Z + 1); Raw(ObjKind.EdgeSwitch48, south.X, south.Z + 3); Raw(ObjKind.Crah, south.X + 14, south.Z + 2);
                    for (var i = 0; i < 16; i++) Raw(ObjKind.Rack, cage.X + 3 + i % 8, cage.Z + 4 + i / 8 * 4);
                    Raw(ObjKind.Pdu, cage.X, cage.Z + 1); Raw(ObjKind.Pdu, cage.X, cage.Z + 2);
                    Raw(ObjKind.EdgeSwitch24, cage.X, cage.Z + 4); Raw(ObjKind.EdgeSwitch24, cage.X, cage.Z + 5);
                    Raw(ObjKind.Crah, cage.X + 14, cage.Z + 2); Raw(ObjKind.Crah, cage.X + 14, cage.Z + 5);
                    cage.Containment = Containment.HotCold;
                    BuildingPanelSelect(south, cage);
                }
                if (east != null) { east.Name = "East"; east.Stage = Stage.Walls; }
                st.Touch();
                _world.Build(st, _sim);
            }
            var main = st.Rooms.FirstOrDefault(r => r.Type == RoomType.DataHall);
            if (main != null && string.IsNullOrEmpty(main.Name)) main.Name = "North";
            OpenPanel(PanelKind.Building, 0);
        }
        var coi = Array.IndexOf(args, "--company");
        if (coi >= 0 && coi + 1 < args.Length) { _playing = true; OpenCompany(int.Parse(args[coi + 1])); }
        var seci = Array.IndexOf(args, "--section");
        if (seci >= 0 && seci + 1 < args.Length)
        {
            _playing = true;
            var parts = args[seci + 1].Split(',');
            OpenSectionTab(int.Parse(parts[0]), parts.Length > 1 ? int.Parse(parts[1]) : 0);
        }
        if (args.Contains("--goals-open")) _hud?.ToggleGoals();
        if (args.Contains("--scroll-probe")) _ = ScrollProbe();
        if (args.Contains("--overlay-network") && !args.Contains("--interior")) { SetOverlay(OverlayMode.Network); _cam.SetView(0.62f, 0.9f, 70, new Vector3(30, 0, 40)); }
        // --quick-shot: only the last frames are drawn, which is several times faster without a real GPU (use with Godot's --fixed-fps 30)
        var quick = args.Contains("--quick-shot");
        if (quick) RenderingServer.RenderLoopEnabled = false;
        for (var i = 0; i < 50; i++)
        {
            if (quick && i == 42) RenderingServer.RenderLoopEnabled = true;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (args.Contains("--new-game"))
        {
            // show the creative switches
            var dlg = _ui.GetChildren().OfType<NewGameDialog>().FirstOrDefault();
            var btn = FindButton(dlg, "new_mode_creative");
            if (btn != null) { btn.ButtonPressed = true; btn.EmitSignal(BaseButton.SignalName.Toggled, true); }
            for (var i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        // --clip N: N frames of the game running at speed 1 instead of one picture (path_000.png ...); use with Godot's --fixed-fps
        var cli = Array.IndexOf(args, "--clip");
        if (cli >= 0 && cli + 1 < args.Length && _state != null)
        {
            _playing = true; _speed = 1;
            if (args.Contains("--no-ui")) _ui.Visible = false;
            var cci = Array.IndexOf(args, "--cam");
            if (cci >= 0 && cci + 1 < args.Length)
            {
                var v = args[cci + 1].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                _cam.SetView(v[0], v[1], v[2], new Vector3(v[3], 0, v[4]));
            }
            var stem = path.EndsWith(".png") ? path[..^4] : path;
            for (var i = 0; i < int.Parse(args[cli + 1]); i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                GetViewport().GetTexture().GetImage().SavePng($"{stem}_{i:000}.png");
            }
            GetTree().Quit();
            return;
        }
        GD.Print($"screenshot {path}: {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} draw calls, {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)} triangles");
        GetViewport().GetTexture().GetImage().SavePng(path);
        GetTree().Quit();
    }

    /// <summary>Screenshot setup for own energy: generation on free ground, 45 days measured, nominated and labelled.</summary>
    void EnergyDemo(GameState s)
    {
        int Place(ObjKind k, int count, int step)
        {
            var n = 0;
            for (var z = 2; z < s.PlotSize - 2 && n < count; z += step)
                for (var x = 2; x < s.PlotSize - 2 && n < count; x += step)
                    if (s.AddObject(k, x, z, 0, 0) is { } o) { o.Status = ObjStatus.Live; n++; }
            return n;
        }
        Place(ObjKind.WindTurbine, 8, 5);
        Place(ObjKind.BatteryContainer, 2, 4);
        Place(ObjKind.SolarPanel, 60, 2);
        s.Touch();
        s.BatteryUse = BatteryMode.Own;
        var today = (int)s.Day;
        s.EnergyLog.Clear();
        for (var d = Math.Max(1, today - 44); d <= today; d++) { s.SimulateEnergyDay(d); s.GreenDay(d); }
        if (s.Cert(CertKind.Green) == null) s.Certs.Add(new Certificate { Kind = CertKind.Green, Valid = true, IssuedDay = s.Day - 10, ExpiresDay = s.Day + 1085, CheckDay = s.Day + 355 });
        _world.Build(s, _sim);
    }

    /// <summary>
    /// Screenshot setup for the HD environment pass: the corner of a new site at the street with a level 2 grid station,
    /// a palisade fence, a wind turbine, solar tables, EV chargers, a CCTV mast, a fiber duct with handholes and a few
    /// planted trees. --close frames the station and the chargers up close.
    /// </summary>
    void EnvDemo(bool close)
    {
        var s = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true } });
        var n = s.PlotSize;
        s.Hours = (new DateTime(2027, 6, 20, 15, 0, 0) - GameState.Epoch).TotalHours;
        s.GridLevel = 2;
        s.PlaceFence(0, n - 1, n - 8, 1, FenceType.Palisade, out _);
        s.PlaceFence(n - 1, 20, 1, n - 28, FenceType.Mesh, out _);
        void Put(ObjKind k, int x, int z) { if (s.AddObject(k, x, z, 0, 0) is { } o) o.Status = ObjStatus.Live; }
        Put(ObjKind.WindTurbine, n - 14, n - 14);
        for (var i = 0; i < 4; i++) for (var j = 0; j < 2; j++) Put(ObjKind.SolarPanel, n - 34 + i * 2, n - 16 + j * 3);
        s.PaintSurface(n - 24, n - 7, 8, 5, Surface.Parking, out _);
        Put(ObjKind.EvCharger, n - 23, n - 8); Put(ObjKind.EvCharger, n - 20, n - 8);
        Put(ObjKind.CameraPole, n - 9, n - 3);
        foreach (var (x, z) in new[] { (n - 40, n - 5), (n - 44, n - 9), (n - 30, n - 4) }) Put(ObjKind.Tree, x, z);
        foreach (var (x, z) in new[] { (n - 37, n - 3), (n - 35, n - 3), (n - 27, n - 3) }) Put(ObjKind.Shrub, x, z);
        s.AddDuct(FiberDuct.L(n - 30, n - 22, n - 12, n - 4, false, 4));
        s.Touch();
        StartGame(s, false);
        if (close) _cam.SetView(0.55f, 0.32f, 22, new Vector3(n - 10, 1, n - 6));
        else _cam.SetView(0.45f, 0.42f, 48, new Vector3(n - 20, 0, n - 8));
    }

    /// <summary>Screenshot setup for outdoor items: a paved plaza with every placeable piece of street furniture, an entrance
    /// with a gatehouse and barrier, and a yard with the diesel tank and battery container. View 1 is close by, 2 the gate.</summary>
    void OutdoorDemo(int view)
    {
        var s = GameState.New(new NewGameOptions { Company = "Polder Datacenters", Creative = true, CreativeOptions = new CreativeOptions { UnlimitedMoney = true, AllUnlocks = true } });
        var n = s.PlotSize;
        s.Hours = (new DateTime(2027, 6, 20, 15, 0, 0) - GameState.Epoch).TotalHours;
        void Put(ObjKind k, int x, int z, int rot = 0) { if (s.AddObject(k, x, z, rot, 0) is { } o) o.Status = ObjStatus.Live; }
        int px = n - 34, pz = n - 20;
        s.PaintSurface(px, pz, 24, 14, Surface.Footpath, out _);
        s.PaintSurface(px - 8, pz - 2, 6, 18, Surface.Asphalt, out _);
        // plaza: seating, bikes, greenery
        Put(ObjKind.Bench, px + 1, pz + 1); Put(ObjKind.ParkBench, px + 4, pz + 1); Put(ObjKind.PicnicTable, px + 7, pz + 1);
        Put(ObjKind.TerraceSet, px + 10, pz + 1); Put(ObjKind.TerraceSet, px + 13, pz + 1);
        Put(ObjKind.BikeRack, px + 1, pz + 7); Put(ObjKind.BikeRack, px + 4, pz + 7); Put(ObjKind.BikeShed, px + 8, pz + 7);
        Put(ObjKind.LampPost, px + 14, pz + 7);
        foreach (var k in OutdoorExtras) if (Models.HasMade(k.kind)) Put(k.kind, px + k.x, pz + k.z, k.rot);
        for (var i = 0; i < 5; i++) Put(ObjKind.Bollard, px + 1 + i * 2, pz + 12);
        Put(ObjKind.Tree, px + 16, pz + 1); Put(ObjKind.Shrub, px + 18, pz + 1); Put(ObjKind.Shrub, px + 19, pz + 1);
        // entrance: gatehouse, intercom, barrier on the drive
        Put(ObjKind.GuardBooth, px - 2, pz + 4); Put(ObjKind.Intercom, px - 3, pz + 8);
        Put(ObjKind.Barrier, px - 7, pz + 8);
        // yard
        Put(ObjKind.DieselTank, px + 16, pz + 9); Put(ObjKind.BatteryContainer, px + 16, pz + 12);
        s.Touch();
        StartGame(s, false);
        _world.GridVisible = false;
        switch (view)
        {
            case 1: _cam.SetView(0.6f, 0.3f, 15, new Vector3(px + 7, 1, pz + 4)); break;
            case 2: _cam.SetView(0.9f, 0.28f, 13, new Vector3(px - 4, 1, pz + 7)); break;
            case 3: _cam.SetView(0.1f, 0.22f, 9, new Vector3(px + 6, 0.6f, pz + 1)); break;
            case 4: _cam.SetView(0.75f, 0.26f, 8, new Vector3(px + 17.5f, 0.9f, pz + 11)); break;
            case 5: _cam.SetView(0.75f, 0.1f, 12, new Vector3(px + 19, 3, pz + 13)); break;
            default: _cam.SetView(0.5f, 0.45f, 34, new Vector3(px + 8, 0, pz + 7)); break;
        }
    }

    /// <summary>Extra outdoor pieces for the outdoor demo (kind, offset x, offset z, rotation).</summary>
    static readonly (ObjKind kind, int x, int z, int rot)[] OutdoorExtras =
    {
        (ObjKind.WasteBin, 16, 3, 0), (ObjKind.WasteBin, 3, 10, 0), (ObjKind.Planter, 6, 10, 0), (ObjKind.Planter, 9, 10, 0),
        (ObjKind.Flagpole, 19, 4, 0), (ObjKind.Flagpole, 19, 7, 0), (ObjKind.Flagpole, 19, 10, 0),
        (ObjKind.SmokingShelter, 13, 10, 0), (ObjKind.SiteSign, 1, 10, 0),
    };

    /// <summary>Screenshot setup for hall names: DH-01 rented whole to a cloud customer with its logo, a named second hall, a lead for an own hall.</summary>
    void HallNamesDemo()
    {
        var s = _state;
        var hs = s.Rooms.Where(r => r.Type == RoomType.DataHall).OrderBy(r => r.HallNo).ToList();
        if (hs.Count == 0) return;
        var hall = hs[0];
        s.RenameHall(hall, Loc.Language == "nl" ? "Private hal Nordwind" : "Private hall Nordwind");
        var racks = s.Objects.Where(o => o.Kind == ObjKind.Rack && o.Floor == hall.Floor && hall.Contains(o.X, o.Z)).Select(o => o.Id).ToHashSet();
        foreach (var d in s.Deals) d.RackIds.RemoveAll(racks.Contains);
        s.Deals.Add(new Deal
        {
            Id = s.NextId++, Name = "Nordwind Cloud", Type = CustomerType.Cloud, Product = Product.Hall, Racks = racks.Count, RackIds = racks.ToList(), HallIds = new() { hall.Id },
            State = DealState.Active, AB = true, Monthly = 412_000, Months = 60, StartDay = s.Day, EndDay = s.Day + 1800, Satisfaction = 88,
        });
        hall.Zone = HallZone.PrivateHall;
        if (hs.Count > 1) s.RenameHall(hs[1], "Colocation east");
        var lead = s.MakeLead((int)s.Day, new Random(11), CustomerType.Cloud);
        lead.Name = "Haven Compute"; lead.Product = Product.Hall; lead.Racks = 24; lead.ExpiresDay = s.Day + 14;
        s.Deals.Add(lead);
        s.Touch();
    }

    /// <summary>Screenshot setup for step 11: two years of figures, a scenario with a medal, some achievements and a timelapse picture.</summary>
    async System.Threading.Tasks.Task ProgressDemo()
    {
        var s = _state;
        s.Options.Creative = false; s.Options.CreativeOptions = new CreativeOptions();
        s.ScenarioId = "ten_mw"; s.ScenarioStartDay = s.Hours / 24 - 700; s.ScenarioMedal = 1;
        var rng = new Random(7);
        s.Stats.Clear();
        for (var d = 0; d <= 730; d++)
        {
            var g = Math.Min(1, d / 600.0);
            var racks = (int)(8 + 900 * g * g * (3 - 2 * g));
            var wobble = 1 + 0.03 * Math.Sin(d / 9.0) + 0.02 * (rng.NextDouble() - 0.5);
            s.Stats.Add(new StatSample
            {
                Day = d, LiveRacks = racks, ItKw = racks * 3.9 * wobble, FacilityKw = racks * 3.9 * (1.62 - 0.3 * g) * wobble,
                Pue = 1.62 - 0.3 * g + 0.02 * Math.Sin(d / 30.0), Uptime = d % 97 == 13 ? 0.982 : 1,
                Customers = (int)(1 + racks / 18.0), Revenue = racks * 800, Income = (long)(racks * 800 / 30.0 * wobble), Costs = (long)((40_000 + racks * 610) / 30.0 * (2 - wobble)),
                Money = (long)(12_000_000 - 4_000_000 * Math.Sin(Math.Min(d, 400) / 400.0 * Math.PI / 2) + Math.Max(0, d - 380) * 21_000),
                Gbps = racks * 0.35 * wobble, Reputation = 50 + 32 * g, Esg = 30 + 35 * g, Staff = 6 + (int)(64 * g), HostingCustomers = d > 420 ? (d - 420) * 9 : 0,
            });
        }
        foreach (var id in new[] { "first_rack", "racks_100", "mw_1", "n_plus_1", "pue_14", "carriers_3", "first_contract", "clients_25", "profit_month", "first_cert", "year_1", "tourist", "photographer" })
            if (!s.Achieved.Contains(id)) s.Achieved.Add(id);
        s.ClearNotes();
        _speed = 0;
        for (var i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await _lapse.Capture(s);
    }

    /// <summary>Screenshot setup for step 11 round 2: three years of awards, statuettes on the CEO desk.</summary>
    void AwardDemo(bool close)
    {
        var s = _state;
        s.Awards.Clear();
        s.Awards.Add(new AwardResult { Year = 2027, Place = 3, Score = 61.4, Winner = s.Rivals.FirstOrDefault()?.Name ?? "", WinnerScore = 70.2, Entrants = 4 });
        s.Awards.Add(new AwardResult { Year = 2028, Place = 2, Score = 72.9, Winner = s.Rivals.Skip(1).FirstOrDefault()?.Name ?? "", WinnerScore = 74.0, Entrants = 4 });
        s.Awards.Add(new AwardResult { Year = 2029, Place = 1, Score = 81.3, Winner = s.Options.Company, WinnerScore = 81.3, Entrants = 4 });
        s.Touch();
        if (close && s.TrophyDesk is { } desk)
        {
            SetView(0, false);
            _cam.SetView(-2.3f, 0.75f, 7f, new Vector3(desk.X + 1f, 0.8f, desk.Z + 0.5f));
        }
    }

    /// <summary>Screenshot setup for plan mode: a planned second datacenter with a hall and racks beside the demo campus.</summary>
    void PlanDemo()
    {
        var s = _state;
        s.Options.Creative = false; s.Options.CreativeOptions = new CreativeOptions(); s.Money = 4_000_000;
        _planMode = true; _hud?.SetPlan(true);
        var ids = s.LayoutIds();
        s.Planning = true;
        (int x, int z)? spot = null;
        for (var z = 4; z < s.PlotSize - 14 && spot == null; z += 2)
            for (var x = 4; x < s.PlotSize - 20 && spot == null; x += 2)
                if (s.CanBuild(BuildingKind.Datacenter, x, z, 18, 12, 1) == null) spot = (x, z);
        if (spot is { } p)
        {
            s.AddBuilding(BuildingKind.Datacenter, p.x, p.z, 18, 12, 1);
            s.AddRoom(RoomType.DataHall, p.x + 1, p.z + 1, 12, 10, 0);
            s.AddRoom(RoomType.UpsRoom, p.x + 13, p.z + 1, 4, 10, 0);
            foreach (var (x, z, r) in GameState.RowBlock(p.x + 2, p.z + 2, p.x + 11, p.z + 8, ObjKind.Rack, 0, s.MaxRowLength)) s.AddObject(ObjKind.Rack, x, z, r, 0);
            s.AddObject(ObjKind.Ups, p.x + 14, p.z + 2, 0, 0);
            s.AddObject(ObjKind.Generator, p.x + 2, p.z + 13, 0, 0);
            s.AddObject(ObjKind.Generator, p.x + 9, p.z + 13, 0, 0);
            _cam.SetView(0.7f, 0.85f, 46, new Vector3(p.x + 9, 0, p.z + 7));
        }
        s.Planning = false;
        s.MarkPlanned(ids);
        _planBar?.Refresh();
    }

    /// <summary>Screenshot setup for step 10: a big customer moves in; run until the moving truck is at the dock and movers push trolleys.</summary>
    void MigrationDemo(bool movers)
    {
        var s = _state;
        s.Hours = Math.Floor(s.Hours / 24) * 24 + 10;
        var racks = s.Objects.Where(o => o.Kind == ObjKind.Rack && o.Status == ObjStatus.Live).Take(20).Select(o => o.Id).ToList();
        var d = new Deal { Id = s.NextId++, Product = Product.Rack, State = DealState.Active, Racks = 20, RackIds = racks, Monthly = 20000, StartDay = s.Day, EndDay = s.Day + 900, Months = 30, Name = "Nordwind Cloud" };
        s.Deals.Add(d);
        _sim.TrackMigrations();
        _sim.MoveQueue.RemoveAll(j => j.DealId != d.Id);
        for (var i = 0; i < 3000; i++)
        {
            _sim.Tick(0.01); s.Hours += 0.01;
            if (_sim.Agents.Any(a => a.Role == Role.Truck && a.Load == TruckLoad.Customer && a.Phase == 2) && _sim.Agents.Count(a => a.Role == Role.Visitor && a.Carry > 0 && a.Loaded) >= 2
                && _sim.Agents.Where(a => a.Role == Role.Visitor && a.Loaded).Average(a => a.WayI) > 4) break;
        }
        var t = _sim.Agents.FirstOrDefault(a => a.Role == Role.Truck && a.Load == TruckLoad.Customer);
        SetView(0, false);
        var m = _sim.Agents.FirstOrDefault(a => a.Role == Role.Visitor && a.Carry > 0);
        if (movers && m != null) _cam.SetView((float)m.Heading + 0.5f, 0.45f, 7, new Vector3((float)m.X, 0.8f, (float)m.Z));
        else if (t != null) _cam.SetView(0.3f, 0.95f, 30, new Vector3((float)t.X - 2, 0, (float)t.Z - 1));
    }

    /// <summary>Screenshot: new racks waiting for cabling, engineers walking up with reels (or, with --at-work, unrolling them).</summary>
    void CableDemo(bool atWork)
    {
        var s = _state;
        s.Hours = Math.Floor(s.Hours / 24) * 24 + 11;
        foreach (var o in s.Objects.Where(o => o.Kind == ObjKind.Rack && o.Status == ObjStatus.Live).Take(12)) o.Status = ObjStatus.Placed;
        s.Touch();
        Agent e = null;
        for (var i = 0; i < 4000; i++)
        {
            _sim.Tick(0.01); s.Hours += 0.01;
            e = _sim.Agents.FirstOrDefault(a => a.Role == Role.Engineer && a.Cable != CableKind.None && (atWork ? a.Working : a.Moving && a.WayI > 3));
            if (e != null && (!atWork || _sim.Agents.Count(a => a.Role == Role.Engineer && a.Working) >= 2)) break;
        }
        SetView(0, false);
        if (e == null) return;
        if (!atWork) { _cam.SetView((float)e.Heading + 0.6f, 0.5f, 6, new Vector3((float)e.X, 0.8f, (float)e.Z)); return; }
        // walk up the aisle and look at the engineer from the side
        var h = e.Heading;
        var at = new Vector3((float)(e.X + Math.Cos(h) * 3.6), 0, (float)(e.Z - Math.Sin(h) * 3.6));
        SetView(e.Floor, e.Floor == 0);
        _cam.SetView(0, 0.8f, 20, at);
        StartWalk();
        _fp.Yaw = (float)Math.Atan2(Math.Cos(h), -Math.Sin(h)); _fp.Pitch = -0.32f;
    }

    /// <summary>Screenshots of step 8: managers in place, policies on, a certificate, research running, reviews and a proposal.</summary>
    /// <summary>Screenshot setup for step 9: a second location, a hosting company, a key person and some months of market news.</summary>
    void GrowthDemo()
    {
        var s = _state;
        s.Options.Creative = false; s.Options.Events = false;
        s.Grandfathered = Enum.GetValues<Exec>().ToList();
        s.Money = 400_000_000;
        foreach (var o in s.Objects) if (o.Status != ObjStatus.Live && o.Kind != ObjKind.Rack) o.Status = ObjStatus.Live;
        s.OpenCountry("de");
        s.BuildSite("nl", 1); s.BuildSite("de", 0);
        s.StartHosting();
        var hall = s.Rooms.FirstOrDefault(r => r.Type == RoomType.DataHall);
        if (hall != null) hall.Zone = HallZone.OwnCloud;
        s.OrderServers(40);
        s.KeyPeople.Add(new KeyPerson { Id = s.NextId++, Name = "Sanne Visser", Role = KeyRole.EnergyTrader, Salary = 10200, Candidate = true, ExpiresDay = s.Day + 400 });
        s.HireKey(s.KeyPeople[^1]);
        s.SetInsurance(1);
        for (var d = 0; d < 200; d++) s.Advance(24);
        SetState(s);
    }

    /// <summary>Hosting phase A screenshots: a hosting company that has been running for most of a year on two cloud halls.</summary>
    void HostingDemo(bool withHall = false)
    {
        var s = _state;
        if (withHall) HostingHallDemo(s);
        s.Options.Creative = false; s.Options.Events = false;
        s.Grandfathered = Enum.GetValues<Exec>().ToList();
        s.Money = 400_000_000;
        foreach (var o in s.Objects) if (o.Status != ObjStatus.Live && o.Kind != ObjKind.Rack) o.Status = ObjStatus.Live;
        s.StartHosting("PolderCloud");
        foreach (var hall in s.Rooms.Where(r => r.Type == RoomType.DataHall).Take(2)) hall.Zone = HallZone.OwnCloud;
        s.Researched.Add("cool_liquid");
        s.SetHostPolicy(HostPolicy.Stock, 2);
        s.SetHostPolicy(HostPolicy.Marketing, 2);
        s.OrderServers(80);
        s.Support247 = true;
        for (var d = 0; d < 300; d++)
        {
            if (d == 120) s.StartCampaign(2);
            var deal = s.Hosting.BigDeals.FirstOrDefault(b => !b.Signed);
            if (deal != null && s.Hosting.BigDeals.Count(b => b.Signed) == 0) s.SignHostDeal(deal);
            s.Advance(24);
        }
        s.Hours = Math.Floor(s.Hours / 24) * 24 + 20.5;
        s.ClearNotes();
        SetState(s);
        if (withHall)
        {
            // daylight, looking into the ground floor; the gongs mid-swing
            s.Hours = Math.Floor(s.Hours / 24) * 24 + 14;
            SetView(0, false);
            _world.StrikeGongs(0.35f);
        }
    }

    /// <summary>Hosting phase C screenshots (--hosting-demo --hosting-hall): the lounge becomes the support floor (wall,
    /// desks, gong), the warehouse a burn-in room, and the meet-me room gets a DDoS scrubber.</summary>
    static void HostingHallDemo(GameState s)
    {
        var lounge = s.Rooms.First(r => r.Type == RoomType.Lounge && r.Floor == 0);
        s.SetRoomType(lounge, RoomType.SupportFloor);
        var sf = s.Rooms.First(r => r.Type == RoomType.SupportFloor);
        var a = s.Refurnish(sf);
        var wh = s.Buildings.First(b => b.Kind == BuildingKind.Warehouse);
        wh.Stage = Stage.Done;
        var burn = s.AddRoom(RoomType.BurnIn, wh.X, wh.Z, wh.W, wh.D, 0);
        burn.Stage = Stage.Done;
        s.PlaceZoneDoors(burn);
        var b2 = s.Refurnish(burn);
        PlacedObject scrub = null;
        foreach (var (x, z) in new[] { (33, 25), (33, 22), (30, 25), (32, 25), (31, 25) })
            if ((scrub = s.AddObject(ObjKind.DdosScrubber, x, z, 0, 0)) != null) break;
        foreach (var o in s.Objects) if (o.Status != ObjStatus.Live && o.Kind != ObjKind.Rack) o.Status = ObjStatus.Live;
        GD.Print($"hosting hall demo: support floor {a} pieces, burn-in {b2} pieces, scrubber {(scrub == null ? "none" : $"{scrub.X},{scrub.Z}")}, plot {s.PlotSize}, " +
                 $"wall {string.Join(";", s.Objects.Where(o => o.Kind == ObjKind.HostingWall).Select(o => $"{o.X},{o.Z},r{o.Rot}"))}, gong {string.Join(";", s.Objects.Where(o => o.Kind == ObjKind.Gong).Select(o => $"{o.X},{o.Z},r{o.Rot}"))}, " +
                 $"hosting halls {string.Join(";", s.Rooms.Where(GameState.IsHostingHall).Select(r => $"{r.X},{r.Z},{r.W}x{r.D}"))}");
    }

    void RepDemo()
    {
        var s = _state;
        s.Options.Creative = false; s.Options.Events = false;
        foreach (var e in new[] { Exec.Security, Exec.Compliance, Exec.Research, Exec.Marketing })
            if (s.Hire(e) == null) s.Execs.Add(new ExecHire { Role = e });
        s.SetPolicy(0, true); s.SetPolicy(1, true);
        s.AddObject(ObjKind.GlassLodge, 42, 23, 0, 0);
        foreach (var x in new[] { 8, 14, 20 }) s.AddObject(ObjKind.CameraPole, x, 50, 0, 0);
        for (var i = 0; i < 4; i++) s.AddObject(ObjKind.Bollard, 34 + i, 52, 0, 0);
        foreach (var o in s.Objects) if (o.Status != ObjStatus.Live && o.Kind != ObjKind.Rack) o.Status = ObjStatus.Live;
        s.Hours = Math.Floor(s.Hours / 24) * 24 + 10;
        for (var d = 0; d < 4; d++) s.Advance(24);
        s.Researched.AddRange(new[] { "cool_corridor", "pwr_lithium", "sec_biometrics", "biz_crm" });
        s.QueueResearch("cool_ecfans"); s.QueueResearch("sec_mantrap"); s.QueueResearch("net_optics");
        s.ResearchProgress = 22;
        s.Certs.Add(new Certificate { Kind = CertKind.Iso27001, Valid = true, IssuedDay = s.Day - 40, ExpiresDay = s.Day + 1055, CheckDay = s.Day + 325 });
        s.RequestAudit(CertKind.TierIII);
        var names = s.Deals.Where(d => d.State == DealState.Active).Select(GameState.DisplayArg).ToList();
        var rng = new Random(4);
        for (var i = 0; i < 8; i++) s.AddReview(s.Day - i * 3, names[i % names.Count], (ReviewTopic)(i % 4), new[] { 5, 4, 3, 5, 2, 4, 5, 4 }[i]);
        s.Reputation = 58;
        s.MakeProposal((int)s.Day, rng, ProposalKind.Router);
        s.MakeProposal((int)s.Day, rng, ProposalKind.CrahFans);
        s.ClearNotes();
        for (var i = 0; i < 80; i++) _sim.Tick(0.05);
    }

    static Button FindButton(Node n, string text)
    {
        if (n == null) return null;
        foreach (var c in n.GetChildren())
        {
            if (c is Button b && b.Text == text) return b;
            var f = FindButton(c, text);
            if (f != null) return f;
        }
        return null;
    }

    void RunTests()
    {
        var failures = Tests.TestRunner.RunAll();
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
