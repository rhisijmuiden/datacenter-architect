using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;
using static DatacenterArchitect.World.Models;

namespace DatacenterArchitect.World;

/// <summary>
/// Building exteriors: windows with a room behind the glass (World/WindowLook.cs), a curtain wall for glass
/// offices, a parapet with metal coping on every flat roof, downpipes, a plinth, louvres on datacenter walls, ribbed
/// cladding with corner flashings, and a canopy with downlights over the entrances. Inside, in first person, the same
/// windows are cut into the facade: a frame and sill board with the daylight outside, a light patch on the floor and a
/// few real daylight lights near the walker. In the overview at night, every furnished office room glows warmly.
/// </summary>
public partial class WorldView
{
    /// <summary>Window spacing and size per facade (offices only; datacenters and warehouses get louvres and cladding).</summary>
    static (float spacing, float w, float h)? WindowGrid(Building b) => b.Facade switch
    {
        Facade.Brick => (2.5f, 1.5f, 1.5f),
        Facade.Concrete when b.Kind == BuildingKind.Office => (2.2f, 1.6f, 1.7f),
        _ => null,
    };

    /// <summary>The four faces of a building: centre of the outer face, length, yaw (degrees) and outward normal.</summary>
    static (Vector3 c, float len, float rot, Vector3 n)[] Faces(Building b) => new[]
    {
        (new Vector3(b.X + b.W / 2f, 0, b.Z + b.D + 0.135f), (float)b.W, 0f, Vector3.Back),
        (new Vector3(b.X + b.W / 2f, 0, b.Z - 0.135f), (float)b.W, 180f, Vector3.Forward),
        (new Vector3(b.X + b.W + 0.135f, 0, b.Z + b.D / 2f), (float)b.D, 90f, Vector3.Right),
        (new Vector3(b.X - 0.135f, 0, b.Z + b.D / 2f), (float)b.D, -90f, Vector3.Left),
    };

    /// <summary>Spans along a face (local x, from..to) taken by outer doors on floor <paramref name="f"/>.</summary>
    List<(float a, float b)> DoorSpans(Building b, int f, (Vector3 c, float len, float rot, Vector3 n) face)
    {
        var spans = new List<(float, float)>();
        var right = new Basis(Vector3.Up, Mathf.DegToRad(face.rot)) * Vector3.Right;
        foreach (var d in _state.Doors.Where(d => d.Floor == f))
        {
            var w = Catalog.Doors[d.Type].Width;
            Vector3 p0, p1;
            if (d.Dir == 1 && face.n.Z != 0 && d.Z == (face.n.Z > 0 ? b.Z + b.D : b.Z) && d.X >= b.X && d.X < b.X + b.W)
            { p0 = new Vector3(d.X, 0, face.c.Z); p1 = new Vector3(d.X + w, 0, face.c.Z); }
            else if (d.Dir == 0 && face.n.X != 0 && d.X == (face.n.X > 0 ? b.X + b.W : b.X) && d.Z >= b.Z && d.Z < b.Z + b.D)
            { p0 = new Vector3(face.c.X, 0, d.Z); p1 = new Vector3(face.c.X, 0, d.Z + w); }
            else continue;
            var a = (p0 - face.c).Dot(right); var e = (p1 - face.c).Dot(right);
            spans.Add((Math.Min(a, e), Math.Max(a, e)));
        }
        return spans;
    }

    /// <summary>The company sign plate on the front facade (local x span on the south face, top floor), so no window sits behind it.</summary>
    (float a, float b)? SignSpan(Building b)
    {
        if (!_state.Logo.OnBuildings || b.W < 6) return null;
        var name = b.W >= 12 ? _state.Options.Company : "";
        var textW = string.IsNullOrEmpty(name) ? 0 : _font.GetStringSize(name, HorizontalAlignment.Left, -1, 96).X * 0.0075f;
        var plateW = Math.Min(b.W - 1.2f, 2.0f + (textW > 0 ? textW + 0.5f : 0));
        return (-b.W / 2f + 0.6f - 0.2f, -b.W / 2f + 0.6f + plateW + 0.2f);
    }

