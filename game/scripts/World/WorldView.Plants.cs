using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Trees, shrubs, flowers and grass tufts from the CC0 Kenney Nature Kit, drawn with MultiMesh instancing (one draw
/// per model) and swaying in the wind in the shader (<see cref="Foliage"/>). Grass tufts and flowers only draw near the
/// camera (visibility range), so a big site stays light.
/// </summary>
public partial class WorldView
{
    /// <summary>A tree model, the material mapping for its leaves and its scale range for a mature tree.</summary>
    public record TreeKind(string File, Func<string, Material, Material> Mats, float Scale);

    public static readonly TreeKind[] Broadleaf =
    {
        new("made/tree_oak.glb", Foliage.ByName, 1f),
        new("made/tree_lime.glb", Foliage.ByName, 1f),
        new("made/tree_maple.glb", Foliage.ByName, 1f),
        new("made/tree_birch.glb", Foliage.ByName, 1f),
        new("made/tree_poplar.glb", Foliage.ByName, 0.95f),
        new("made/tree_beech.glb", Foliage.ByName, 1f),
        new("made/tree_chestnut.glb", Foliage.ByName, 1f),
        new("made/tree_alder.glb", Foliage.ByName, 1f),
        new("made/tree_cherry.glb", Foliage.ByName, 1f),
    };
    public static readonly TreeKind[] Conifer =
    {
        new("made/tree_spruce.glb", Foliage.ByName, 1f),
        new("made/tree_fir.glb", Foliage.ByName, 1f),
        new("made/tree_pine.glb", Foliage.ByName, 1f),
        new("made/tree_larch.glb", Foliage.ByName, 1f),
    };
    static readonly (string file, Func<string, Material, Material> mats)[] Tufts =
    {
        ("made/grass_tuft.glb", Foliage.ByName), ("made/grass_tall.glb", Foliage.ByName), ("made/grass_short.glb", Foliage.ByName),
    };
    static readonly (string file, Func<string, Material, Material> mats)[] Flowers =
    {
        ("made/flower_red.glb", Foliage.ByName), ("made/flower_yellow.glb", Foliage.ByName),
        ("made/flower_purple.glb", Foliage.ByName), ("made/flower_white.glb", Foliage.ByName),
    };
    public static readonly (string file, Func<string, Material, Material> mats)[] Shrubs =
    {
        ("made/bush_round.glb", Foliage.ByName), ("made/bush_wide.glb", Foliage.ByName), ("made/bush_small.glb", Foliage.ByName),
    };

    /// <summary>A slightly different shade per tree so a forest does not look copy-pasted.</summary>
    static Color Shade(Random rng)
    {
        var v = 0.88f + (float)rng.NextDouble() * 0.24f;
        var warm = (float)rng.NextDouble() * 0.08f;
        return new Color(v + warm, v, v - warm * 0.5f);
    }

    /// <summary>Draws trees at the given spots (x, z, size 0.7..1.6), mixing broadleaf and conifers.</summary>
    static void Forest(Node3D root, List<(float x, float z, float size)> spots, Random rng, float conifers = 0.3f)
    {
        var kinds = new List<TreeKind>(Broadleaf); kinds.AddRange(Conifer);
        // one MultiMesh per model and 48 m tile, so far tiles can use the simpler level-of-detail mesh
        var groups = new Dictionary<(int k, int cx, int cz), (List<Transform3D> xf, List<Color> col)>();
        foreach (var (x, z, size) in spots)
        {
            var k = rng.NextDouble() < conifers ? Broadleaf.Length + rng.Next(Conifer.Length) : rng.Next(Broadleaf.Length);
            var sc = kinds[k].Scale * size;
            var basis = new Basis(Vector3.Up, (float)rng.NextDouble() * Mathf.Tau).Scaled(new Vector3(sc, sc * (0.9f + (float)rng.NextDouble() * 0.25f), sc));
            var key = (k, (int)Mathf.Floor(x / 48), (int)Mathf.Floor(z / 48));
            if (!groups.TryGetValue(key, out var g)) groups[key] = g = (new(), new());
            g.xf.Add(new Transform3D(basis, new Vector3(x, 0, z)));
            g.col.Add(Shade(rng));
        }
        foreach (var (key, g) in groups)
            Lodded(root, kinds[key.k].File, kinds[key.k].Mats, g.xf, g.col);
    }

    // ---------------- HD plants near the camera ----------------
    /// <summary>Pairs of (HD leaf-card model, plain model) MultiMeshes: the HD one draws up to <see cref="HdPlantRange"/>
    /// metres from the camera, the plain one beyond it, with a dithered cross-fade between them.</summary>
    static readonly List<(MultiMeshInstance3D hd, MultiMeshInstance3D far)> PlantLods = new();
    /// <summary>How far the HD trees and shrubs reach, per detail level (Options › Graphics › Detail).</summary>
    static readonly float[] HdPlantReach = { 0, 85, 160 };
    static float HdPlantRange = 85;

    /// <summary>Draws a model at many spots; when an HD version ("_hd") exists it is used near the camera.</summary>
    static void Lodded(Node3D root, string file, Func<string, Material, Material> mats, List<Transform3D> xf, List<Color> col)
    {
        if (!Assets.Has(file.Replace(".glb", "_hd.glb"))) { Assets.Many(root, Assets.Mesh(file, mats), xf, col); return; }
        // split into 48 m tiles: the visibility range of a MultiMesh is measured to its whole box
        var tiles = new Dictionary<(int, int), (List<Transform3D> xf, List<Color> col)>();
        for (var i = 0; i < xf.Count; i++)
        {
            var key = ((int)Mathf.Floor(xf[i].Origin.X / 48), (int)Mathf.Floor(xf[i].Origin.Z / 48));
            if (!tiles.TryGetValue(key, out var t)) tiles[key] = t = (new(), new());
            t.xf.Add(xf[i]); t.col.Add(col[i]);
        }
        foreach (var t in tiles.Values) LoddedTile(root, file, mats, t.xf, t.col);
    }

    static void LoddedTile(Node3D root, string file, Func<string, Material, Material> mats, List<Transform3D> xf, List<Color> col)
    {
        var far = Assets.Many(root, Assets.Mesh(file, mats), xf, col);
        var hdFile = file.Replace(".glb", "_hd.glb");
        if (far == null || !Assets.Has(hdFile)) return;
        var hd = Assets.Many(root, Assets.Mesh(hdFile, mats), xf, col);
        if (hd == null) return;
        PlantLods.Add((hd, far));
        // the plain trees beyond the HD range cast a still single-surface shadow: half the shadow draw calls of the forest
        Assets.ProxyShadow(far, true);
        PlantRange(hd, far, HdPlantRange);
    }

    static void PlantRange(MultiMeshInstance3D hd, MultiMeshInstance3D far, float r)
    {
        // a MultiMesh's visibility range is measured to its whole box, so the tiles are kept small (Forest: 48 m)
        hd.Visible = r > 0;
        hd.VisibilityRangeEnd = r; hd.VisibilityRangeEndMargin = 12;
        hd.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
        far.VisibilityRangeBegin = r; far.VisibilityRangeBeginMargin = 12;
        far.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
        Assets.ProxyRange(far);
    }

    /// <summary>Sets how far the HD plants reach (0 = never, plain models only).</summary>
    static void SetPlantDetail(int detail)
    {
        HdPlantRange = HdPlantReach[Math.Clamp(detail, 0, HdPlantReach.Length - 1)];
        PlantLods.RemoveAll(p => !GodotObject.IsInstanceValid(p.hd) || !GodotObject.IsInstanceValid(p.far));
        foreach (var (hd, far) in PlantLods) PlantRange(hd, far, HdPlantRange);
    }

    /// <summary>
    /// A Dutch ditch between the road-side buildings and the fields: a row of pollard willows (knotwilgen) with now and
    /// then a weeping willow, so the open land south of the road gets its own kind of trees.
    /// </summary>
    static void Willows(Node3D root, int s)
    {
        var rng = new Random(4242);
        var pollard = new List<Transform3D>(); var pc = new List<Color>();
        var weeping = new List<Transform3D>(); var wc = new List<Color>();
        for (var x = -140f; x < s + 150; x += 6.5f + (float)rng.NextDouble() * 2.5f)
        {
            if (x > -16 && x < -2) continue;                                      // the side road
            var z = s + 66 + (float)rng.NextDouble() * 1.2f;
            var sc = 0.85f + (float)rng.NextDouble() * 0.3f;
            var xf = new Transform3D(new Basis(Vector3.Up, (float)rng.NextDouble() * Mathf.Tau).Scaled(Vector3.One * sc), new Vector3(x, 0, z));
            if (rng.NextDouble() < 0.12) { var w = xf; w.Origin = new Vector3(x, 0, z + 3); weeping.Add(w); wc.Add(Shade(rng)); }
            else { pollard.Add(xf); pc.Add(Shade(rng)); }
        }
        Lodded(root, "made/tree_pollard.glb", Foliage.ByName, pollard, pc);
        Assets.Many(root, Assets.Mesh("made/tree_willow.glb", Foliage.ByName), weeping, wc);
    }

    /// <summary>Grass tufts and the odd flower on open land, only drawn within <paramref name="range"/> metres of the camera.</summary>
    static void Meadow(Node3D root, List<Vector2> spots, Random rng, float flowerShare = 0.08f, float range = 110, bool plot = false)
    {
        var tx = new List<Transform3D>[Tufts.Length]; var tc = new List<Color>[Tufts.Length];
        var fx = new List<Transform3D>[Flowers.Length];
        for (var i = 0; i < Tufts.Length; i++) { tx[i] = new(); tc[i] = new(); }
        for (var i = 0; i < Flowers.Length; i++) fx[i] = new();
        foreach (var p in spots)
        {
            var yaw = new Basis(Vector3.Up, (float)rng.NextDouble() * Mathf.Tau);
            if (rng.NextDouble() < flowerShare)
            {
                var f = rng.Next(Flowers.Length); var sc = 0.8f + (float)rng.NextDouble() * 0.5f;
                fx[f].Add(new Transform3D(yaw.Scaled(Vector3.One * sc), new Vector3(p.X, 0, p.Y)));
            }
            else
            {
                var t = plot ? (rng.Next(2) == 0 ? 0 : 2) : rng.Next(Tufts.Length); var sc = 0.7f + (float)rng.NextDouble() * 0.5f;
                tx[t].Add(new Transform3D(yaw.Scaled(new Vector3(sc, sc * (0.8f + (float)rng.NextDouble() * 0.6f), sc)), new Vector3(p.X, 0, p.Y)));
                tc[t].Add(Shade(rng));
            }
        }
        void Add(MultiMeshInstance3D mi) { if (mi == null) return; mi.AddToGroup(MeadowGroup); mi.Visible = GrassOn; }
        for (var i = 0; i < Tufts.Length; i++) Add(Assets.Many(root, Assets.Mesh(Tufts[i].file, Tufts[i].mats), tx[i], tc[i], false, range));
        for (var i = 0; i < Flowers.Length; i++) Add(Assets.Many(root, Assets.Mesh(Flowers[i].file, Flowers[i].mats), fx[i], null, false, range));
    }

    /// <summary>Office blocks, houses and sheds along the public road and on the horizon, instead of plain boxes.</summary>
    static void Neighbours(Node3D root, int s, Random rng)
    {
        // across the road, facing it: an office park on the left, houses in the middle, sheds on the right
        var row = new (string file, float scale)[]
        {
            ("city/building-a.glb", 11), ("city/building-f.glb", 10), ("city/building-e.glb", 10), ("city/building-g.glb", 10),
            ("city/building-b.glb", 11), ("suburb/building-type-b.glb", 7), ("suburb/building-type-d.glb", 7), ("suburb/building-type-a.glb", 7),
            ("suburb/building-type-e.glb", 7), ("industry/building-a.glb", 10), ("industry/building-c.glb", 9), ("industry/building-e.glb", 10),
            ("industry/building-b.glb", 10), ("city/building-h.glb", 11), ("city/building-d.glb", 11),
        };
        var x = -110f;
        foreach (var (file, scale) in row)
        {
            var mesh = Assets.Mesh(file);
            if (mesh == null) continue;
            var w = mesh.GetAabb().Size.X * scale;
            var d = mesh.GetAabb().Size.Z * scale;
            x += w / 2 + 4;
            // stay clear of the side road west of the plot
            if (x + w / 2 > -16 && x - w / 2 < -2) x = -2 + w / 2 + 4;
            Assets.Centered(root, file, new Vector3(x, 0, s + 12 + d / 2), scale, 180);
            x += w / 2 + 4 + (float)rng.NextDouble() * 6;
        }
        // a few taller blocks of a town in the distance, behind the fields
        var far = new[] { "city/building-skyscraper-a.glb", "city/building-skyscraper-b.glb", "city/building-c.glb", "city/building-f.glb", "city/building-g.glb" };
        for (var i = 0; i < 12; i++)
            Assets.Centered(root, far[i % far.Length], new Vector3(-150 + i * 26 + (float)rng.NextDouble() * 10, 0, s + 135 + (float)rng.NextDouble() * 25), 11, rng.Next(4) * 90);
    }

    /// <summary>
    /// The paint of the EV bays next to charging points (green with an "EV" mark). The cars themselves come and go with
    /// the staff on site (<see cref="SyncCars"/>), so a new car park starts empty.
    /// </summary>
    static void EvBays(Node3D root, List<ParkingLayout.Bay> bays)
    {
        var evPaint = new List<Transform3D>();
        foreach (var b in bays.Where(b => b.Ev))
        {
            var yaw = (float)b.Yaw;
            var centre = new Vector3((float)b.X, 0, (float)b.Z);
            var along = b.Yaw == 0;
            var size = along ? new Vector3((float)b.Width - 0.15f, 1, (float)b.Depth - 0.1f) : new Vector3((float)b.Depth - 0.1f, 1, (float)b.Width - 0.15f);
            evPaint.Add(new Transform3D(Basis.FromScale(size), centre + new Vector3(0, 0.022f, 0)));
            root.AddChild(new Label3D
            {
                Text = "EV", FontSize = 120, PixelSize = 0.008f, Modulate = new Color("#f4f6f2"), OutlineSize = 0, DoubleSided = true, Shaded = true,
                Position = centre + new Vector3(0, 0.03f, 0) + new Basis(Vector3.Up, yaw) * new Vector3(0, 0, -(float)b.Depth * 0.3f),
                Rotation = new Vector3(-Mathf.Pi / 2, yaw, 0),
            });
        }
        if (evPaint.Count > 0) Multi(root, new PlaneMesh { Size = new Vector2(1, 1) }, evPaint, new Color("#2f9e5b"), false);
    }

    /// <summary>Grass tufts and flowers on the plot's open grass, rebuilt with the layout so paving and buildings clear them.</summary>
    void PlotMeadow()
    {
        var s = _state.PlotSize;
        // the cells that get a tuft; the tufts themselves come from a fixed random stream over these cells, so the same
        // cells always give the same meadow and the drawing is kept while they stay the same
        var cells = new List<int>();
        var h = new HashCode();
        h.Add(s);
        for (var z = 0; z < s; z++)
            for (var x = 0; x < s; x++)
            {
                // hash per cell so the same cell always gets the same tufts
                var hc = (uint)(x * 73856093) ^ (uint)(z * 19349663);
                // most cells get no tuft: skip the lookups for them
                if (hc % 5 != 0) continue;
                if (_state.SurfaceAt(x, z) != Surface.Grass || _state.BuildingAt(x, z) != null || _state.InStation(x, z) || _state.ObjectAt(x, z, 0) != null) continue;
                cells.Add(z * s + x);
                h.Add(z * s + x);
            }
        Kept("Meadow", h.ToHashCode(), root =>
        {
            var rng = new Random(1234);
            var spots = new List<Vector2>(cells.Count);
            foreach (var i in cells)
            {
                int x = i % s, z = i / s;
                spots.Add(new Vector2(x + 0.1f + (float)rng.NextDouble() * 0.8f, z + 0.1f + (float)rng.NextDouble() * 0.8f));
            }
            Meadow(root, spots, rng, 0.12f, 90, plot: true);
        });
    }
}
