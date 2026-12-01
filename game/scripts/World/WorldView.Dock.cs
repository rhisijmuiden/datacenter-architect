using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;
using static DatacenterArchitect.World.Models;

namespace DatacenterArchitect.World;

/// <summary>
/// Loading docks in HD (own models from tools/models/blender/construction.py). Every bay (one per roll-up door, see
/// <see cref="Simulation.Docks"/>) gets yellow bay lines and a painted number on the apron, black foam seals round
/// the opening, moulded rubber bumpers, yellow bollards, a wheel chock, a red/green bay signal (red while a truck is
/// at or backing onto the bay), a hinged dock leveller in the floor and a swing-arm loading light inside.
/// Each bay with room behind it has a forklift: when a truck docks it drives into the trailer, lifts a wrapped rack
/// or a pallet of boxes, backs out and sets it down in the staging area, a few runs per truck, then parks again.
/// Delivered equipment waiting for the fitters stands crated in the dock (<see cref="DockStaging"/>).
/// Looks only; forklift runs follow the game speed and stop with Moving parts off.
/// </summary>
public partial class WorldView
{
    /// <summary>Game hours per real second this frame (0 while paused); set by Main before <see cref="Sync"/>.</summary>
    public double GameRate = 0.25;

    sealed class DockBay
    {
        public (int x, int z) Apron;
        public Vector3 Door, Along, Side;
        public float Yaw;
        public MeshInstance3D Red, Green;
        public Node3D Lift, Forks, Load;
        public MeshInstance3D LoadRack, LoadBoxes;
        /// <summary>Loads set down in the staging row this visit (cleared when the forklift parks again).</summary>
        public readonly List<Node3D> Dropped = new();
        public int DroppedCount;
        public bool Busy, Carrying;
        public int Pending, Run;
        public int Leg;
        public float T;
        public List<Key> Path;
        public Vector3 Pos; public float Heading, Fork;
    }

    /// <summary>One leg of a forklift run: drive to <c>To</c> (forwards or in reverse), then set the forks to <c>Fork</c>.</summary>
    readonly record struct Key(Vector3 To, bool Reverse, float Fork, bool Loaded);

    readonly Dictionary<(int x, int z), DockBay> _bays = new();
    Node3D _dockRoot;
    static readonly StandardMaterial3D SigRedOn = Mat(new Color("#ff3b2f"), 0.3f, 0, true), SigGreenOn = Mat(new Color("#3fe07a"), 0.3f, 0, true),
        SigOff = Mat(new Color("#2a2d31"), 0.3f, 0.2f);

    static Material DockMat(string name, Material m) => name == "headlight" ? HeadlightMat : MadeMat(name, m);

