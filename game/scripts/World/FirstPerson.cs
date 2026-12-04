using System;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// First-person walking (step 10): look and listen only, nothing to click (round Z3: E opens a rack to look inside, T is a thermal camera). WASD or the arrow keys walk,
/// Shift runs, the mouse looks around, Page Up/Down rides a freight lift, Esc or F walks back out.
/// The walker uses the same walls, doors and fences as the staff, so you go through doors, not through walls.
/// </summary>
public partial class FirstPerson : Node3D
{
    public Camera3D Camera { get; private set; }
    public float Yaw, Pitch;
    public int Floor;
    public const float Eye = 1.62f, Radius = 0.22f, WalkSpeed = 2.6f, RunSpeed = 5.5f;
    public Rect2 Bounds = new(-20, -20, 104, 104);
    GameState _state;
    Nav _nav;
    float _bob, _y, _sway;
    /// <summary>Walking speed eases in and out, so starting and stopping feel like a person and not a camera on rails.</summary>
    Vector3 _vel;
    /// <summary>Called when the walker steps through a lift to another floor or walks in or out of a building.</summary>
    public Action Moved;
    public Action Exit;
    /// <summary>A closed door leaf between two cells (from, to, floor): the walker stops in front of it.</summary>
    public Func<int, int, int, int, int, bool> Shut;
    /// <summary>E: hold the pass to the nearest badge reader, or open/close the rack in front of the walker (round Z3).</summary>
    public Action BadgeIn;
    /// <summary>Round Z3: T switches the thermal camera, R reports the fault in the open rack.</summary>
    public Action Thermal, Report;

    public override void _Ready()
    {
        Camera = new Camera3D { Fov = 74, Near = 0.06f, Far = 900 };
        AddChild(Camera);
    }

    public void Begin(GameState s, Nav nav, Vector3 at, int floor, float yaw)
    {
        _state = s; _nav = nav;
        Floor = floor; Yaw = yaw; Pitch = -0.08f;
        var (x, z) = Nearest((int)Math.Floor(at.X), (int)Math.Floor(at.Z), floor);
        Position = new Vector3(x + 0.5f, 0, z + 0.5f);
        _y = Ground();
        Camera.Current = true;
        Input.MouseMode = Input.MouseModeEnum.Captured;
        Apply(0);
    }

    /// <summary>Put the walker somewhere without a camera (tests).</summary>
    public void Place(GameState s, Nav nav, Vector3 at, int floor)
    {
        _state = s; _nav = nav; Floor = floor; Position = at;
    }