    /// <summary>
    /// Window centres on one floor: world position on the outer face, the face's yaw and outward normal. Centred along
    /// each face, never over an outer door nor behind the company sign.
    /// </summary>
    List<(Vector3 at, float rot, Vector3 n, float w, float h)> WindowSpots(Building b, int f)
    {
        var list = new List<(Vector3, float, Vector3, float, float)>();
        if (WindowGrid(b) is not { } grid) return list;
        var top = f == b.Floors - 1 && f != GameState.BasementFloor;
        var sign = top ? SignSpan(b) : null;
        foreach (var face in Faces(b))
        {
            var count = Math.Max(0, (int)((face.len - 1.0f) / grid.spacing));
            if (count == 0) continue;
            var basis = new Basis(Vector3.Up, Mathf.DegToRad(face.rot));
            var doors = DoorSpans(b, f, face);
            for (var i = 0; i < count; i++)
            {
                var x = -(count - 1) * grid.spacing / 2f + i * grid.spacing;
                var a = x - grid.w / 2 - 0.15f; var e = x + grid.w / 2 + 0.15f;
                if (doors.Any(s => s.a < e && s.b > a)) continue;
                if (sign is { } sp && face.rot == 0 && sp.a < e && sp.b > a) continue;
                list.Add((face.c + basis * new Vector3(x, Base(f) + 1.7f, 0), face.rot, face.n, grid.w, grid.h));
            }
        }
        return list;
    }

    static Material BrickWindowMat(string name, Material m) => name == "window_glass" ? WindowLook.Brick : MadeMat(name, m);
    static Material OfficeWindowMat(string name, Material m) => name == "window_glass" ? WindowLook.Office : MadeMat(name, m);

    /// <summary>Facade detail on one floor: windows for offices, mullions for a curtain wall, panel joints and louvres for a datacenter, ribs for cladding.</summary>
    void FacadeDetail(Node3D root, Building b, int f, FacadeParts parts)
    {
        var y = Base(f);
        var brickWin = Assets.Mesh("made/window_brick.glb", BrickWindowMat);
        var officeWin = Assets.Mesh("made/window_office.glb", OfficeWindowMat);
        var win = b.Facade == Facade.Brick ? brickWin : officeWin;
        foreach (var (at, rot, _, w, h) in WindowSpots(b, f))
        {
            var basis = new Basis(Vector3.Up, Mathf.DegToRad(rot));
            if (win != null) (b.Facade == Facade.Brick ? parts.BrickWins : parts.OfficeWins).Add(new Transform3D(basis, at));
            else
            {
                var pane = Box(root, at + basis * new Vector3(0, 0, 0.01f), new Vector3(w, h, 0.02f), new Color("#34536e"), 0.2f);
                pane.RotationDegrees = new Vector3(0, rot, 0);
                pane.MaterialOverride = WindowLook.Flat;
            }
        }
        foreach (var face in Faces(b))
        {
            var basis = new Basis(Vector3.Up, Mathf.DegToRad(face.rot));
            Vector3 P(float x, float yy, float z) => face.c + basis * new Vector3(x, yy, z);
            var len = face.len;
            switch (b.Facade)
            {
                case Facade.Brick:
                    // mortar bed joints every 0.45 m are in the photo texture; a stone band marks each floor
                    if (f != 0) parts.Bands.Add(new Transform3D(Sc(basis, new Vector3(len + 0.1f, 1, 1)), P(0, y + 0.02f, 0.02f)));
                    break;
                case Facade.Glass:
                {
                    // aluminium pressure caps on a world grid that matches the bays the glass shader draws (WindowLook.Curtain)
                    var along = face.n.X != 0 ? new Vector3(0, 0, 1) : new Vector3(1, 0, 0);
                    var start = face.c - along * (len / 2); var end = face.c + along * (len / 2);
                    var s0 = Math.Min(start.Dot(along), end.Dot(along)); var s1 = Math.Max(start.Dot(along), end.Dot(along));
                    for (var k = Mathf.Ceil((s0 + 0.2f) / 1.5f) * 1.5f; k < s1 - 0.2f; k += 1.5f)
                    {
                        var p = face.c + along * (k - face.c.Dot(along));
                        parts.Mullions.Add(new Transform3D(Sc(basis, new Vector3(1, FloorH, 1)), p + new Vector3(0, y + FloorH / 2, 0) + face.n * 0.04f));
                    }
                    foreach (var yy in new[] { 0.12f, FloorH - 0.28f })
                        parts.Transoms.Add(new Transform3D(Sc(basis, new Vector3(len, 1, 1)), P(0, y + yy, 0.04f)));
                    break;
                }
                case Facade.Concrete when b.Kind == BuildingKind.Office:
                    // precast panels: a joint at each floor
                    parts.Joints.Add(new Transform3D(Sc(basis, new Vector3(len, 1, 1)), P(0, y + 0.05f, 0.005f)));
                    break;
                case Facade.Concrete:
                {
                    for (var x = -len / 2 + 3; x < len / 2; x += 3) parts.VJoints.Add(new Transform3D(Sc(basis, new Vector3(1, FloorH, 1)), P(x, y + FloorH / 2, 0.005f)));
                    parts.Joints.Add(new Transform3D(Sc(basis, new Vector3(len, 1, 1)), P(0, y + FloorH - 0.05f, 0.005f)));
                    if (f != 0) break;
                    FacadeLights(root, face, len, y);
                    // louvres for the plant rooms, between the wall lamps and clear of the doors
                    var doors = DoorSpans(b, f, face);
                    for (var x = -len / 2 + 9; x < len / 2 - 3; x += 9)
                        if (!doors.Any(s => s.a < x + 1.3f && s.b > x - 1.3f))
                            Louvre(parts, basis, P(x, y + 1.55f, 0));
                    break;
                }
                case Facade.Cladding:
                    // standing ribs of the sheet profile, a drip flashing at the base and flashings on the corners
                    for (var x = -len / 2 + 0.5f; x < len / 2; x += 0.5f) parts.Ribs.Add(new Transform3D(Sc(basis, new Vector3(1, FloorH, 1)), P(x, y + FloorH / 2, 0.01f)));
                    if (f == 0) parts.Flashings.Add(new Transform3D(Sc(basis, new Vector3(len + 0.1f, 1, 1)), P(0, y + 0.32f, 0.04f)));
                    foreach (var sx in new[] { -1f, 1f })
                        parts.Corners.Add(new Transform3D(Sc(basis, new Vector3(1, FloorH, 1)), P(sx * (len / 2 + 0.02f), y + FloorH / 2, 0.02f)));
                    break;
            }
        }
    }