    /// <summary>
    /// Loading bays: every roll-up door of a loading dock is one bay where a truck backs up. The apron gets yellow bay
    /// lines and a painted bay number, the door seals, bumpers, bollards and a bay signal, the floor a dock leveller.
    /// </summary>
    void DockBays(Node3D root)
    {
        if (_sim == null) return;
        if (_dockRoot == null) { _dockRoot = new Node3D { Name = "Docks" }; AddChild(_dockRoot); }
        foreach (var c in _dockRoot.GetChildren()) c.QueueFree();
        var old = new Dictionary<(int, int), DockBay>(_bays);
        _bays.Clear();
        var lines = new List<Transform3D>(); var bumpers = new List<Transform3D>(); var levellers = new List<Transform3D>();
        var seals = new List<Transform3D>(); var heads = new List<Transform3D>(); var bollards = new List<Transform3D>();
        var chocks = new List<Transform3D>(); var lights = new List<Transform3D>(); var signals = new List<Transform3D>();
        var made = Assets.Has("made/dock_bumper.glb");
        var n = 0;
        foreach (var (room, apron, inside) in _sim.Docks().OrderBy(d => d.apron.x).ThenBy(d => d.apron.z))
        {
            n++;
            float ox = apron.x - inside.x, oz = apron.z - inside.z;
            var door = new Vector3((apron.x + inside.x) / 2f + 0.5f, 0, (apron.z + inside.z) / 2f + 0.5f);
            var side = new Vector3(-oz, 0, ox);
            var along = new Vector3(ox, 0, oz);
            var yaw = Mathf.Atan2(ox, oz);
            var basis = new Basis(Vector3.Up, yaw);
            const float len = 13f;
            foreach (var sgn in new[] { -1f, 1f })
            {
                // bay lines start a little out from the wall and run as far as a truck is long
                var c = door + side * (sgn * 1.5f) + along * (0.4f + len / 2);
                lines.Add(new Transform3D(basis * Basis.FromScale(new Vector3(0.12f, 1, len)), c + new Vector3(0, 0.025f, 0)));
                bumpers.Add(new Transform3D(basis, door + side * (sgn * 1.05f) + along * 0.12f + new Vector3(0, 0.32f, 0)));
                bollards.Add(new Transform3D(basis, door + side * (sgn * 1.95f) + along * 0.55f));
            }
            root.AddChild(new Label3D
            {
                Text = n.ToString(), Font = _font, FontSize = 160, PixelSize = 0.01f, Modulate = new Color("#f2c230"), OutlineSize = 0,
                Position = door + along * 3.2f + new Vector3(0, 0.035f, 0), Rotation = new Vector3(-Mathf.Pi / 2, yaw + Mathf.Pi, 0),
                DoubleSided = true, Shaded = true,
            });
            if (!made)
            {
                levellers.Add(new Transform3D(basis, door + along * 0.35f + new Vector3(0, 0.03f, 0)));
                continue;
            }
            // wall height at the door: low walls in the cut-away view, full height otherwise
            var b = _state.BuildingOf(room);
            var wallH = b != null && Open(b) && !_fullWalls ? CutH : FloorH;
            var doorH = Math.Min(2.3f, wallH);
            var sealH = Math.Min(wallH, doorH + 0.45f);
            foreach (var sgn in new[] { -1f, 1f })
                seals.Add(new Transform3D(basis * Basis.FromScale(new Vector3(1, sealH, 1)), door + side * (sgn * 1.64f) + along * 0.12f));
            if (wallH > doorH + 0.4f) heads.Add(new Transform3D(basis, door + along * 0.12f + new Vector3(0, doorH, 0)));
            // inside parts only where the ground floor is in view (not under a cut-away upper floor)
            var inView = b == null || _roofs || _viewFloor == 0;
            if (inView) levellers.Add(new Transform3D(basis, door - along * 0.12f + new Vector3(0, Slab - 0.015f, 0)));
            chocks.Add(new Transform3D(new Basis(Vector3.Up, yaw + 0.4f), door + side * 2.35f + along * 0.9f));
            if (wallH > 2f)
            {
                if (inView) lights.Add(new Transform3D(basis, door - side * 1.9f - along * 0.13f + new Vector3(0, Slab + 1.8f, 0)));
                signals.Add(new Transform3D(basis, door - side * 2.05f + along * 0.13f + new Vector3(0, 1.75f, 0)));
            }
            var bay = old.TryGetValue(apron, out var was) ? was : new DockBay();
            bay.Apron = apron; bay.Door = door; bay.Along = along; bay.Side = side; bay.Yaw = yaw;
            bay.Red = bay.Green = null; bay.Lift = null;
            if (wallH > 2f)
            {
                // the two lenses of the bay signal, lit by AnimateDocks
                var sp = door - side * 2.05f + along * 0.13f + new Vector3(0, 1.75f, 0);
                foreach (var (dy, red) in new[] { (0.12f, true), (-0.12f, false) })
                {
                    var lens = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.07f, Height = 0.02f, RadialSegments = 14, Rings = 1 }, MaterialOverride = SigOff };
                    lens.Transform = new Transform3D(basis * new Basis(Vector3.Right, Mathf.Pi / 2), sp + new Vector3(0, dy, 0) + along * 0.1f);
                    _dockRoot.AddChild(lens);
                    if (red) bay.Red = lens; else bay.Green = lens;
                }
            }
            // a forklift when the dock has room behind the door (5 m in, 2 m either side)
            var room5 = Enumerable.Range(1, 6).All(i => room.Contains((int)Mathf.Floor(door.X - along.X * (i + 0.2f)), (int)Mathf.Floor(door.Z - along.Z * (i + 0.2f))));
            var roomSide = room.Contains((int)Mathf.Floor(door.X + side.X * 2.4f - along.X * 3f), (int)Mathf.Floor(door.Z + side.Z * 2.4f - along.Z * 3f))
                && room.Contains((int)Mathf.Floor(door.X - side.X * 2.4f - along.X * 3f), (int)Mathf.Floor(door.Z - side.Z * 2.4f - along.Z * 3f));
            if (inView && room5 && roomSide && Assets.Has("made/forklift.glb")) Forklift(bay);
            _bays[apron] = bay;
        }
        if (lines.Count == 0) return;
        Multi(root, new PlaneMesh { Size = new Vector2(1, 1) }, lines, new Color("#f2c230"), false);
        if (!made)
        {
            Multi(root, new BoxMesh { Size = new Vector3(0.28f, 0.45f, 0.14f) }, bumpers, new Color("#1d2126"));
            Multi(root, new BoxMesh { Size = new Vector3(2.0f, 0.04f, 0.5f) }, levellers, new Color("#8a949c"));
            return;
        }
        var far = new[] { 90f, 160f, 260f }[Math.Clamp(_detail, 0, 2)];
        Assets.Many(root, Assets.Mesh("made/dock_bumper.glb", DockMat), bumpers, null, true, far);
        Assets.Many(root, Assets.Mesh("made/dock_bollard.glb", DockMat), bollards, null, true, far);
        Assets.Many(root, Assets.Mesh("made/dock_seal_side.glb", DockMat), seals, null, true, far * 1.5f);
        Assets.Many(root, Assets.Mesh("made/dock_seal_head.glb", DockMat), heads, null, true, far * 1.5f);
        Assets.Many(root, Assets.Mesh("made/dock_leveler.glb", DockMat), levellers, null, false, far);
        Assets.Many(root, Assets.Mesh("made/dock_signal.glb", DockMat), signals, null, false, far);
        if (_detail > 0)
        {
            Assets.Many(root, Assets.Mesh("made/wheel_chock.glb", DockMat), chocks, null, false, far * 0.6f);
            Assets.Many(root, Assets.Mesh("made/dock_light.glb", DockMat), lights, null, false, far * 0.6f);
        }
    }

    /// <summary>The bay's forklift with its mast, the forks (moving up and down) and the two loads it can carry.</summary>
    void Forklift(DockBay bay)
    {
        var lift = new Node3D { Name = "Forklift" };
        _dockRoot.AddChild(lift);
        Assets.Place(lift, "made/forklift.glb", Vector3.Zero, 1, 0, DockMat);
        Assets.Place(lift, "made/forklift_mast.glb", new Vector3(0, 0.1f, 0.95f), 1, 0, DockMat);
        var forks = new Node3D { Name = "Forks", Position = new Vector3(0, 0.12f, 1.02f) };
        lift.AddChild(forks);
        Assets.Place(forks, "made/forklift_forks.glb", Vector3.Zero, 1, 0, DockMat);
        var load = new Node3D { Name = "Load", Position = new Vector3(0, 0.05f, 0.62f), Visible = false };
        forks.AddChild(load);
        bay.LoadRack = Assets.Place(load, "made/crate_rack.glb", Vector3.Zero, 1, 0, DockMat);
        bay.LoadBoxes = Assets.Place(load, "made/crate_boxes.glb", Vector3.Zero, 1, 0, DockMat);
        bay.Lift = lift; bay.Forks = forks; bay.Load = load;
        // a rebuilt dock keeps what the forklift was carrying
        load.Visible = bay.Carrying;
        var rack = bay.Run % 3 % 2 == 1;
        if (bay.LoadRack != null) bay.LoadRack.Visible = rack;
        if (bay.LoadBoxes != null) bay.LoadBoxes.Visible = !rack;
        if (bay.Path == null && bay.Pending == 0) { bay.Pos = Park(bay); bay.Heading = bay.Yaw; bay.Fork = 0.02f; }
        bay.Dropped.Clear();
        for (var i = 0; i < Drops.Length; i++)
        {
            var d = new Node3D { Visible = false, Position = BayPoint(bay, Drops[i], -5.34f) - new Vector3(0, 0.08f, 0), Rotation = new Vector3(0, bay.Yaw, 0) };
            _dockRoot.AddChild(d);
            Assets.Place(d, i % 2 == 0 ? "made/crate_boxes.glb" : "made/crate_rack.glb", Vector3.Zero, 1, 0, DockMat);
            bay.Dropped.Add(d);
        }
        ShowDropped(bay);
        PoseForklift(bay);
    }

    static Vector3 BayPoint(DockBay b, float side, float along) => b.Door + b.Side * side + b.Along * along + new Vector3(0, Slab, 0);
    static Vector3 Park(DockBay b) => BayPoint(b, 2.2f, -3.2f);

    /// <summary>
    /// One run. The trailer deck stands about 1.1 m above the dock floor, so the forklift stops at the door with its
    /// forks raised into the trailer, lifts the load, backs out lowering it, turns and sets it down in the staging row.
    /// </summary>
    static readonly float[] Drops = { -1.8f, -0.6f, 0.6f };
    static List<Key> RunPath(DockBay b)
    {
        var drop = Drops[b.Run % 3];
        return new List<Key>
        {
            new(BayPoint(b, 0, -3.0f), false, 0.95f, false),
            new(BayPoint(b, 0, -0.95f), false, 1.05f, true),
            new(BayPoint(b, 0, -3.0f), true, 0.2f, true),
            new(BayPoint(b, drop, -3.3f), false, 0.2f, true),
            new(BayPoint(b, drop, -3.7f), false, 0.02f, false),
            new(BayPoint(b, drop * 0.5f, -2.9f), true, 0.05f, false),
        };
    }

    bool _dockDemo;

    /// <summary>Screenshot flag --dock-demo: every bay busy, its forklift <paramref name="seconds"/> into its first run.</summary>
    public void DockDemo(float seconds)
    {
        _dockDemo = true; GameRate = 0.25;
        for (var t = 0f; t < seconds; t += 1 / 30f) AnimateDocks(1 / 30.0);
        _dockFrozen = true;
    }

    /// <summary>Screenshots hold the forklifts where the demo left them.</summary>
    bool _dockFrozen;

    /// <summary>Per frame: bay signals red while a truck is at or backing onto the bay; forklifts do their runs.</summary>
    void AnimateDocks(double delta)
    {
        if (_bays.Count == 0 || _sim == null) return;
        var occupied = new HashSet<(int, int)>();
        foreach (var a in _sim.Agents)
        {
            if (a.Role != Role.Truck || a.Load != TruckLoad.Equipment || a.Route is not { Count: > 0 }) continue;
            var end = (a.Route[^1].X, a.Route[^1].Z);
            if (!_bays.TryGetValue(end, out var bay)) continue;
            var d = new Vector2((float)a.X - bay.Door.X, (float)a.Z - bay.Door.Z).Length();
            if (a.Phase == 2 || a.Phase == 1 && d < 22) occupied.Add(end);
        }
        var dt = (float)(delta * Math.Clamp(GameRate / 0.25, 0, 3));
        foreach (var bay in _bays.Values)
        {
            var busy = occupied.Contains(bay.Apron) || _dockDemo;
            if (busy && !bay.Busy) bay.Pending += 3;
            bay.Busy = busy;
            if (bay.Red != null) { bay.Red.MaterialOverride = busy ? SigRedOn : SigOff; bay.Green.MaterialOverride = busy ? SigOff : SigGreenOn; }
            if (bay.Lift == null || !IsInstanceValid(bay.Lift)) continue;
            if (MovingParts && dt > 0 && !_dockFrozen) StepForklift(bay, dt);
            PoseForklift(bay);
        }
    }

    void StepForklift(DockBay b, float dt)
    {
        if (b.Path == null)
        {
            if (b.Pending <= 0)
            {
                // idle: drive back to the parking spot beside the door and face it
                var park = Park(b);
                if ((park - b.Pos).Length() > 0.05f) b.Path = new List<Key> { new(BayPoint(b, 1.2f, -2.6f), false, 0.02f, false), new(park, true, 0.02f, false) };
                else
                {
                    if (b.DroppedCount > 0) { b.DroppedCount = 0; ShowDropped(b); }
                    return;
                }
            }
            else { b.Pending--; b.Run++; b.Path = RunPath(b); }
            b.Leg = 0; b.T = 0;
            var rack = b.Run % 3 % 2 == 1;
            if (b.LoadRack != null) b.LoadRack.Visible = rack;
            if (b.LoadBoxes != null) b.LoadBoxes.Visible = !rack;
        }
        var k = b.Path[b.Leg];
        var to = k.To - b.Pos; to.Y = 0;
        var dist = to.Length();
        if (dist > 0.02f)
        {
            var speed = k.Reverse ? 1.1f : 1.8f;
            // turn toward the way it is going (the back leads when reversing); slow down while turning
            var want = Mathf.Atan2(to.X, to.Z) + (k.Reverse ? Mathf.Pi : 0);
            var diff = Mathf.Wrap(want - b.Heading, -Mathf.Pi, Mathf.Pi);
            b.Heading += Mathf.Clamp(diff, -2.2f * dt, 2.2f * dt);
            var turn = 1 - Mathf.Min(1, Mathf.Abs(diff) / 1.2f) * 0.75f;
            var stepLen = Mathf.Min(dist, speed * turn * dt);
            b.Pos += to / dist * stepLen;
            return;
        }
        // at the stop: move the forks, then the next leg
        var fd = k.Fork - b.Fork;
        if (Mathf.Abs(fd) > 0.005f) { b.Fork += Mathf.Clamp(fd, -0.5f * dt, 0.5f * dt); return; }
        if (b.Load != null)
        {
            // set down in the staging row: the load stays there until the forklift parks
            if (b.Load.Visible && !k.Loaded && b.Leg == 4) { b.DroppedCount = Math.Min(3, b.DroppedCount + 1); ShowDropped(b); }
            b.Load.Visible = b.Carrying = k.Loaded;
        }
        b.Leg++;
        if (b.Leg >= b.Path.Count) b.Path = null;
    }

    static void ShowDropped(DockBay b)
    {
        // the drop spot of run r is Drops[r % 3]; show the ones used since the forklift left its parking spot
        for (var i = 0; i < b.Dropped.Count; i++) b.Dropped[i].Visible = false;
        for (var r = b.Run - b.DroppedCount + 1; r <= b.Run && b.DroppedCount > 0; r++)
        {
            var i = ((r % 3) + 3) % 3;
            if (i < b.Dropped.Count && IsInstanceValid(b.Dropped[i])) b.Dropped[i].Visible = true;
        }
    }

    static void PoseForklift(DockBay b)
    {
        b.Lift.Position = b.Pos;
        b.Lift.Rotation = new Vector3(0, b.Heading, 0);
        if (b.Forks != null) b.Forks.Position = new Vector3(0, 0.12f + b.Fork, 1.02f);
    }

    /// <summary>
    /// Delivered equipment waiting for the fitters stands crated in rows inside its loading dock: wrapped racks on
    /// pallets and pallets of boxes for the rest. They disappear as fitters carry them to the halls.
    /// </summary>
    void DockStaging()
    {
        if (_sim == null || Underground || !Assets.Has("made/crate_rack.glb")) return;
        var racks = new List<Transform3D>(); var boxes = new List<Transform3D>();
        foreach (var room in _state.Rooms.Where(r => r.Type == RoomType.LoadingDock && r.Floor == 0 && r.Stage == Stage.Done))
        {
            var b = _state.BuildingOf(room);
            if (b == null || !Open(b) || _viewFloor != 0) continue;
            var waiting = _state.Objects.Where(o => o.Status == ObjStatus.Delivered && o.Dock == room.Id).OrderBy(o => o.Id).ToList();
            if (waiting.Count == 0) continue;
            // free cells away from the doors and the forklift lanes, from the back wall forward
            var doors = _bays.Values.Where(v => room.Contains((int)Mathf.Floor(v.Door.X - v.Along.X * 0.6f), (int)Mathf.Floor(v.Door.Z - v.Along.Z * 0.6f))).ToList();
            var spots = new List<Vector3>();
            for (var z = room.Z; z < room.Z + room.D; z++)
                for (var x = room.X; x < room.X + room.W; x++)
                {
                    if (!room.Contains(x, z) || _state.ObjectAt(x, z) != null) continue;
                    var c = new Vector3(x + 0.5f, 0, z + 0.5f);
                    if (doors.Any(d => { var rel = c - d.Door; var a = -rel.Dot(d.Along); var s = Mathf.Abs(rel.Dot(d.Side)); return a < 5.2f && s < 2.9f; })) continue;
                    if (x == room.X || z == room.Z || x == room.X + room.W - 1 || z == room.Z + room.D - 1)
                        if (_state.Doors.Any(d => d.Floor == 0 && d.Edges().Any(e => Math.Abs(e.x + 0.5f - c.X) + Math.Abs(e.z + 0.5f - c.Z) < 1.6f))) continue;
                    spots.Add(c);
                }
            for (var i = 0; i < waiting.Count && i < spots.Count; i++)
            {
                var xf = new Transform3D(new Basis(Vector3.Up, (waiting[i].Id % 2) * 0.06f - 0.03f), spots[i] + new Vector3(0, Slab, 0));
                if (waiting[i].Kind == ObjKind.Rack) racks.Add(xf); else boxes.Add(xf);
            }
        }
        Assets.Many(_objects, Assets.Mesh("made/crate_rack.glb", DockMat), racks, null, true, 140);
        Assets.Many(_objects, Assets.Mesh("made/crate_boxes.glb", DockMat), boxes, null, true, 140);
    }
}
