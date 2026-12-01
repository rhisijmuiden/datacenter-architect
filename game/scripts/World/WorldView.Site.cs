using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;
using static DatacenterArchitect.World.Models;

namespace DatacenterArchitect.World;

/// <summary>
/// Building sites in HD (own models from tools/models/blender/construction.py): tube-and-fitting scaffold round every
/// facade up to the working height (debris netting on the upper lifts), a temporary mesh fence round the site with
/// banners in the company colour and logo, a site compound on the freest side (welfare cabins, a second cabin stacked
/// with a stair on big sites, toilet, store container, skip, rebar, pipes, formwork, cable drums) and a lighting tower
/// that lights up at night. Big sites get flat-top tower cranes, small ones keep the mobile crane.
/// Looks only: nothing here changes the game. Rebuilt only when a site visibly changes (<see cref="SiteSig"/>);
/// how much is drawn follows Options › Graphics › Detail.
/// </summary>
public partial class WorldView
{
    /// <summary>Crane jib angles by crane position, so a rebuilt site keeps its cranes where they were turning.</summary>
    readonly Dictionary<long, float> _craneYaw = new();
    int _siteSig;

    /// <summary>Printed banner on the site fence, in the company's colour (kept in step with the logo by <see cref="SyncSiteBanner"/>).</summary>
    static readonly StandardMaterial3D BannerMat = new() { AlbedoColor = new Color("#111d2b"), Roughness = 0.6f };
    static readonly StandardMaterial3D NetMat = new()
    {
        AlbedoColor = new Color(0.16f, 0.4f, 0.2f, 0.62f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 0.95f,
    };
    string _bannerColor = "";

    /// <summary>Material swap for the site models: netting see-through, banner in company colour, flood lights glow at night.</summary>
    static Material SiteMat(string name, Material m) => name switch
    {
        "site_net" => NetMat,
        "site_banner" => BannerMat,
        "lamp" or "headlight" => HeadlightMat,
        _ => MadeMat(name, m),
    };

    void SyncSiteBanner()
    {
        var c = _state.Logo.Secondary;
        if (c == _bannerColor) return;
        _bannerColor = c;
        BannerMat.AlbedoColor = new Color(c);
    }

    /// <summary>A fingerprint of everything the site layer draws; the layer is rebuilt only when it changes.</summary>
    int SiteSig()
    {
        var h = new HashCode();
        h.Add(_state.Revision); h.Add(_state.LayoutRevision); h.Add(_viewFloor); h.Add(_roofs); h.Add(_fullWalls); h.Add(_detail);
        h.Add(_state.GridRequest);
        if (_state.GridRequest >= 0) { h.Add(_state.InGridQueue ? _state.GridQueuePlace : -1); h.Add((int)Math.Ceiling(_state.GridDaysLeft)); }
        foreach (var b in _state.Buildings)
        {
            if (b.Stage != Stage.Done) { h.Add(b.Id); h.Add((int)b.Stage); h.Add((int)(GameState.StageProgress(b) * 100)); }
            else if (b.Raising) { h.Add(b.Id); h.Add((int)(GameState.RaiseProgress(b) * 100)); }
        }
        foreach (var r in _state.Rooms)
            if (r.Upgrade != 0 || r.Walled && r.Stage != Stage.Done) { h.Add(r.Id); h.Add(r.Upgrade); h.Add((int)(GameState.StageProgress(r) * 100)); }
        foreach (var w in _state.Walls)
            if (w.Stage != Stage.Done) { h.Add(w.Id); h.Add((int)(GameState.StageProgress(w) * 100)); }
        return h.ToHashCode();
    }

    static long CraneKey(float x, float z) => (long)Mathf.RoundToInt(x * 10) * 100000 + Mathf.RoundToInt(z * 10);

    /// <summary>Adds a crane to a site and turns its jib to where it was before the rebuild.</summary>
    void PlaceCrane(Node3D root, Building b, float cx, float cz, float reach, float height, int index)
    {
        var big = Math.Max(b.W, b.D) > 24;
        // tower cranes on a big site stand at different heights so their jibs pass over each other
        var crane = big ? TowerCrane(height + 4 + (index % 2) * 4, reach) : Crane(height, reach);
        crane.Position = new Vector3(cx, 0, cz);
        if (!big) crane.RotationDegrees = new Vector3(0, (cx * 37 + cz * 11) % 360, 0);
        root.AddChild(crane);
        var key = CraneKey(cx, cz);
        if (crane.GetNodeOrNull<Node3D>("Jib") is { } jib)
        {
            if (!_craneYaw.TryGetValue(key, out var yaw)) yaw = (cx * 53 + cz * 29) % 360 * Mathf.Pi / 180;
            jib.Rotation = new Vector3(0, yaw, 0);
            jib.SetMeta("key", key);
        }
        _cranes.Add(crane);
    }

    /// <summary>Scaffold round a building from the ground to <paramref name="top"/>: one bay every 2 m along each face,
    /// lifts of 2 m, sole boards and jacks at the foot, debris netting above the first lift (Detail 2).</summary>
    void Scaffold(Node3D root, Building b, float top)
    {
        if (top < 1f) return;
        var bays = new List<Transform3D>(); var bases = new List<Transform3D>(); var nets = new List<Transform3D>();
        var lifts = Math.Max(1, Mathf.CeilToInt((top - 0.6f) / 2f));
        const float Out = 0.62f;
        void Face(Vector3 start, Vector3 dir, float len, Vector3 outward)
        {
            var n = Math.Max(1, Mathf.CeilToInt((len + 1.4f) / 2f));
            var basis = new Basis(Vector3.Up, Mathf.Atan2(outward.X, outward.Z));
            var first = start - dir * ((n * 2f - len) / 2f) + dir * 1f;
            for (var i = 0; i < n; i++)
            {
                var p = first + dir * (i * 2f) + outward * Out;
                if (!_state.InPlot((int)p.X, (int)p.Z)) continue;
                bases.Add(new Transform3D(basis, p));
                for (var l = 0; l < lifts; l++)
                {
                    var at = p + new Vector3(0, l * 2f + 0.22f, 0);
                    bays.Add(new Transform3D(basis, at));
                    if (l > 0 && _detail >= 2) nets.Add(new Transform3D(basis, at));
                }
            }
        }
        Face(new Vector3(b.X, 0, b.Z + b.D), Vector3.Right, b.W, Vector3.Back);
        Face(new Vector3(b.X, 0, b.Z), Vector3.Right, b.W, Vector3.Forward);
        Face(new Vector3(b.X, 0, b.Z), Vector3.Back, b.D, Vector3.Left);
        Face(new Vector3(b.X + b.W, 0, b.Z), Vector3.Back, b.D, Vector3.Right);
        var range = new[] { 120f, 200f, 320f }[Math.Clamp(_detail, 0, 2)];
        Assets.Many(root, Assets.Mesh("made/scaffold_bay.glb", SiteMat), bays, null, true, range);
        Assets.Many(root, Assets.Mesh("made/scaffold_base.glb", SiteMat), bases, null, false, range * 0.5f);
        if (nets.Count > 0) Assets.Many(root, Assets.Mesh("made/scaffold_net.glb", SiteMat), nets, null, false, range);
    }

    /// <summary>Can site gear stand on this cell: on the plot, open ground, no building, object, duct or road.</summary>
    bool SiteFree(int x, int z)
    {
        if (!_state.InPlot(x, z) || x < 1 || z < 1 || x >= _state.PlotSize - 1 || z >= _state.PlotSize - 1) return false;
        var s = _state.SurfaceAt(x, z);
        if (s is not (Surface.Grass or Surface.Yard)) return false;
        return _state.BuildingAt(x, z) == null && _state.ObjectAt(x, z) == null;
    }

    /// <summary>The site around a building going up: fence, compound and lighting tower (the scaffold is drawn by the caller).</summary>
    void SiteDressing(Node3D root, Building b)
    {
        if (!Assets.Has("made/site_fence.glb")) return;
        // the compound goes on the side with the most free ground in a 6 m strip
        var sides = new[] { (dx: 0, dz: 1), (0, -1), (1, 0), (-1, 0) };
        var best = -1; var bestFree = 0.0;
        for (var i = 0; i < 4; i++)
        {
            var (dx, dz) = sides[i];
            int free = 0, all = 0;
            for (var d = 3; d < 9; d++)
                for (var t = 0; t < (dx != 0 ? b.D : b.W); t++)
                {
                    var x = dx > 0 ? b.X + b.W + d : dx < 0 ? b.X - 1 - d : b.X + t;
                    var z = dz > 0 ? b.Z + b.D + d : dz < 0 ? b.Z - 1 - d : b.Z + t;
                    all++; if (SiteFree(x, z)) free++;
                }
            var share = all == 0 ? 0 : free / (double)all;
            if (share > bestFree + 0.05) { bestFree = share; best = i; }
        }
        var compound = bestFree > 0.7 ? best : -1;
        // fence: a rectangle 2.4 m out, 9.5 m out on the compound side; panels only on free ground (gaps at roads and paths)
        float x0 = b.X - 2.4f, x1 = b.X + b.W + 2.4f, z0 = b.Z - 2.4f, z1 = b.Z + b.D + 2.4f;
        if (compound == 0) z1 = b.Z + b.D + 9.5f; else if (compound == 1) z0 = b.Z - 9.5f; else if (compound == 2) x1 = b.X + b.W + 9.5f; else if (compound == 3) x0 = b.X - 9.5f;
        x0 = Math.Max(0.6f, x0); z0 = Math.Max(0.6f, z0); x1 = Math.Min(_state.PlotSize - 0.6f, x1); z1 = Math.Min(_state.PlotSize - 0.6f, z1);
        var panels = new List<Transform3D>(); var banners = new List<Transform3D>();
        var logos = new List<(Vector3 pos, float yaw, Vector3 dir)>();
        var k = 0;
        void Run(Vector3 a, Vector3 c, Vector3 outward)
        {
            var len = (c - a).Length();
            var dir = (c - a) / len;
            var n = Math.Max(1, Mathf.RoundToInt(len / 3.5f));
            var step = len / n;
            var basis = new Basis(Vector3.Up, Mathf.Atan2(outward.X, outward.Z)) * Basis.FromScale(new Vector3(step / 3.5f, 1, 1));
            for (var i = 0; i < n; i++)
            {
                var p = a + dir * (step * (i + 0.5f));
                // gaps where the fence would cross paving, buildings or objects: the site gate and roads stay open
                var ok = true;
                foreach (var f in new[] { -0.4f, 0f, 0.4f })
                {
                    var q = p + dir * (step * f);
                    var cx = (int)q.X; var cz = (int)q.Z;
                    if (!_state.InPlot(cx, cz) || _state.SurfaceAt(cx, cz) is not (Surface.Grass or Surface.Yard) || _state.ObjectAt(cx, cz) != null
                        || _state.BuildingAt(cx, cz) is { } ob && ob != b) { ok = false; break; }
                }
                if (!ok) continue;
                var xf = new Transform3D(basis, p);
                panels.Add(xf);
                if (k++ % 3 == 1 && step > 3f)
                {
                    banners.Add(xf);
                    {
                    // logo at the left of the banner as seen from outside (the quad's +x is the viewer's right)
                    var yawOut = Mathf.Atan2(outward.X, outward.Z);
                    var right = new Basis(Vector3.Up, yawOut) * Vector3.Right;
                    logos.Add((p + outward * 0.035f + new Vector3(0, 1.45f, 0) - right * 1.05f, yawOut, dir));
                }
                }
            }
        }
        Run(new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), Vector3.Back);
        Run(new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), Vector3.Forward);
        Run(new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), Vector3.Left);
        Run(new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), Vector3.Right);
        var far = new[] { 140f, 240f, 360f }[Math.Clamp(_detail, 0, 2)];
        Assets.Many(root, Assets.Mesh("made/site_fence.glb", SiteMat), panels, null, _detail > 0, far);
        Assets.Many(root, Assets.Mesh("made/site_banner.glb", SiteMat), banners, null, false, far);
        var name = _state.Options.Company ?? "";
        var size = string.IsNullOrEmpty(name) ? 0 : _font.GetStringSize(name, HorizontalAlignment.Left, -1, 96).X;
        var px = size > 0 ? Math.Min(0.006f, 1.9f / size) : 0;
        var ink = new Color(_state.Logo.Secondary).Luminance > 0.5f ? new Color("#141c26") : new Color("#f4f1ea");
        foreach (var (pos, yaw, dir) in logos.Take(_detail >= 1 ? 12 : 4))
        {
            if (LogoArt.Quad(root, pos, 0.82f, Mathf.RadToDeg(yaw)) is { } q) q.VisibilityRangeEnd = far * 0.6f;
            if (px <= 0 || _detail < 1) continue;
            // the company name printed next to the logo, reading left to right from outside
            var right = new Basis(Vector3.Up, yaw) * Vector3.Right;
            root.AddChild(new Label3D
            {
                Text = name, Font = _font, FontSize = 96, PixelSize = px, OutlineSize = 0, Modulate = ink,
                HorizontalAlignment = HorizontalAlignment.Left, Position = pos + right * 0.55f, Rotation = new Vector3(0, yaw, 0),
                Shaded = true, DoubleSided = false, VisibilityRangeEnd = far * 0.4f,
            });
        }

        if (compound < 0) return;
        // the compound: cabins and stores in a row along the strip, 3.5-8.5 m out from the facade
        var (sx, sz) = sides[compound];
        var outv = new Vector3(sx, 0, sz);
        var along = new Vector3(Math.Abs(sz), 0, Math.Abs(sx));
        var edgeStart = sx > 0 ? new Vector3(b.X + b.W, 0, b.Z) : sx < 0 ? new Vector3(b.X, 0, b.Z) : sz > 0 ? new Vector3(b.X, 0, b.Z + b.D) : new Vector3(b.X, 0, b.Z);
        var length = sx != 0 ? b.D : b.W;
        var big = b.W * b.D >= 400;
        var items = new List<(string file, float w, float d)>
        {
            ("site_cabin", 6.0f, 2.6f), ("site_toilet", 1.2f, 1.2f), ("site_toilet", 1.2f, 1.2f), ("store_container", 2.5f, 3.0f),
            ("skip_bin", 1.9f, 3.6f), ("rebar_bundle", 0.9f, 6.0f), ("pipe_stack", 1.4f, 4.0f), ("formwork_stack", 2.5f, 2.4f),
            ("cable_drum", 1.3f, 1.3f), ("site_cabin", 6.0f, 2.6f),
        };
        if (!big) items = items.Where(i => i.file is not "rebar_bundle" and not "store_container").Take(6).ToList();
        var cursor = 0.8f;
        var placed = 0;
        foreach (var (file, w, d) in items)
        {
            // long items lie with their length along the facade
            var lenAlong = file is "rebar_bundle" or "pipe_stack" or "skip_bin" ? d : w;
            var depth = file is "rebar_bundle" or "pipe_stack" or "skip_bin" ? w : d;
            if (cursor + lenAlong > length + 2f) break;
            var mid = edgeStart + along * (cursor + lenAlong / 2) + outv * (4.2f + depth / 2);
            var ok = true;
            for (var t = -lenAlong / 2 + 0.3f; t <= lenAlong / 2 - 0.3f && ok; t += 0.9f)
                for (var u = -depth / 2 + 0.3f; u <= depth / 2 - 0.3f && ok; u += 0.9f)
                {
                    var q = mid + along * t + outv * u;
                    if (!SiteFree((int)Mathf.Floor(q.X), (int)Mathf.Floor(q.Z))) ok = false;
                }
            cursor += lenAlong + 0.8f;
            if (!ok) continue;
            var n = new Node3D { Position = mid, Rotation = new Vector3(0, CabinYaw(file, outv, along), 0) };
            root.AddChild(n);
            Assets.Place(n, "made/" + file + ".glb", Vector3.Zero, 1, 0, SiteMat);
            // the first cabin on a big site gets a second one stacked on top with a stair up to it
            if (file == "site_cabin" && big && placed == 0)
            {
                Assets.Place(n, "made/site_cabin.glb", new Vector3(0, 2.62f, 0), 1, 0, SiteMat);
                Assets.Place(n, "made/site_stair.glb", new Vector3(1.9f, 0, 1.3f), 1, 0, SiteMat);
            }
            placed++;
        }
        // a lighting tower at the corner of the compound, lit at night
        var lt = edgeStart + along * Math.Min(length - 1f, cursor + 1.2f) + outv * 5.5f;
        if (SiteFree((int)lt.X, (int)lt.Z))
        {
            // the flood lights sit on the model's -z side: turn that toward the building
            var n = new Node3D { Position = lt, Rotation = new Vector3(0, Mathf.Atan2(outv.X, outv.Z), 0) };
            root.AddChild(n);
            Assets.Place(n, "made/light_tower.glb", Vector3.Zero, 1, 0, SiteMat);
            if (_detail > 0)
            {
                var spot = new SpotLight3D { Position = new Vector3(0, 7.7f, -1.0f), SpotRange = 30, SpotAngle = 60, LightColor = new Color("#fff1d6"), LightEnergy = 0, ShadowEnabled = false, Visible = false };
                spot.RotationDegrees = new Vector3(-50, 0, 0);
                spot.AddToGroup(NightLightGroup);
                n.AddChild(spot);
                _lampEnergy = -1;
            }
        }
    }

    /// <summary>Cabins and containers turn their door side (+z) away from the building, toward the site gate.</summary>
    static float CabinYaw(string file, Vector3 outv, Vector3 along) => file switch
    {
        "rebar_bundle" or "pipe_stack" or "skip_bin" => Mathf.Atan2(along.X, along.Z),
        _ => Mathf.Atan2(outv.X, outv.Z),
    };
}