    /// <summary>A louvre grille: frame plus angled blades, collected for one MultiMesh per kind.</summary>
    static void Louvre(FacadeParts parts, Basis basis, Vector3 at)
    {
        parts.LouvreFrames.Add(new Transform3D(basis, at + basis * new Vector3(0, 0, 0.03f)));
        for (var i = 0; i < 8; i++)
            parts.Blades.Add(new Transform3D(basis * new Basis(Vector3.Right, -0.6f), at + basis * new Vector3(0, -0.5f + i * 0.143f, 0.07f)));
    }

    /// <summary>Wall lamps along a closed datacenter facade: they glow at night and every other one lights the wall and ground.</summary>
    static void FacadeLights(Node3D root, (Vector3 c, float len, float rot, Vector3 n) face, float len, float y)
    {
        var n = new Node3D { Position = face.c, RotationDegrees = new Vector3(0, face.rot, 0) };
        root.AddChild(n);
        var i = 0;
        for (var x = -len / 2 + 4.5f; x < len / 2 - 2; x += 9, i++)
        {
            Box(n, new Vector3(x, y + 3.1f, 0.08f), new Vector3(0.36f, 0.12f, 0.16f), new Color("#3a4652"));
            Box(n, new Vector3(x, y + 3.03f, 0.1f), new Vector3(0.3f, 0.02f, 0.12f), new Color("#fff2c4"), glow: true).MaterialOverride = LampMat;
            if (i % 2 != 0) continue;
            // wall pack: a cone down along the wall draws the classic scallop of light on the facade and the ground
            var l = LampCone(new Vector3(x, y + 2.98f, 0.32f), 7.5f, 58, 2.2f);
            l.RotationDegrees = new Vector3(-80, 0, 0);
            n.AddChild(l);
        }
    }