    public void End()
    {
        Camera.Current = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    /// <summary>The closest cell the walker can stand on, searching outwards.</summary>
    (int x, int z) Nearest(int x, int z, int f)
    {
        for (var r = 0; r < 40; r++)
            for (var dz = -r; dz <= r; dz++)
                for (var dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    if (Stand(x + dx, z + dz, f)) return (x + dx, z + dz);
                }
        Floor = 0;
        return (x, _state.PlotSize + 2);
    }

    bool Stand(int x, int z, int f) => _state.InPlot(x, z) ? _nav.Walkable(x, z, f) : f == 0;

    public Building Inside => _state.BuildingAt((int)Math.Floor(Position.X), (int)Math.Floor(Position.Z)) is { Stage: Stage.Done } b && b.HasFloor(Floor) ? b : null;

    float Ground() => Inside != null || Floor != 0 ? WorldView.Base(Floor) : 0;

    public override void _UnhandledInput(InputEvent e)
    {
        if (_state == null || !Camera.Current) return;
        if (e is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            var sens = AppSettings.Instance.MouseSensitivity / 100f * 0.0025f;
            Yaw -= mm.Relative.X * sens;
            Pitch = Mathf.Clamp(Pitch - mm.Relative.Y * sens * (AppSettings.Instance.InvertMouse ? -1 : 1), -1.35f, 1.35f);
            GetViewport().SetInputAsHandled();
        }
        else if (e is InputEventMouseButton { Pressed: true } && Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
            GetViewport().SetInputAsHandled();
        }
        else if (e is InputEventKey { Pressed: true, Echo: false } k)
        {
            if (k.Keycode is Key.Escape or Key.F) { Exit?.Invoke(); GetViewport().SetInputAsHandled(); }
            else if (k.Keycode == Key.E) { BadgeIn?.Invoke(); GetViewport().SetInputAsHandled(); }
            else if (k.Keycode == Key.T) { Thermal?.Invoke(); GetViewport().SetInputAsHandled(); }
            else if (k.Keycode == Key.R) { Report?.Invoke(); GetViewport().SetInputAsHandled(); }
            else if (k.Keycode is Key.Pageup or Key.Pagedown) { Lift(k.Keycode == Key.Pageup ? 1 : -1); GetViewport().SetInputAsHandled(); }
        }
    }

    /// <summary>Take a lift or the stairs one floor up or down when standing in or next to one.</summary>
    public bool Lift(int dir)
    {
        int x = (int)Math.Floor(Position.X), z = (int)Math.Floor(Position.Z);
        var o = _state.ObjectAt(x, z, Floor) ?? _state.ObjectAt(x, z);
        var near = o != null && Catalog.IsShaft(o.Kind);
        // the lift itself blocks walking, so also accept standing right next to one
        if (!near)
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                if (_state.ObjectAt(x + dx, z + dz) is { } n && Catalog.IsShaft(n.Kind)) { near = true; break; }
        var b = _state.BuildingAt(x, z);
        var level = GameState.Level(Floor) + dir;
        var to = level < 0 ? GameState.BasementFloor : level;
        if (!near || b == null || level < -1 || !b.HasFloor(to) || !_nav.Walkable(x, z, to)) return false;
        Floor = to;
        Moved?.Invoke();
        return true;
    }

    public override void _Process(double delta)
    {
        if (_state == null || !Camera.Current) return;
        var dt = (float)Math.Min(delta, 0.1);
        var k = new Vector2(
            (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right) ? 1 : 0) - (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left) ? 1 : 0),
            (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down) ? 1 : 0) - (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up) ? 1 : 0));
        var run = Input.IsKeyPressed(Key.Shift);
        var right = new Vector3(Mathf.Cos(Yaw), 0, -Mathf.Sin(Yaw));
        var fwd = new Vector3(-Mathf.Sin(Yaw), 0, -Mathf.Cos(Yaw));
        var want = k == Vector2.Zero ? Vector3.Zero : (right * k.Normalized().X - fwd * k.Normalized().Y) * (run ? RunSpeed : WalkSpeed);
        // ease towards the wanted speed: quick to start, a little slower to stop
        _vel = _vel.Lerp(want, Mathf.Min(1, dt * (want == Vector3.Zero ? 9 : 7)));
        if (_vel.LengthSquared() < 0.0004f) _vel = Vector3.Zero;
        if (_vel != Vector3.Zero)
        {
            var step = _vel * dt;
            var wasInside = Inside;
            var before = Position;
            Step(step.X, 0); Step(0, step.Z);
            // bumping into a wall stops the speed in that direction
            var moved = Position - before;
            if (Mathf.Abs(moved.X) < Mathf.Abs(step.X) * 0.5f) _vel.X = 0;
            if (Mathf.Abs(moved.Z) < Mathf.Abs(step.Z) * 0.5f) _vel.Z = 0;
            if (Inside != wasInside) Moved?.Invoke();
            _bob += dt * (run ? 13 : 8.5f) * Mathf.Clamp(_vel.Length() / WalkSpeed, 0, 1.3f);
        }
        // a small roll into sideways steps
        _sway = Mathf.Lerp(_sway, -right.Dot(_vel) * 0.006f, Mathf.Min(1, dt * 6));
        Apply(dt);
    }

    /// <summary>Slide along one axis, stopping a body radius short of walls and blocked cells.</summary>
    public void Step(float dx, float dz)
    {
        var p = Position;
        var np = p + new Vector3(dx, 0, dz);
        np.X = Mathf.Clamp(np.X, Bounds.Position.X, Bounds.End.X);
        np.Z = Mathf.Clamp(np.Z, Bounds.Position.Y, Bounds.End.Y);
        int cx = (int)Math.Floor(p.X), cz = (int)Math.Floor(p.Z);
        // check the cells the body's edge would touch
        foreach (var ox in new[] { -Radius, Radius })
            foreach (var oz in new[] { -Radius, Radius })
            {
                int tx = (int)Math.Floor(np.X + ox), tz = (int)Math.Floor(np.Z + oz);
                if (tx == cx && tz == cz) continue;
                if (!_nav.CanStep(cx, cz, tx, tz, Floor)) return;
                // a closed door leaf only stops a body edge that would newly cross it; an edge already past the door line
                // (the door shut while the walker stood in the doorway) never traps the walker
                int ux = (int)Math.Floor(p.X + ox), uz = (int)Math.Floor(p.Z + oz);
                if ((ux != tx || uz != tz) && Shut?.Invoke(cx, cz, tx, tz, Floor) == true) return;
            }
        Position = np;
    }

    void Apply(float dt)
    {
        _y = dt <= 0 ? Ground() : Mathf.Lerp(_y, Ground(), Mathf.Min(1, dt * 10));
        var amp = Mathf.Clamp(_vel.Length() / WalkSpeed, 0, 1.3f);
        var on = AppSettings.Instance.MovingParts;
        // the head goes up and down twice per stride and a little side to side once per stride
        var bob = on ? (Mathf.Abs(Mathf.Sin(_bob)) - 0.5f) * 0.045f * amp : 0;
        var side = on ? Mathf.Cos(_bob) * 0.018f * amp : 0;
        var right = new Vector3(Mathf.Cos(Yaw), 0, -Mathf.Sin(Yaw));
        Camera.Position = new Vector3(0, _y + Eye + bob, 0) + right * side;
        Camera.Rotation = new Vector3(Pitch, Yaw, on ? _sway : 0);
    }

    /// <summary>The point the walker stands on, for sound and the weather.</summary>
    public Vector3 Feet => new(Position.X, _y, Position.Z);
}