    /// <summary>Everything small on the facades of one building, drawn as a handful of MultiMeshes.</summary>
    sealed class FacadeParts
    {
        public readonly List<Transform3D> BrickWins = new(), OfficeWins = new(), Bands = new(), Mullions = new(), Transoms = new(), Joints = new(),
            Ribs = new(), Flashings = new(), Corners = new(), LouvreFrames = new(), Blades = new(), Pipes = new(), Hoppers = new(), Brackets = new(),
            Coping = new(), Plinth = new(), VJoints = new();
    }

    static readonly Color Anthracite = new("#3a4047"), Galvanised = new("#a3abb1"), CopingAlu = new("#5d666e"), StoneBand = new("#d8d0c2");

    /// <summary>
    /// Roof edge and walls of a whole building: a parapet with metal coping, downpipes from the roof to the ground at the
    /// corners (and along long walls), a plinth along the foot of the wall, and canopies over the entrances.
    /// </summary>
    void BuildingShell(Node3D root, Building b, float roofY, bool roof, FacadeParts parts)
    {
        var faces = Faces(b);
        if (roof)
        {
            // parapet: the facade carries on 0.6 m above the roof, capped with a metal coping that overhangs both sides
            const float para = 0.6f;
            var col = WallColor(b);
            var mat = b.Facade == Facade.Glass ? null : WallMat(col);
            foreach (var face in faces)
            {
                var basis = new Basis(Vector3.Up, Mathf.DegToRad(face.rot));
                var mid = face.c - face.n * 0.135f + Vector3.Up * (roofY + para / 2);
                var size = face.n.X != 0 ? new Vector3(0.25f, para, face.len + 0.25f) : new Vector3(face.len + 0.25f, para, 0.25f);
                var p = Box(root, mid, size, b.Facade == Facade.Glass ? new Color("#46525d") : col, 0.8f);
                if (mat != null) p.MaterialOverride = mat;
                parts.Coping.Add(new Transform3D(Sc(basis, new Vector3(face.len + 0.4f, 1, 1)), face.c - face.n * 0.135f + Vector3.Up * (roofY + para + 0.03f)));
            }
        }
        var top = roof ? roofY + 0.6f : roofY;
        var pipeCol = b.Facade == Facade.Brick ? Anthracite : Galvanised;
        foreach (var face in faces)
        {
            var basis = new Basis(Vector3.Up, Mathf.DegToRad(face.rot));
            Vector3 P(float x, float yy, float z) => face.c + basis * new Vector3(x, yy, z);
            var doors = DoorSpans(b, 0, face);
            // downpipes: one near each end of the long faces, and one every 14 m on long walls, clear of doors and windows
            if (roof && face.len >= Math.Min(b.W, b.D) && b.Facade != Facade.Glass)
            {
                var xs = new List<float> { -face.len / 2 + 0.45f, face.len / 2 - 0.45f };
                var wins = WindowGrid(b);
                var count = wins is { } gw ? Math.Max(0, (int)((face.len - 1.0f) / gw.spacing)) : 0;
                for (var x = -face.len / 2 + 14; x < face.len / 2 - 7; x += 14)
                {
                    if (wins is not { } g) { xs.Add(x); continue; }
                    if (count < 2) continue;
                    // in the gap between two windows nearest to x
                    var first = -(count - 1) * g.spacing / 2f;
                    var i = Math.Clamp((int)MathF.Round((x - first - g.spacing / 2) / g.spacing), 0, count - 2);
                    xs.Add(first + i * g.spacing + g.spacing / 2);
                }
                foreach (var x in xs)
                {
                    if (doors.Any(s => s.a - 0.3f < x && s.b + 0.3f > x)) continue;
                    var h = top - 0.4f;
                    parts.Pipes.Add(new Transform3D(Sc(basis, new Vector3(1, h - 0.15f, 1)), P(x, 0.15f + (h - 0.15f) / 2, 0.11f)));
                    parts.Hoppers.Add(new Transform3D(basis, P(x, top - 0.45f, 0.13f)));
                    for (var yy = 1.6f; yy < h - 0.5f; yy += 1.8f) parts.Brackets.Add(new Transform3D(basis, P(x, yy, 0.06f)));
                }
            }
            // plinth: a darker band of concrete at the foot of the wall, interrupted at the doors
            if (b.Facade != Facade.Cladding)
            {
                var cuts = doors.OrderBy(s => s.a).ToList();
                var from = -face.len / 2 - 0.13f;
                foreach (var s in cuts.Append((face.len / 2 + 0.13f, face.len / 2 + 0.13f)))
                {
                    var to = s.Item1;
                    if (to - from > 0.1f) parts.Plinth.Add(new Transform3D(Sc(basis, new Vector3(to - from, 1, 1)), P((from + to) / 2, 0.25f, 0.02f)));
                    from = Math.Max(from, s.Item2);
                }
            }
        }
        if (!Underground) Entrances(root, b);
    }

    /// <summary>A canopy with downlights over every outer person door, and a mat in front of the office entrances.</summary>
    void Entrances(Node3D root, Building b)
    {
        foreach (var face in Faces(b))
            foreach (var (a, e) in DoorSpans(b, 0, face))
            {
                if (e - a > 2.5f) continue; // roll-up and loading doors keep their own look
                // a low building's company sign comes down to the door: no canopy through the sign
                if (face.rot == 0 && b.Floors == 1 && SignSpan(b) is { } sp && sp.a < e && sp.b > a) continue;
                var basis = new Basis(Vector3.Up, Mathf.DegToRad(face.rot));
                var mid = face.c + basis * new Vector3((a + e) / 2, 0, 0);
                var w = e - a + 1.4f;
                var depth = b.Kind == BuildingKind.Office ? 1.8f : 1.3f;
                var n = new Node3D { Position = mid, Basis = basis };
                root.AddChild(n);
                // cantilever slab with an aluminium fascia and two steel tie rods back to the wall
                Box(n, new Vector3(0, 2.92f, depth / 2), new Vector3(w, 0.16f, depth), new Color("#e7e6e1"), 0.7f);
                Box(n, new Vector3(0, 2.92f, depth), new Vector3(w + 0.04f, 0.24f, 0.05f), CopingAlu, 0.35f, 0.6f);
                foreach (var sx in new[] { -w / 2 + 0.15f, w / 2 - 0.15f })
                {
                    var rod = Box(n, new Vector3(sx, 3.45f, depth / 2), new Vector3(0.03f, 0.03f, Mathf.Sqrt(depth * depth + 1.1f * 1.1f)), Anthracite, 0.4f, 0.7f);
                    rod.Rotation = new Vector3(Mathf.Atan2(1.1f, depth), 0, 0);
                }
                // downlights under the slab: glowing discs, and one real light that comes on at dusk
                foreach (var sx in w > 3 ? new[] { -w / 4, w / 4 } : new[] { 0f })
                    n.AddChild(new MeshInstance3D
                    {
                        Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.09f, Height = 0.02f, RadialSegments = 16 },
                        Position = new Vector3(sx, 2.835f, depth * 0.55f), MaterialOverride = LampMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    });
                var l = new OmniLight3D { Position = new Vector3(0, 2.6f, depth * 0.6f), OmniRange = 5, OmniAttenuation = 1.6f, LightColor = new Color("#ffdcae"), LightEnergy = 0, Visible = false };
                l.AddToGroup(NightLightGroup);
                n.AddChild(l);
                if (b.Kind == BuildingKind.Office)
                    Box(n, new Vector3(0, 0.012f, 0.9f), new Vector3(e - a + 0.4f, 0.02f, 1.2f), new Color("#2d3135"), 0.95f);
            }
    }

    static Mesh _pipe, _hopper, _bracket, _louvreFrame, _blade, _unit;

    /// <summary>Draw the collected facade parts of one building.</summary>
    void FlushFacade(Node3D root, Building b, FacadeParts p)
    {
        _unit ??= new BoxMesh { Size = Vector3.One };
        _pipe ??= new CylinderMesh { TopRadius = 0.055f, BottomRadius = 0.055f, Height = 1f, RadialSegments = 10 };
        _hopper ??= new BoxMesh { Size = new Vector3(0.28f, 0.3f, 0.22f) };
        _bracket ??= new BoxMesh { Size = new Vector3(0.16f, 0.04f, 0.12f) };
        _louvreFrame ??= new BoxMesh { Size = new Vector3(1.9f, 1.25f, 0.06f) };
        _blade ??= new BoxMesh { Size = new Vector3(1.78f, 0.02f, 0.17f) };
        if (p.BrickWins.Count > 0) Assets.Many(root, Assets.Mesh("made/window_brick.glb", BrickWindowMat), p.BrickWins);
        if (p.OfficeWins.Count > 0) Assets.Many(root, Assets.Mesh("made/window_office.glb", OfficeWindowMat), p.OfficeWins);
        Multi(root, new BoxMesh { Size = new Vector3(1, 0.12f, 0.06f) }, p.Bands, StoneBand);
        Paint(Multi(root, new BoxMesh { Size = new Vector3(0.07f, 1, 0.12f) }, p.Mullions, new Color("#2f3840")), Metal(new Color("#2f3840"), 0.35f, 0.6f));
        Paint(Multi(root, new BoxMesh { Size = new Vector3(1, 0.07f, 0.1f) }, p.Transoms, new Color("#2f3840")), Metal(new Color("#2f3840"), 0.35f, 0.6f));
        Multi(root, new BoxMesh { Size = new Vector3(0.04f, 1, 0.01f) }, p.VJoints, new Color("#b4babf"), false);
        Multi(root, new BoxMesh { Size = new Vector3(1, 0.04f, 0.01f) }, p.Joints, b.Kind == BuildingKind.Office ? new Color("#b3ada4") : new Color("#b4babf"), false);
        Multi(root, new BoxMesh { Size = new Vector3(0.05f, 1, 0.03f) }, p.Ribs, new Color("#a3adb4"));
        Multi(root, new BoxMesh { Size = new Vector3(1, 0.06f, 0.06f) }, p.Flashings, new Color("#7f888f"));
        Multi(root, new BoxMesh { Size = new Vector3(0.22f, 1, 0.06f) }, p.Corners, new Color("#8d969c"));
        Multi(root, _louvreFrame, p.LouvreFrames, new Color("#4a535b"));
        Paint(Multi(root, _blade, p.Blades, new Color("#7d878f")), Metal(new Color("#7d878f"), 0.45f, 0.5f));
        var pipeCol = b.Facade == Facade.Brick ? Anthracite : Galvanised;
        Paint(Multi(root, _pipe, p.Pipes, pipeCol), Metal(pipeCol, 0.45f, 0.5f));
        Paint(Multi(root, _hopper, p.Hoppers, pipeCol), Metal(pipeCol, 0.45f, 0.5f));
        Multi(root, _bracket, p.Brackets, Anthracite, false);
        Paint(Multi(root, new BoxMesh { Size = new Vector3(1, 0.06f, 0.42f) }, p.Coping, CopingAlu), Metal(CopingAlu, 0.4f, 0.55f));
        if (p.Plinth.Count > 0)
        {
            var pm = Multi(root, new BoxMesh { Size = new Vector3(1, 0.5f, 0.06f) }, p.Plinth, new Color("#8f8f8b"));
            if (pm != null && PlinthMat() is { } mat) pm.MaterialOverride = mat;
        }
    }

    static Basis Sc(Basis b, Vector3 s) => b * Basis.FromScale(s);
    static void Paint(MultiMeshInstance3D m, Material mat) { if (m != null) m.MaterialOverride = mat; }
    static readonly Dictionary<Color, StandardMaterial3D> Metals = new();
    /// <summary>Satin metal (aluminium, galvanised steel, powder coat) in a colour, shared.</summary>
    static StandardMaterial3D Metal(Color c, float rough, float metal) => Metals.TryGetValue(c, out var m) ? m : Metals[c] = Mat(c, rough, metal);

    static Material _plinthMat;
    /// <summary>The plinth: the precast concrete photo texture, darker, with the same weathering as the walls.</summary>
    static Material PlinthMat()
    {
        if (_plinthMat != null) return _plinthMat;
        var (a, n) = GroundTexture("concrete_wall_008");
        return _plinthMat = a != null ? FacadeLook.For("concrete_wall_008", 3f, new Color("#8c8d8a"), a, n, 0.5f) : null;
    }
}
