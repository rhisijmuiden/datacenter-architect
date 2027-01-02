using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;
using static DatacenterArchitect.World.Models;

namespace DatacenterArchitect.World;

/// <summary>
/// Builds the 3D world from the game state: surroundings, paving, fences, buildings by construction stage,
/// rooms, doors, objects, workers and trucks. Layers rebuild only when their part of the state changes.
/// </summary>
public partial class WorldView : Node3D
{
    public const float FloorH = 3.6f, Slab = 0.3f, CutH = 1.5f;
    public static float Base(int floor) => Slab + GameState.Level(floor) * FloorH;

    Node3D _static, _layout, _objects, _sites, _agentsRoot, _ghost, _pallets;
    readonly List<Node3D> _fans = new();
    readonly Dictionary<int, (Node3D node, ObjKind kind, int width)> _gates = new();
    public Overlay Overlay { get; private set; }
    MeshInstance3D _grid;
    GameState _state;
    Simulation _sim;
    int _layoutRev = -1, _objRev = -1, _stock = -1;
    double _siteTimer;
    readonly Dictionary<int, Node3D> _agentNodes = new();
    readonly List<Node3D> _cranes = new();
    RackRenderer _racks;
    readonly List<Node3D> _markers = new();
    FontFile _font;
    public DirectionalLight3D Sun { get; private set; }
    WorldEnvironment _env;
    /// <summary>The sky dome; its colours follow the time of day and the weather (UpdateSky).</summary>
    readonly ShaderMaterial _skyMat = SkyLook.Make();
    public const string MeadowGroup = "meadow";
    public static bool GrassOn = true;
    /// <summary>Options: blinking rack LEDs and moving parts (crane jibs, fans, markers).</summary>
    public bool BlinkingLights = true, MovingParts = true;

    /// <summary>Apply the visual effect switches from the Options menu.</summary>
    public void ApplyEffects(AppSettings s)
    {
        if (Sun != null) Sun.ShadowEnabled = s.Shadows;
        if (_env?.Environment != null)
        {
            _env.Environment.SsaoEnabled = s.AmbientOcclusion;
            _env.Environment.FogEnabled = s.Fog;
            // lighting quality: bounce light from walls and ground (SSIL), and full global illumination (SDFGI) on Ultra
            _env.Environment.SsilEnabled = s.Lighting >= 1;
            _env.Environment.SdfgiEnabled = s.Lighting >= 2;
            _lighting = s.Lighting;
            _poolTimer = 0;
        }
        GrassOn = s.Grass;
        if (IsInsideTree()) foreach (var n in GetTree().GetNodesInGroup(MeadowGroup)) if (n is Node3D m) m.Visible = GrassOn;
        BlinkingLights = s.BlinkingLights;
        ServerFill.SetBlinking(BlinkingLights);
        MovingParts = s.MovingParts;
        DayNight = s.DayNight; WeatherFx = s.Weather; Seasons = s.Seasons;
        _lastSeason = (Season)(-1);
        GraphicsQuality(s);
        if (IsInsideTree()) DisplaySettings.ApplyRendering(s, GetViewport());
    }

    int _viewFloor;
    bool _roofs = true;
    public int ViewFloor { get => _viewFloor; set { _viewFloor = value == GameState.BasementFloor ? value : Math.Clamp(value, 0, Catalog.MaxFloors - 1); Invalidate(); } }
    /// <summary>The basement level is in view: the ground, the outside and buildings without a basement are hidden.</summary>
    public bool Underground => _viewFloor == GameState.BasementFloor && !_roofs;
    public bool Roofs { get => _roofs; set { _roofs = value; Invalidate(); } }
    bool _fullWalls;
    /// <summary>First-person view: walls of the open floor go up to the ceiling and a ceiling closes the room.</summary>
    public bool FullWalls { get => _fullWalls; set { if (_fullWalls == value) return; _fullWalls = value; Invalidate(); } }
    public void Invalidate() { _layoutRev = -1; _objRev = -1; }

    public override void _Ready()
    {
        _env = new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                BackgroundColor = Brand.Sky,
                Sky = new Sky { SkyMaterial = _skyMat, RadianceSize = Sky.RadianceSizeEnum.Size256, ProcessMode = Sky.ProcessModeEnum.Incremental },
                ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
                SsilEnabled = true,
                SsilIntensity = 0.9f,
                SsilRadius = 4f,
                SdfgiUseOcclusion = true,
                SdfgiCascades = 4,
                SdfgiMinCellSize = 0.4f,
                SdfgiEnergy = 0.8f,
                FogSunScatter = 0.12f,
                FogAerialPerspective = 0.3f,
                // ambient light is part sky (soft blue fill from above, varies over the day) and part flat colour
                AmbientLightSource = Godot.Environment.AmbientSource.Sky,
                AmbientLightSkyContribution = 0.35f,
                AmbientLightColor = new Color("#dfeefa"),
                AmbientLightEnergy = 0.34f,
                // AgX tonemapping: natural highlight roll-off (sunlit roofs and grass no longer clip), then a gentle
                // warm grade (Look.Grade) and a little extra saturation for the friendly park-sim look
                TonemapMode = Godot.Environment.ToneMapper.Agx,
                TonemapExposure = 1.06f,
                AdjustmentEnabled = true,
                AdjustmentSaturation = 1.14f,
                AdjustmentContrast = 1.08f,
                AdjustmentColorCorrection = Look.Grade(),
                GlowEnabled = true,
                GlowIntensity = 0.45f,
                GlowBloom = 0.04f,
                GlowHdrThreshold = 1.0f,
                GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Softlight,
                // contact shadows: ambient occlusion also darkens a little in direct sun, so objects sit on the ground
                SsaoIntensity = 2.2f,
                SsaoRadius = 1.2f,
                SsaoPower = 1.6f,
                SsaoDetail = 0.7f,
                SsaoLightAffect = 0.22f,
                FogEnabled = true,
                FogLightColor = new Color("#bfe0f4"),
                FogDensity = 0.0016f,
                FogSkyAffect = 0.2f,
                SsaoEnabled = true,
            }
        };
        AddChild(_env);
        Sun = new DirectionalLight3D { ShadowEnabled = true, LightEnergy = 0.95f, LightColor = new Color("#fff0d8"), RotationDegrees = new Vector3(-52, -38, 0), LightAngularDistance = 0.8f };
        Sun.DirectionalShadowMaxDistance = 160;
        Sun.DirectionalShadowBlendSplits = true;
        Sun.ShadowBlur = 1.5f;
        AddChild(Sun);
        _font = GD.Load<FontFile>("res://assets/fonts/BarlowCondensed-SemiBold.ttf");
        Overlay = new Overlay { Name = "Overlay", Visible = false };
        AddChild(Overlay);
        foreach (var name in new[] { "Layout", "Objects", "Sites", "Agents", "Ghost", "Pallets" })
        {
            var n = new Node3D { Name = name };
            AddChild(n);
            switch (name)
            {
                case "Layout": _layout = n; break;
                case "Objects": _objects = n; break;
                case "Sites": _sites = n; break;
                case "Agents": _agentsRoot = n; break;
                case "Ghost": _ghost = n; break;
                case "Pallets": _pallets = n; break;
            }
        }
        _racks = new RackRenderer { Name = "Racks" };
        AddChild(_racks);
        SetupSky();
    }

    public void Build(GameState state, Simulation sim)
    {
        _state = state; _sim = sim;
        _static?.QueueFree();
        foreach (var n in _agentNodes.Values) n.QueueFree();
        _agentNodes.Clear();
        _racks.Clear();
        DropKeptLayout();
        _static = new Node3D { Name = "Static" };
        AddChild(_static);
        RoofTextures();
        Surroundings(_static, state.PlotSize);
        BuildGrid(_static, state.PlotSize);
        Invalidate(); _stock = -1;
        Sync(0);
    }

    // ---------------- surroundings ----------------
    void Surroundings(Node3D root, int s)
    {
        var rng = new Random(42);
        var grass = GrassMat(Brand.Grass, 40);
        var plotGrass = GrassMat(Brand.PlotGrass, 24);
        Plane(root, new Vector3(s / 2f, -0.03f, s / 2f), new Vector2(900, 900), Brand.Grass).MaterialOverride = grass;
        Plane(root, new Vector3(s / 2f, -0.02f, s / 2f), new Vector2(s, s), Brand.PlotGrass).MaterialOverride = plotGrass;
        // public road with markings and pavement
        Plane(root, new Vector3(s / 2f, -0.015f, s + 4), new Vector2(900, 6), Brand.Asphalt).MaterialOverride = SurfaceMat(Brand.Asphalt);
        for (var x = -420; x < 480; x += 6) Plane(root, new Vector3(s / 2f + x, -0.01f, s + 4), new Vector2(3, 0.18f), new Color("#ece6cc"));
        Plane(root, new Vector3(s / 2f, -0.012f, s + 7.8f), new Vector2(900, 1.6f), new Color("#c9c1b2")).MaterialOverride = SurfaceMat(new Color("#c9c1b2"));
        // side road heading north along the west of the plot
        Plane(root, new Vector3(-9, -0.014f, s / 2f - 60), new Vector2(6, 2 * s + 120), Brand.Asphalt).MaterialOverride = SurfaceMat(Brand.Asphalt);
        // plot corner posts
        foreach (var c in new[] { new Vector3(0, 0, 0), new Vector3(s, 0, 0), new Vector3(0, 0, s), new Vector3(s, 0, s) })
            Box(root, c + new Vector3(0, 0.6f, 0), new Vector3(0.25f, 1.2f, 0.25f), Brand.Power);

        // forest to the north and east: CC0 tree models, instanced per model so it stays light
        var spots = new List<(float x, float z, float size)>();
        // the clearing of the heat buyer stays open (the random draw is still taken, so the rest of the forest stays put)
        var buyer = BuyerArea(s).Grow(2);
        void Tree(float x, float z)
        {
            var size = 0.75f + (float)rng.NextDouble() * 0.45f;
            if (!buyer.HasPoint(new Vector2(x, z)) && !(x > s && z > BuyerInlet(s).Z - 3 && z < BuyerInlet(s).Z + 6 && x < s + 16)) spots.Add((x, z, size));
        }
        for (var i = 0; i < 1400; i++)
        {
            var x = -120 + (float)rng.NextDouble() * (s + 240);
            var z = -110 + (float)rng.NextDouble() * 100;
            if (z > -6) continue;
            Tree(x, z);
        }
        for (var i = 0; i < 700; i++)
        {
            var x = s + 8 + (float)rng.NextDouble() * 90;
            var z = -10 + (float)rng.NextDouble() * (s + 8);
            Tree(x, z);
        }
        for (var i = 0; i < 400; i++)
        {
            var x = -110 + (float)rng.NextDouble() * 96;
            var z = -10 + (float)rng.NextDouble() * (s + 8);
            if (x > -14) continue;
            Tree(x, z);
        }
        Forest(root, spots, rng, 0.35f);
        Willows(root, s);
        // undergrowth and grass along the forest edges and the verges outside the plot
        var verge = new List<Vector2>();
        for (var i = 0; i < 9000; i++)
        {
            var x = -40 + (float)rng.NextDouble() * (s + 80);
            var z = -40 + (float)rng.NextDouble() * (s + 80);
            if (x >= -0.5f && x <= s + 0.5f && z >= -0.5f && z <= s + 0.5f) continue;
            if (z > s + 0.5f && z < s + 9) continue; // the public road and its pavement
            if (x > -12.5f && x < -5.5f && z > -70 && z < s + 9) continue; // the side road
            verge.Add(new Vector2(x, z));
        }
        Meadow(root, verge, rng, 0.07f, 140);
        var bushXf = new List<Transform3D>[Shrubs.Length]; var bushCol = new List<Color>[Shrubs.Length];
        for (var i = 0; i < Shrubs.Length; i++) { bushXf[i] = new(); bushCol[i] = new(); }
        for (var i = 0; i < 500; i++)
        {
            // bushes along the forest edge on the north and east
            var north = rng.Next(3) > 0;
            var x = north ? -60 + (float)rng.NextDouble() * (s + 120) : s + 6 + (float)rng.NextDouble() * 6;
            var z = north ? -8 - (float)rng.NextDouble() * 6 : -8 + (float)rng.NextDouble() * (s + 8);
            var k = rng.Next(Shrubs.Length); var sc = 0.8f + (float)rng.NextDouble() * 0.6f;
            var bush = new Transform3D(new Basis(Vector3.Up, (float)rng.NextDouble() * Mathf.Tau).Scaled(Vector3.One * sc), new Vector3(x, 0, z));
            var shade = Shade(rng);
            if (!north && z > BuyerInlet(s).Z - 3 && z < BuyerInlet(s).Z + 6) continue;   // the heat pipes to the buyer pass here
            bushXf[k].Add(bush);
            bushCol[k].Add(shade);
        }
        for (var i = 0; i < Shrubs.Length; i++) Lodded(root, Shrubs[i].file, Shrubs[i].mats, bushXf[i], bushCol[i]);
        var fieldMat = Textured(new StandardMaterial3D { AlbedoColor = new Color("#b5a35a"), Roughness = 1f }, "raked_dirt", 3.5f, 30);
        // farmland south of the road
        var fields = new[] { new Color("#c9b45e"), new Color("#8fb15a"), new Color("#b8995a"), new Color("#9cbd63") };
        for (var i = 0; i < 8; i++)
        {
            var w = 40 + rng.Next(30);
            var f = Plane(root, new Vector3(-90 + i * 52, -0.025f, s + 72 + (i % 2) * 6), new Vector2(w, 50), fields[i % fields.Length]);
            if (i % 2 == 0) f.MaterialOverride = fieldMat;
        }
        SeasonMaterials(grass, plotGrass, null, null, fieldMat);
        _lastSeason = (Season)(-1);
        // neighbours along the road: an office park, a few houses and an industrial estate (CC0 Kenney city kits)
        Neighbours(root, s, rng);
        // the buyer of the waste heat in its clearing east of the plot (World/WorldView.Heat.cs)
        HeatBuyerComplex(root, s);
        // hills on the horizon and the details of the public roads (World/WorldView.Land.cs)
        Hills(root, s);
        RoadDetail(root, s);
        StreetLamps(root, s);
    }

    static MultiMeshInstance3D Multi(Node3D root, Mesh mesh, List<Transform3D> xf, Color c, bool shadow = true)
    {
        if (xf.Count == 0) return null;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = xf.Count };
        Assets.Fill(mm, xf);
        var mi = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = Mat(c, 0.9f), CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
        root.AddChild(mi);
        return mi;
    }

    static MultiMeshInstance3D MultiMat(Node3D root, Mesh mesh, List<Transform3D> xf, Material mat)
    {
        if (xf.Count == 0) return null;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = xf.Count };
        Assets.Fill(mm, xf);
        var mi = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        root.AddChild(mi);
        return mi;
    }

    static NoiseTexture2D _grain;
    static readonly Dictionary<(Color, float), StandardMaterial3D> GrainMats = new();

    /// <summary>
    /// A soft, seamless mottle (light and dark patches) so big flat areas such as grass and asphalt are not one flat colour.
    /// Projected in world space, so the pattern has the same size everywhere. The colour still comes from AlbedoColor (seasons tint it).
    /// </summary>
    public static NoiseTexture2D Grain => _grain ??= new NoiseTexture2D
    {
        Width = 256, Height = 256, Seamless = true, GenerateMipmaps = true,
        Noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.012f, FractalOctaves = 4, Seed = 7 },
        ColorRamp = new Gradient { Colors = new[] { new Color(0.72f, 0.75f, 0.7f), new Color(1.1f, 1.1f, 1.05f) }, Offsets = new[] { 0f, 1f } },
    };

    /// <summary>Apply the mottle to a material: one pattern repeat every <paramref name="metres"/>.</summary>
    public static StandardMaterial3D Grained(StandardMaterial3D m, float metres)
    {
        m.AlbedoTexture = Grain;
        m.Uv1Triplanar = true; m.Uv1WorldTriplanar = true;
        m.Uv1Scale = Vector3.One / metres;
        return m;
    }

    static StandardMaterial3D GrainMat(Color c, float metres, float rough = 0.95f)
    {
        if (GrainMats.TryGetValue((c, metres), out var m)) return m;
        return GrainMats[(c, metres)] = Grained(new StandardMaterial3D { AlbedoColor = c, Roughness = rough }, metres);
    }

    static MeshInstance3D Plane(Node3D parent, Vector3 pos, Vector2 size, Color c)
    {
        var m = new MeshInstance3D { Mesh = new PlaneMesh { Size = size }, Position = pos, MaterialOverride = Mat(c, 1f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        parent.AddChild(m);
        return m;
    }

    void BuildGrid(Node3D root, int s)
    {
        var im = new ImmediateMesh();
        im.SurfaceBegin(Mesh.PrimitiveType.Lines);
        for (var i = 0; i <= s; i++)
        {
            im.SurfaceAddVertex(new Vector3(i, 0.03f, 0)); im.SurfaceAddVertex(new Vector3(i, 0.03f, s));
            im.SurfaceAddVertex(new Vector3(0, 0.03f, i)); im.SurfaceAddVertex(new Vector3(s, 0.03f, i));
        }
        im.SurfaceEnd();
        _grid = new MeshInstance3D { Mesh = im, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _grid.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(1, 1, 1, 0.18f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        root.AddChild(_grid);
    }

    public bool GridVisible { get => _grid?.Visible ?? false; set { if (_grid != null) _grid.Visible = value; } }

    /// <summary>Grid height follows the floor being viewed.</summary>
    void PlaceGrid() { if (_grid != null) _grid.Position = new Vector3(0, _viewFloor == 0 ? 0 : Base(_viewFloor) + 0.02f, 0); }

    // ---------------- per-frame sync ----------------
    public void Sync(double delta)
    {
        if (_state == null) return;
        using (Prof.Go("world.SyncLogo")) SyncLogo();
        using (Prof.Go("world.SyncHallTenants")) SyncHallTenants();
        if (_layoutRev != _state.LayoutRevision) { _layoutRev = _state.LayoutRevision; using (Prof.Go("world.RebuildLayout")) RebuildLayout(); _siteTimer = 0; _lampEnergy = -1; }
        if (_objRev != _state.Revision) { _objRev = _state.Revision; using (Prof.Go("world.RebuildObjects")) RebuildObjects(); _lampEnergy = -1; }
        _siteTimer -= delta;
        if (_siteTimer <= 0) { _siteTimer = 0.35; using (Prof.Go("world.RebuildSites")) RebuildSites(); using (Prof.Go("world.SyncBackbone")) SyncBackbone(); }
        if (_stock != _state.MaterialStock) { _stock = _state.MaterialStock; RebuildPallets(); }
        using (Prof.Go("world.SyncAgents")) SyncAgents(delta);
        using (Prof.Go("world.SyncBikes")) SyncBikes();
        using (Prof.Go("world.Animate")) Animate(delta);
        using (Prof.Go("world.UpdateSky")) UpdateSky(delta);
        using (Prof.Go("world.UpdateSmoke")) UpdateSmoke(delta);
        using (Prof.Go("world.SyncDisasters")) SyncDisasters(delta);
        using (Prof.Go("world.SyncTours")) SyncTours(delta);
        using (Prof.Go("world.SyncLifecycle")) SyncLifecycle(delta);
        using (Prof.Go("world.SyncInspect")) SyncInspect(delta);
        using (Prof.Go("world.IndoorLights")) IndoorLights(delta);
        using (Prof.Go("world.WindowDaylight")) WindowDaylight(delta);
        using (Prof.Go("world.Overlay")) Overlay.Sync(_state, delta);
    }

    // ---------------- buildings ----------------
    /// <summary>Interior view for a building: roofs off and it is tall enough for the viewed floor.</summary>
    bool Open(Building b) => !_roofs && b.HasFloor(_viewFloor);

    public static Color WallColor(Building b) => b.Facade switch
    {
        Facade.Brick => new Color("#b5654a"),
        Facade.Glass => new Color("#7fa9c6"),
        Facade.Cladding => new Color("#b8c2c9"),
        _ => b.Kind == BuildingKind.Office ? new Color("#cfcac2") : new Color("#cfd4d8"),
    };

    /// <summary>
    /// Lighting is placed automatically: LED strips across data halls every 3 m, square panels in other rooms.
    /// In first person the strips hang just under the services and the panels sit in the tile ceiling; every fixture
    /// is remembered so the walker's light pool (WorldView.Indoor) can light the nearest ones for real.
    /// </summary>
    void RoomLights(Node3D root, Room r, float y)
    {
        // only under a ceiling: in the cut-away overview the fittings would float as dark plates above the low walls
        if (!_fullWalls) return;
        var xf = new List<Transform3D>();
        var hall = r.Type == RoomType.DataHall;
        var hang = hall ? 3.05f : FloorH - 0.135f;
        if (hall)
        {
            for (var z = r.Z + 1; z < r.Z + r.D - 1; z += 3)
                foreach (var (x0, x1) in Spans(Enumerable.Range(r.X, r.W).Where(x => r.Contains(x, z))))
                {
                    var len = Math.Max(0.6f, x1 - x0 + 1 - 1.2f);
                    var mid = new Vector3((x0 + x1 + 1) / 2f, y + hang, z + 0.5f);
                    xf.Add(new Transform3D(Basis.Identity.Scaled(new Vector3(len, 1, 1)), mid));
                    var n = Math.Max(1, (int)Math.Round(len / 3.5f));
                    for (var i = 0; i < n; i++) _fixtures.Add((mid + new Vector3(-len / 2 + len * (i + 0.5f) / n, 0, 0), r.Floor, true));
                }
        }
        else
        {
            for (var x = r.X + 1; x < r.X + r.W; x += 3)
                for (var z = r.Z + 1; z < r.Z + r.D; z += 3)
                    if (r.Contains(x, z))
                    {
                        var at = new Vector3(x + 0.5f, y + hang, z + 0.5f);
                        xf.Add(new Transform3D(Basis.Identity, at));
                        _fixtures.Add((at, r.Floor, false));
                    }
        }
        if (xf.Count == 0) return;
        Mesh housing, diffuser;
        if (hall)
        {
            housing = new BoxMesh { Size = new Vector3(1, 0.06f, 0.16f) };
            diffuser = new BoxMesh { Size = new Vector3(0.98f, 0.012f, 0.1f) };
        }
        else
        {
            housing = new BoxMesh { Size = new Vector3(0.62f, 0.02f, 0.62f) };
            diffuser = new BoxMesh { Size = new Vector3(0.56f, 0.012f, 0.56f) };
        }
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = housing, InstanceCount = xf.Count };
        var md = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = diffuser, InstanceCount = xf.Count };
        Assets.Fill(mm, xf);
        Assets.Fill(md, xf.Select(t => t.Translated(new Vector3(0, -0.032f, 0))).ToList());
        // in the overview the office panels are seen from above: no dark housing, just the glowing panel
        if (hall || _fullWalls)
            root.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = Mat(new Color("#3b434b"), 0.5f, 0.5f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        root.AddChild(new MultiMeshInstance3D { Multimesh = md, MaterialOverride = hall ? HallLook.Diffuser : OfficeDiffuser, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        // hangers for the hall strips in first person
        if (hall && _fullWalls)
        {
            var rods = new List<Transform3D>();
            foreach (var t in xf)
            {
                var half = t.Basis.Scale.X / 2 - 0.2f;
                foreach (var sx in new[] { -half, half })
                    rods.Add(new Transform3D(Basis.Identity.Scaled(new Vector3(1, FloorH - 0.12f - hang, 1)), t.Origin + new Vector3(sx, (FloorH - 0.12f - hang) / 2, 0)));
            }
            Multi(root, new CylinderMesh { TopRadius = 0.006f, BottomRadius = 0.006f, Height = 1f, RadialSegments = 4 }, rods, new Color("#9aa2a8"), false);
        }
    }

    void RebuildLayout()
    {
        using (Prof.Go("lay.free")) foreach (var c in _layout.GetChildren()) c.QueueFree();
        // a badge stays valid when the view rebuilds (walking into a building switches to full walls)
        _grantedDoors.Clear();
        foreach (var dl in _doorLeaves) if (dl.Door != null && dl.Granted > 0) _grantedDoors[dl.Door.Id] = dl.Granted;
        _doorLeaves.Clear();
        _fixtures.Clear();
        _innerWindows.Clear();
        _roomGlows = 0;
        PlaceGrid();
        var under = Underground;
        foreach (var c in _static.GetChildren().OfType<Node3D>()) if (c != _grid) c.Visible = !under;
        if (_sites != null) _sites.Visible = !under;
        if (_pallets != null) _pallets.Visible = !under;
        if (_bikes != null) _bikes.Visible = !under;
        if (_dockRoot != null) _dockRoot.Visible = !under;
        if (_keptRoot2 != null && IsInstanceValid(_keptRoot2)) _keptRoot2.Visible = !under;
        if (under)
        {
            Underworld(_layout);
            foreach (var b in _state.Buildings.Where(b => b.Stage == Stage.Done && b.Basement)) DoneBuilding(_layout, b);
            return;
        }
        _curveCells = _state.Curves.SelectMany(c => c.Cells).ToHashSet();
        // paving, the meadow on the plot and the fences are the slow parts of a layout rebuild (tens of milliseconds on a
        // big plot) and most layout changes (a wall, a room, a door) leave them alone: they are drawn again only when
        // what they read changed
        int surfSig; using (Prof.Go("lay.SurfacesSig")) surfSig = SurfacesSig();
        using (Prof.Go("lay.Surfaces")) Kept("Surfaces", surfSig, Surfaces);
        using (Prof.Go("lay.DuctCovers")) DuctCovers(_layout);
        using (Prof.Go("lay.DockBays")) DockBays(_layout);
        using (Prof.Go("lay.PlotMeadow")) PlotMeadow();
        using (Prof.Go("lay.Fences")) FencesLayer();
        foreach (var b in _state.Buildings.Where(b => b.Stage == Stage.Done)) using (Prof.Go("lay.DoneBuilding")) DoneBuilding(_layout, b);
    }

    /// <summary>Layout parts that survive a layout rebuild while the inputs in their signature stay the same.</summary>
    readonly Dictionary<string, (Node3D node, int sig)> _keptParts = new();
    Node3D _keptRoot2;

    /// <summary>Draws a layout part under its own node, or keeps last time's node when its signature is unchanged.</summary>
    void Kept(string name, int sig, Action<Node3D> build)
    {
        if (_keptRoot2 == null || !IsInstanceValid(_keptRoot2)) { _keptRoot2 = new Node3D { Name = "LayoutKept" }; AddChild(_keptRoot2); _keptParts.Clear(); }
        if (_keptParts.TryGetValue(name, out var k) && k.sig == sig && IsInstanceValid(k.node)) return;
        if (k.node != null && IsInstanceValid(k.node)) k.node.QueueFree();
        var n = new Node3D { Name = name };
        _keptRoot2.AddChild(n);
        build(n);
        _keptParts[name] = (n, sig);
    }

    /// <summary>Forgets every kept layout part (a new game or another campus).</summary>
    void DropKeptLayout()
    {
        if (_keptRoot2 != null && IsInstanceValid(_keptRoot2)) _keptRoot2.QueueFree();
        _keptRoot2 = null;
        _keptParts.Clear();
    }

    /// <summary>Paint colour per surface; also used for the build menu thumbnails.</summary>
    public static readonly Dictionary<Surface, Color> SurfaceColors = new()
    {
        [Surface.Asphalt] = Brand.Asphalt, [Surface.Parking] = new Color("#575d66"), [Surface.Footpath] = new Color("#d8ccb4"),
        [Surface.BikePath] = new Color("#b4544a"), [Surface.Yard] = new Color("#b9aa8c"),
    };

    /// <summary>Post colour, panel colour and panel thickness per fence type.</summary>
    public static (Color post, Color panel, float thick) FenceStyle(FenceType type) => type switch
    {
        FenceType.Mesh => (new Color("#8d969c"), new Color("#a9b2b8", 0.55f), 0.03f),
        FenceType.Welded => (new Color("#2f5a3b"), new Color("#3d6b4a", 0.7f), 0.04f),
        FenceType.Palisade => (new Color("#262c31"), new Color("#2c3338", 0.88f), 0.06f),
        FenceType.Wall => (new Color("#b8b0a2"), new Color("#c4bcae"), 0.3f),
        _ => (new Color("#3a4046"), new Color(Brand.Amber, 0.35f), 0.02f),
    };

    /// <summary>
    /// What the paving drawing reads: the surface grid, curves, building footprints, the grid station and the EV chargers.
    /// When none of it changed the paving from last time stays (see <see cref="Kept"/>).
    /// </summary>
    int SurfacesSig()
    {
        var h = new HashCode();
        h.Add(_state.PlotSize);
        h.Add(_state.GridStation);
        h.AddBytes(_state.Surfaces);
        foreach (var b in _state.Buildings) { h.Add(b.X); h.Add(b.Z); h.Add(b.W); h.Add(b.D); }
        foreach (var c in _state.Curves) { h.Add(c.Ax); h.Add(c.Az); h.Add(c.Cx); h.Add(c.Cz); h.Add(c.Bx); h.Add(c.Bz); h.Add(c.Width); h.Add(c.Surface); }
        foreach (var o in Commute.Chargers(_state)) { h.Add(o.X); h.Add(o.Z); }
        return h.ToHashCode();
    }

    void Surfaces(Node3D root)
    {
        var s = _state.PlotSize;
        var cols = SurfaceColors;
        var stripes = new List<Transform3D>();
        // one pass over the plot: the surface each cell shows (-1 where a curve strip paves it) and whether it is open
        // grass, so drawing each surface type below needs no searches per cell
        var eff = new int[s * s];
        var open = new bool[s * s];
        var present = new HashSet<Surface>();
        var byType = new Dictionary<Surface, List<int>>();
        var bAt = new bool[s * s];
        foreach (var b in _state.Buildings)
            for (var z = Math.Max(0, b.Z); z < Math.Min(s, b.Z + b.D); z++)
                for (var x = Math.Max(0, b.X); x < Math.Min(s, b.X + b.W); x++)
                    if (b.Contains(x, z)) bAt[z * s + x] = true;
        for (var z = 0; z < s; z++)
            for (var x = 0; x < s; x++)
            {
                var i = z * s + x;
                var t = _state.SurfaceAt(x, z);
                eff[i] = _curveCells.Contains(i) ? -1 : (int)t;
                if (eff[i] >= 0)
                {
                    present.Add(t);
                    if (!byType.TryGetValue(t, out var list)) byType[t] = list = new List<int>();
                    list.Add(i);
                }
                open[i] = t == Surface.Grass && !bAt[i] && !_state.InStation(x, z);
            }
        using (Prof.Go("sf.smooth")) foreach (var k in cols.Keys) if (present.Contains(k)) SmoothSurface(root, k, cols[k], eff, open, byType[k]);
        foreach (var c in _state.Curves) CurveStrip(root, c, cols[c.Surface]);
        using (Prof.Go("sf.drive")) Driveways(root, s);
        var pLines = Prof.Go("sf.lines");
        // bay lines need parking cells and centre lines asphalt: skip the passes over the plot when there are none
        if (present.Contains(Surface.Parking))
            stripes.AddRange(ParkingStripes(ParkingLayout.Lines(s, (x, z) => _state.SurfaceAt(x, z) == Surface.Parking && !_curveCells.Contains(z * s + x),
                (x, z) => _state.SurfaceAt(x, z) == Surface.Asphalt || _curveCells.Contains(z * s + x)), 0.02f));
        if (present.Contains(Surface.Asphalt)) stripes.AddRange(RoadCentreLines(s, 0.02f));
        Multi(root, new PlaneMesh { Size = new Vector2(1, 1) }, stripes, new Color("#f2f2ee"), false);
        pLines.Dispose();
        // only bays beside a charger are painted
        if (present.Contains(Surface.Parking) && Commute.Chargers(_state).Any()) using (Prof.Go("sf.ev")) EvBays(root, ParkingLayout.SiteBays(_state));
    }

    /// <summary>
    /// Draws one surface type as a single mesh with rounded edges: a cell corner that sticks out into grass
    /// becomes a quarter circle, and a grass corner tucked between two cells of the surface gets a fillet.
    /// Painted squares, L-turns and diagonal steps so read as flowing paths and roads.
    /// </summary>
    static readonly (int sx, int sz)[] Corners = { (1, 1), (-1, 1), (1, -1), (-1, -1) };

    void SmoothSurface(Node3D root, Surface t, Color c, int[] eff, bool[] open, List<int> cells)
    {
        var n = _state.PlotSize;
        const int seg = 6; const float r = 0.5f, y = 0.012f;
        // straight into vertex arrays: a SurfaceTool call per vertex is slow over a whole plot
        var verts = new List<Vector3>();
        void Tri(Vector2 a, Vector2 b, Vector2 d)
        {
            // clockwise seen from above is Godot's front face
            if ((b - a).Cross(d - a) < 0) (b, d) = (d, b);
            verts.Add(new Vector3(a.X, y, a.Y)); verts.Add(new Vector3(b.X, y, b.Y)); verts.Add(new Vector3(d.X, y, d.Y));
        }
        Vector2 Arc(Vector2 ctr, int sx, int sz, int i)
        {
            var ang = Mathf.Pi / 2 * i / seg;
            return ctr + new Vector2(sx * r * Mathf.Cos(ang), sz * r * Mathf.Sin(ang));
        }
        // only cells of this surface and the cells next to them can draw anything: visit those, in plot order
        var visit = new List<int>(cells.Count * 3);
        var marked = new bool[n * n];
        void Mark(int x, int z) { if (x < 0 || z < 0 || x >= n || z >= n || marked[z * n + x]) return; marked[z * n + x] = true; visit.Add(z * n + x); }
        foreach (var i in cells) { int x = i % n, z = i / n; Mark(x, z); Mark(x - 1, z); Mark(x + 1, z); Mark(x, z - 1); Mark(x, z + 1); }
        visit.Sort();
        foreach (var vi in visit)
            {
                int x = vi % n, z = vi / n;
                var ctr = new Vector2(x + 0.5f, z + 0.5f);
                // cells paved by a curve are drawn by its smooth strip instead
                var mine = eff[z * n + x] == (int)t;
                if (!mine && !Open(x, z)) continue;
                foreach (var (sx, sz) in Corners)
                {
                    var corner = ctr + new Vector2(sx * 0.5f, sz * 0.5f);
                    if (mine)
                    {
                        // round only a corner that sticks out into open grass on both sides and diagonally
                        if (Open(x + sx, z) && Open(x, z + sz) && Open(x + sx, z + sz))
                            for (var i = 0; i < seg; i++) Tri(ctr, Arc(ctr, sx, sz, i), Arc(ctr, sx, sz, i + 1));
                        else
                        {
                            var ex = ctr + new Vector2(sx * 0.5f, 0); var ez = ctr + new Vector2(0, sz * 0.5f);
                            Tri(ctr, ex, corner); Tri(ctr, corner, ez);
                        }
                    }
                    else if (Is(x + sx, z) && Is(x, z + sz))
                        // fillet in a grass corner between two cells of this surface
                        for (var i = 0; i < seg; i++) Tri(corner, Arc(ctr, sx, sz, i), Arc(ctr, sx, sz, i + 1));
                }
            }
        if (verts.Count == 0) return;
        root.AddChild(new MeshInstance3D { Mesh = FlatMesh(verts), MaterialOverride = SurfaceMat(c), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        bool Is(int x, int z) => _state.InPlot(x, z) && eff[z * n + x] == (int)t;
        // grass with nothing on it; outside the plot counts as closed so edges stay straight
        bool Open(int x, int z) => _state.InPlot(x, z) && open[z * n + x];
    }

    HashSet<int> _curveCells = new();

    /// <summary>A mesh of loose triangles lying flat, all facing up: what a SurfaceTool with an up normal commits, built in one go.</summary>
    static ArrayMesh FlatMesh(List<Vector3> verts)
    {
        var normals = new Vector3[verts.Count];
        Array.Fill(normals, Vector3.Up);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        var m = new ArrayMesh();
        m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return m;
    }

    /// <summary>A curve drawn as a smooth strip with round ends, only where its cells are still paved.</summary>
    void CurveStrip(Node3D root, CurvePath c, Color col, float y = 0.013f)
    {
        var n = _state.PlotSize;
        var mesh = StripMesh(c, y, t =>
        {
            var (px, pz) = c.At(t);
            int x = (int)Math.Floor(px), z = (int)Math.Floor(pz);
            // keep the strip where this curve, or other paving of the same kind, still lies
            return _state.InPlot(x, z) && _state.SurfaceAt(x, z) == c.Surface;
        });
        if (mesh == null) return;
        root.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = SurfaceMat(col), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        if (c.Surface == Surface.Asphalt && c.Width >= Nav.TwoLaneWidth)
        {
            // dashed centre line on two-lane roads (traffic keeps right)
            var dash = new CurvePath { Ax = c.Ax, Az = c.Az, Cx = c.Cx, Cz = c.Cz, Bx = c.Bx, Bz = c.Bz, Width = 0.14 };
            var len = c.Length;
            var line = StripMesh(dash, y + 0.004f, t => (t * len / 1.5) % 2 < 1 && t > 0.04 && t < 0.96, caps: false);
            if (line != null) root.AddChild(new MeshInstance3D { Mesh = line, MaterialOverride = Mat(new Color("#ece6cc"), 0.9f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    /// <summary>Triangle strip along a curve, with half-disc caps at both ends.</summary>
    static ArrayMesh StripMesh(CurvePath c, float y, Func<double, bool> keep, bool caps = true)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetNormal(Vector3.Up);
        var any = false;
        void Tri(Vector2 a, Vector2 b, Vector2 d)
        {
            if ((b - a).Cross(d - a) < 0) (b, d) = (d, b);
            st.AddVertex(new Vector3(a.X, y, a.Y)); st.AddVertex(new Vector3(b.X, y, b.Y)); st.AddVertex(new Vector3(d.X, y, d.Y));
            any = true;
        }
        var hw = (float)c.Width / 2;
        (Vector2 l, Vector2 r, Vector2 p, Vector2 dir) Edge(double t)
        {
            var (px, pz) = c.At(t); var (dx, dz) = c.Tangent(t);
            var p = new Vector2((float)px, (float)pz); var d = new Vector2((float)dx, (float)dz);
            var nrm = new Vector2(-d.Y, d.X) * hw;
            return (p + nrm, p - nrm, p, d);
        }
        var ts = c.Steps();
        for (var i = 0; i + 1 < ts.Count; i++)
        {
            if (!keep((ts[i] + ts[i + 1]) / 2)) continue;
            var a = Edge(ts[i]); var b = Edge(ts[i + 1]);
            Tri(a.l, a.r, b.r); Tri(a.l, b.r, b.l);
        }
        if (caps)
            foreach (var (t, sign) in new[] { (0.0, -1f), (1.0, 1f) })
            {
                if (!keep(t)) continue;
                var e = Edge(t);
                var nrm = new Vector2(-e.dir.Y, e.dir.X);
                for (var k = 0; k < 8; k++)
                {
                    float a0 = Mathf.Pi * k / 8, a1 = Mathf.Pi * (k + 1) / 8;
                    var v0 = e.p + (nrm * Mathf.Cos(a0) + e.dir * sign * Mathf.Sin(a0)) * hw;
                    var v1 = e.p + (nrm * Mathf.Cos(a1) + e.dir * sign * Mathf.Sin(a1)) * hw;
                    Tri(e.p, v0, v1);
                }
            }
        return any ? st.Commit() : null;
    }

    /// <summary>Preview of a curve being drawn: a see-through strip, its control handle, and a label.</summary>
    public void ShowGhostCurve(CurvePath c, bool ok, string text, Vector2? handle)
    {
        ClearGhost();
        var mesh = StripMesh(c, 0.07f, _ => true);
        if (mesh != null) _ghost.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = GhostMat(ok ? Brand.Ok : Brand.Critical) });
        foreach (var p in new[] { new Vector2((float)c.Ax, (float)c.Az), new Vector2((float)c.Bx, (float)c.Bz) })
            _ghost.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.25f, BottomRadius = 0.25f, Height = 0.3f }, Position = new Vector3(p.X, 0.15f, p.Y), MaterialOverride = GhostMat(Brand.Amber) });
        if (handle is { } h)
            _ghost.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.3f, Height = 0.6f }, Position = new Vector3(h.X, 0.4f, h.Y), MaterialOverride = GhostMat(Brand.Amber) });
        if (text != null)
        {
            var (mx, mz) = c.At(0.5);
            _ghost.AddChild(new Label3D
            {
                Text = text, Font = _font, FontSize = 64, PixelSize = 0.014f, OutlineSize = 14, OutlineModulate = new Color("#111D2B"),
                Modulate = Brand.Ink, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
                Position = new Vector3((float)mx, 2.2f, (float)mz),
            });
        }
    }

    /// <summary>Vehicle surface that gets a driveway onto the public road.</summary>
    static bool Drivable(Surface t) => t is Surface.Asphalt or Surface.Parking;

    /// <summary>
    /// The kerb along the public road, broken where asphalt or parking reaches the plot edge. There the
    /// strip between plot and road gets an asphalt apron with flared sides and a dropped kerb, so a
    /// driveway runs flush onto the road. The same goes for asphalt on the west edge towards the side road.
    /// </summary>
    void Driveways(Node3D root, int s)
    {
        var kerb = new Color("#b9b2a6");
        const float flare = 0.8f;
        // south edge: runs of drivable cells on the last row
        var runs = Runs(s, x => Drivable(_state.SurfaceAt(x, s - 1)));
        var from = s / 2f - 450f;
        foreach (var (a, b) in runs)
        {
            var x0 = a - flare; var x1 = b + 1 + flare;
            KerbPiece(from, x0);
            from = x1;
            // apron: full width over the verge, plus two flared wedges at the road side
            Plane(root, new Vector3((a + b + 1) / 2f, 0.004f, s + 0.55f), new Vector2(b + 1 - a, 1.1f), Brand.Asphalt);
            Plane(root, new Vector3((a + b + 1) / 2f, 0.002f, s + 0.85f), new Vector2(x1 - x0, 0.5f), Brand.Asphalt);
            Plane(root, new Vector3((a + b + 1) / 2f, 0.001f, s + 0.95f), new Vector2(x1 - x0 + 0.6f, 0.3f), Brand.Asphalt);
            // dropped kerb: a flush strip in kerb colour on either side
            Plane(root, new Vector3(x0 - 0.15f, 0.006f, s + 0.9f), new Vector2(0.3f, 0.25f), kerb);
            Plane(root, new Vector3(x1 + 0.15f, 0.006f, s + 0.9f), new Vector2(0.3f, 0.25f), kerb);
        }
        KerbPiece(from, s / 2f + 450f);

        // west edge: asphalt on the first column connects to the side road
        foreach (var (a, b) in Runs(s, z => Drivable(_state.SurfaceAt(0, z))))
        {
            Plane(root, new Vector3(-3.05f, 0.004f, (a + b + 1) / 2f), new Vector2(6.1f, b + 1 - a), Brand.Asphalt);
            Plane(root, new Vector3(-5.6f, 0.002f, (a + b + 1) / 2f), new Vector2(0.9f, b + 1 - a + 2 * flare), Brand.Asphalt);
        }

        void KerbPiece(float x0, float x1)
        {
            if (x1 - x0 < 0.05f) return;
            Box(root, new Vector3((x0 + x1) / 2f, 0.06f, s + 0.9f), new Vector3(x1 - x0, 0.12f, 0.25f), kerb);
        }
    }

    static List<(int a, int b)> Runs(int n, Func<int, bool> on)
    {
        var r = new List<(int, int)>();
        for (var i = 0; i < n; i++)
        {
            if (!on(i)) continue;
            var j = i;
            while (j + 1 < n && on(j + 1)) j++;
            r.Add((i, j));
            i = j;
        }
        return r;
    }

    void FencesLayer()
    {
        var s = _state.PlotSize;
        // one pass over the plot for every fence type at once; the signature is the fence grid plus the gates on it
        var cells = new List<(int x, int z, FenceType type)>();
        var h = new HashCode();
        h.Add(s);
        var fences = _state.Fences;
        for (var i = 0; i < fences.Length && i < s * s; i++)
        {
            if (fences[i] == (byte)FenceType.None) continue;
            int x = i % s, z = i / s;
            if (_state.FenceAt(x, z) == FenceType.None) continue;
            cells.Add((x, z, (FenceType)fences[i]));
            h.Add(i); h.Add(fences[i]); h.Add(Gate(x, z));
            // a gate next to a fence cell changes the panels there
            h.Add(Gate(x - 1, z)); h.Add(Gate(x, z - 1));
        }
        Kept("Fences", h.ToHashCode(), root =>
        {
            foreach (var (type, def) in Catalog.Fences)
            {
                var posts = new List<Transform3D>(); var panels = new List<Transform3D>();
                foreach (var (x, z, t) in cells)
                {
                    if (t != type) continue;
                    if (Gate(x, z)) continue;
                    posts.Add(new Transform3D(Basis.Identity, new Vector3(x + 0.5f, def.Height / 2, z + 0.5f)));
                    if (Linked(x + 1, z)) panels.Add(new Transform3D(Basis.Identity, new Vector3(x + 1f, def.Height / 2, z + 0.5f)));
                    if (Linked(x, z + 1)) panels.Add(new Transform3D(Basis.Identity.Rotated(Vector3.Up, Mathf.Pi / 2), new Vector3(x + 0.5f, def.Height / 2, z + 1f)));
                    if (Linked(x - 1, z) && Gate(x - 1, z)) panels.Add(new Transform3D(Basis.Identity, new Vector3(x, def.Height / 2, z + 0.5f)));
                    if (Linked(x, z - 1) && Gate(x, z - 1)) panels.Add(new Transform3D(Basis.Identity.Rotated(Vector3.Up, Mathf.Pi / 2), new Vector3(x + 0.5f, def.Height / 2, z)));
                }
                if (posts.Count == 0 && panels.Count == 0) continue;
                var (postCol, panelCol, thick) = FenceStyle(type);
                // modelled fence panels and posts (tools/models/blender/infra.py), standing on the ground
                var file = "made/fence_" + type.ToString().ToLowerInvariant();
                var panelMesh = Assets.Mesh(file + "_panel.glb", Models.MadeMat);
                var postMesh = Assets.Mesh(file + "_post.glb", Models.MadeMat);
                if (panelMesh != null && postMesh != null)
                {
                    Transform3D Ground(Transform3D t) => new(t.Basis, new Vector3(t.Origin.X, 0, t.Origin.Z));
                    Assets.Many(root, postMesh, posts.Select(Ground).ToList());
                    Assets.Many(root, panelMesh, panels.Select(Ground).ToList());
                    continue;
                }
                Multi(root, new BoxMesh { Size = new Vector3(0.1f, def.Height, 0.1f) }, posts, postCol);
                Multi(root, new BoxMesh { Size = new Vector3(1f, def.Height * 0.92f, thick) }, panels, panelCol);
            }
        });
        bool Linked(int x, int z) => _state.FenceAt(x, z) != FenceType.None;
        bool Gate(int x, int z) { var g = _state.ObjectAt(x, z); return g != null && Catalog.IsGate(g.Kind); }
    }

    static readonly Color BasementWall = new("#9a9d9f");

    /// <summary>
    /// The basement level: a soil cut-away at basement depth with the concrete pits of the basements, and a faint
    /// outline of every building above so the player knows where things are on the surface.
    /// </summary>
    void Underworld(Node3D root)
    {
        var s = _state.PlotSize;
        var y = Base(GameState.BasementFloor);
        Box(root, new Vector3(s / 2f, y - 0.3f, s / 2f), new Vector3(s + 40, 0.5f, s + 40), new Color("#4a3b2c"), 1f).MaterialOverride = SurfaceMat(new Color("#4a3b2c"), 1f);
        foreach (var b in _state.Buildings.Where(b => b.Stage == Stage.Done))
        {
            Outline(root, b.X, b.Z, b.W, b.D, y + 0.03f, 0.12f, new Color(b.Basement ? Brand.Concrete : new Color("#c9b79a"), 0.8f));
            if (b.Basement) Box(root, new Vector3(b.X + b.W / 2f, y - 0.04f, b.Z + b.D / 2f), new Vector3(b.W + 0.4f, 0.08f, b.D + 0.4f), Brand.Concrete, 0.95f);
        }
    }

    void DoneBuilding(Node3D root, Building b)
    {
        var col = WallColor(b);
        var open = Open(b);
        var under = Underground;
        if (!under) Box(root, new Vector3(b.X + b.W / 2f, Slab / 2, b.Z + b.D / 2f), new Vector3(b.W + 0.2f, Slab, b.D + 0.2f), Brand.Concrete, 0.95f).MaterialOverride = SurfaceMat(Brand.Concrete, 0.95f);
        var top = open ? _viewFloor : b.Floors - 1;
        var levels = under ? new[] { GameState.BasementFloor } : Enumerable.Range(0, top + 1).ToArray();
        var parts = new FacadeParts();
        foreach (var f in levels)
        {
            var cut = open && f == _viewFloor;
            var h = cut && !_fullWalls ? CutH : FloorH;
            if (cut && _fullWalls) InteriorCeiling(root, b, f);
            if (f != 0) Box(root, new Vector3(b.X + b.W / 2f, Base(f) - 0.1f, b.Z + b.D / 2f), new Vector3(b.W, 0.2f, b.D), Brand.Concrete, 0.95f);
            if (cut) Box(root, new Vector3(b.X + b.W / 2f, Base(f) + 0.005f, b.Z + b.D / 2f), new Vector3(b.W - 0.1f, 0.01f, b.D - 0.1f), new Color("#c4c9cd"), 0.95f);
            var edges = GameState.Perimeter(b.X, b.Z, b.W, b.D).ToHashSet();
            var glass = new HashSet<(int x, int z, int dir)>();
            if (cut)
            {
                // office zones with a glass front show their door side as a glass partition; it also stands in for the
                // corridor's (or the next room's) side of that wall, only the facade and free solid walls stay solid
                var rooms = _state.Rooms.Where(r => r.Walled && r.BuildingId == b.Id && r.Floor == f && r.Stage == Stage.Done).ToList();
                var fronts = rooms.SelectMany(_state.GlassFront).ToHashSet();
                fronts.ExceptWith(edges);
                foreach (var r in rooms)
                    foreach (var e in GameState.Perimeter(r.X, r.Z, r.W, r.D)) if (!fronts.Contains(e)) edges.Add(e);
                glass.UnionWith(fronts);
                // separate inner walls and glass partitions (free walls)
                foreach (var w in _state.Walls.Where(w => w.BuildingId == b.Id && w.Floor == f && w.Stage == Stage.Done && !_state.IsPlanned(w.Id)))
                    foreach (var e in w.Edges()) (w.Glass ? glass : edges).Add(e);
            }
            var doors = _state.Doors.Where(d => d.Floor == f).ToList();
            var doorEdges = doors.SelectMany(d => d.Edges()).ToHashSet();
            using (Prof.Go("db.Walls")) Walls(root, edges.Where(e => !doorEdges.Contains(e)), Base(f), h, f == GameState.BasementFloor ? BasementWall : col, cut ? new Color("#e4e8eb") : col, b,
                cut ? (b.Kind == BuildingKind.Office ? HallLook.OfficeWall : HallLook.DcWall) : null);
            if (glass.Count > 0) using (Prof.Go("db.Glass")) GlassWalls(root, glass.Where(e => !doorEdges.Contains(e) && !edges.Contains(e)), Base(f), h);
            var perimeter = GameState.Perimeter(b.X, b.Z, b.W, b.D).ToHashSet();
            foreach (var d in doors.Where(d => d.Edges().Any(e => edges.Contains(e) || glass.Contains(e))))
                using (Prof.Go("db.Door")) DoorModel(root, d, Base(f), h, _doorLeaves, d.Edges().Any(perimeter.Contains) ? 0.25f : 0.14f,
                    cut ? (b.Kind == BuildingKind.Office ? HallLook.OfficeWall : HallLook.DcWall) : null, cut && _fullWalls, _grantedDoors);
            if (cut && _fullWalls) ExitSigns(root, doors.Where(d => d.Edges().Any(e => edges.Contains(e) || glass.Contains(e))), Base(f), h);
            if (!cut) using (Prof.Go("db.Facade")) FacadeDetail(root, b, f, parts);
            else if (_fullWalls) InnerWindows(root, b, f);
            if (cut)
                foreach (var r in _state.Rooms.Where(r => r.BuildingId == b.Id && r.Floor == f))
                {
                    using (Prof.Go("db.RoomFloor")) RoomFloor(root, r, Base(f));
                    if (r.Stage == Stage.Done) using (Prof.Go("db.RoomLights")) RoomLights(root, r, Base(f));
                    if (r.Stage == Stage.Done && !_fullWalls) using (Prof.Go("db.RoomGlow")) RoomGlow(root, r, Base(f));
                    if (r.Type == RoomType.DataHall) using (Prof.Go("db.HallSigns")) HallSigns(root, r, Base(f), h);
                }
        }
        if (!under) using (Prof.Go("db.Shell")) BuildingShell(root, b, open ? Base(_viewFloor) + (_fullWalls ? FloorH : CutH) : Base(b.Floors - 1) + FloorH, !open, parts);
        using (Prof.Go("db.Flush")) FlushFacade(root, b, parts);
        if (!open)
        {
            var roofY = Base(b.Floors - 1) + FloorH;
            Box(root, new Vector3(b.X + b.W / 2f, roofY + 0.12f, b.Z + b.D / 2f), new Vector3(b.W, 0.24f, b.D), new Color("#6f7a83")).MaterialOverride = RoofLook;
            Box(root, new Vector3(b.X + b.W / 2f, roofY + 0.27f, b.Z + b.D / 2f), new Vector3(b.W - 0.6f, 0.08f, b.D - 0.6f), new Color("#8a949c")).MaterialOverride = RoofTopLook;
            if (b.Kind == BuildingKind.Datacenter) Box(root, new Vector3(b.X + b.W / 2f, roofY - 0.25f, b.Z + b.D + 0.16f), new Vector3(b.W, 0.25f, 0.06f), Brand.Power);
            if (_state.Logo.OnBuildings) BuildingSign(root, b, roofY);
            // tall buildings carry red obstacle lights on the roof corners
            if (b.Floors >= 3)
                foreach (var (cx, cz) in new[] { (b.X + 0.4f, b.Z + 0.4f), (b.X + b.W - 0.4f, b.Z + 0.4f), (b.X + 0.4f, b.Z + b.D - 0.4f), (b.X + b.W - 0.4f, b.Z + b.D - 0.4f) })
                    WeatherCoat.AviationLight(root, new Vector3(cx, roofY + 0.95f, cz));
            // a few rooftop units so the roof is not empty, unless the player put plant there
            var roofPlant = _state.Objects.Any(o => o.Floor == GameState.RoofFloor && b.Contains(o.X, o.Z));
            for (var i = 0; i < (roofPlant || b.Raising ? 0 : Math.Min(4, b.W / 6)); i++)
                if (Assets.Place(root, "made/roof_unit.glb", new Vector3(b.X + 3 + i * 5, roofY + 0.25f, b.Z + 2.5f), 1, 0, Models.MadeMat) == null)
                    Box(root, new Vector3(b.X + 3 + i * 5, roofY + 0.75f, b.Z + 2.5f), new Vector3(2.5f, 1f, 1.6f), new Color("#e3e7ea"));
        }
    }

    /// <summary>Partition glass: clear, a faint green edge tint, sharp reflections.</summary>
    static readonly StandardMaterial3D PartitionGlass = new()
    {
        AlbedoColor = new Color(0.72f, 0.84f, 0.86f, 0.16f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        Roughness = 0.04f, Metallic = 0.25f, MetallicSpecular = 0.9f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };
    /// <summary>Frosted manifestation band at eye height, so nobody walks into the glass.</summary>
    static readonly StandardMaterial3D Frosted = new()
    {
        AlbedoColor = new Color(0.94f, 0.96f, 0.97f, 0.62f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.85f,
    };
    /// <summary>Anodised aluminium of the partition frames.</summary>
    static readonly StandardMaterial3D PartitionFrame = new() { AlbedoColor = new Color("#9aa1a7"), Roughness = 0.32f, Metallic = 0.75f };

    /// <summary>
    /// Glass partitions (free glass walls and the glass fronts of office zones): a clear pane per straight run, an
    /// aluminium head and floor track, slim mullions at every metre and a frosted band at eye height (with a thin second
    /// line above it) when the wall is drawn tall enough to show it.
    /// </summary>
    void GlassWalls(Node3D root, IEnumerable<(int x, int z, int dir)> edges, float y, float h)
    {
        var list = edges.ToList();
        foreach (var dir in new[] { 0, 1 })
            foreach (var g in list.Where(e => e.dir == dir).GroupBy(e => dir == 0 ? e.x : e.z))
            {
                var along = g.Select(e => dir == 0 ? e.z : e.x).Distinct().OrderBy(v => v).ToList();
                var start = along[0]; var prev = start;
                for (var i = 1; i <= along.Count; i++)
                {
                    if (i < along.Count && along[i] == prev + 1) { prev = along[i]; continue; }
                    GlassRun(root, dir, g.Key, start, prev - start + 1, y, h);
                    if (i < along.Count) { start = along[i]; prev = start; }
                }
            }
    }

    void GlassRun(Node3D root, int dir, int key, int start, int len, float y, float h)
    {
        Vector3 At(float along, float up) => dir == 0 ? new Vector3(key, y + up, along) : new Vector3(along, y + up, key);
        Vector3 Size(float along, float up, float across) => dir == 0 ? new Vector3(across, up, along) : new Vector3(along, up, across);
        MeshInstance3D Part(Vector3 pos, Vector3 size, Material m, bool shadow)
        {
            var mi = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = pos, MaterialOverride = m };
            if (!shadow) mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            root.AddChild(mi);
            return mi;
        }
        var mid = start + len / 2f;
        const float track = 0.06f;
        Part(At(mid, h / 2), Size(len, h - 2 * track, 0.022f), PartitionGlass, false);
        Part(At(mid, track / 2), Size(len, track, 0.09f), PartitionFrame, true);
        Part(At(mid, h - track / 2), Size(len, track, 0.09f), PartitionFrame, true);
        for (var k = 0; k <= len; k++)
            Part(At(start + k, h / 2), Size(0.045f, h - 2 * track, 0.07f), PartitionFrame, true);
        if (h > 1.2f) Part(At(mid, 1.05f), Size(len - 0.05f, 0.12f, 0.026f), Frosted, false);
        if (h > 1.6f) Part(At(mid, 1.5f), Size(len - 0.05f, 0.025f, 0.026f), Frosted, false);
    }

    /// <summary>Draw wall edges as merged runs so a long wall is one mesh.</summary>
    void Walls(Node3D root, IEnumerable<(int x, int z, int dir)> edges, float y, float h, Color outer, Color inner, Building b, Material paint = null)
    {
        var list = edges.ToList();
        var all = list.ToHashSet();
        foreach (var dir in new[] { 0, 1 })
        {
            var groups = list.Where(e => e.dir == dir).GroupBy(e => dir == 0 ? e.x : e.z);
            foreach (var g in groups)
            {
                var along = g.Select(e => dir == 0 ? e.z : e.x).OrderBy(v => v).ToList();
                var start = along[0]; var prev = start;
                for (var i = 1; i <= along.Count; i++)
                {
                    if (i < along.Count && along[i] == prev + 1) { prev = along[i]; continue; }
                    var len = prev - start + 1;
                    var isOuter = b != null && (dir == 0 ? g.Key == b.X || g.Key == b.X + b.W : g.Key == b.Z || g.Key == b.Z + b.D);
                    var c = isOuter ? outer : inner;
                    var th = isOuter ? 0.25f : 0.14f;
                    // an inner wall that meets a cross wall at its end runs on to that wall's middle, so the corner is closed
                    // (without it a corner where two walls meet showed a notch the size of the wall thickness)
                    float lo = 0, hi = 0;
                    if (!isOuter)
                    {
                        if (CrossAt(all, dir, g.Key, start)) lo = th / 2;
                        if (CrossAt(all, dir, g.Key, prev + 1)) hi = th / 2;
                    }
                    var mid = start + len / 2f + (hi - lo) / 2;
                    var span = len + (isOuter ? 0.25f : lo + hi);
                    var wall = dir == 0 ? Box(root, new Vector3(g.Key, y + h / 2, mid), new Vector3(th, h, span), c)
                        : Box(root, new Vector3(mid, y + h / 2, g.Key), new Vector3(span, h, th), c);
                    if (isOuter && (b.Facade == Facade.Glass && c == WallColor(b) ? WindowLook.Curtain : WallMat(c)) is { } wm) wall.MaterialOverride = wm;
                    if (paint != null && !isOuter) wall.MaterialOverride = paint;
                    if (paint != null && isOuter && _fullWalls)
                    {
                        // first person: the inside face of the facade gets the same paint as the inner walls
                        var inSide = dir == 0 ? (g.Key == b.X ? 1 : -1) : (g.Key == b.Z ? 1 : -1);
                        var off = th / 2 + 0.012f;
                        var lining = dir == 0 ? Box(root, new Vector3(g.Key + inSide * off, y + h / 2, start + len / 2f), new Vector3(0.02f, h, len), c)
                            : Box(root, new Vector3(start + len / 2f, y + h / 2, g.Key + inSide * off), new Vector3(len, h, 0.02f), c);
                        lining.MaterialOverride = paint;
                        lining.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    }
                    if (i < along.Count) { start = along[i]; prev = start; }
                }
            }
        }
    }

    /// <summary>Whether a wall crosses the end of a run: an edge at right angles meets grid corner (key, at) of a run in direction dir.</summary>
    static bool CrossAt(HashSet<(int x, int z, int dir)> edges, int dir, int key, int at) => dir == 0
        ? edges.Contains((key, at, 1)) || edges.Contains((key - 1, at, 1))
        : edges.Contains((at, key, 0)) || edges.Contains((at, key - 1, 0));

    /// <summary>A door leaf that swings (hinge, +1/-1 for its direction) or a roll-up curtain, and how far it is open (0..1).</summary>
    sealed class DoorLeaf
    {
        public Vector3 At; public int Floor; public bool Roll; public float Height;
        public readonly List<(Node3D hinge, float sign)> Hinges = new();
        public MeshInstance3D Curtain; public float Open;
        /// <summary>Secure doors (badge reader, mantrap) stay shut for the first-person walker until they badge in.</summary>
        public bool Secure; public int Dir; public Door Door;
        public readonly List<MeshInstance3D> Leds = new();
        /// <summary>Seconds the reader still shows green after a badge.</summary>
        public float Granted;
        public bool LedOk;
    }
    readonly List<DoorLeaf> _doorLeaves = new();
    readonly Dictionary<int, float> _grantedDoors = new();

    /// <summary>Draw a door, closed. With <paramref name="leaves"/> its moving parts are registered so it opens for people passing.</summary>
    public static void DoorModel(Node3D root, Door d, float y, float wallH) => DoorModel(root, d, y, wallH, null);

    static readonly Color FrameSteel = new("#3b4249"), FrameLight = new("#d8d8d3"), Brushed = new("#cfd3d6"), GlassDark = new("#4b5f6c");
    static readonly StandardMaterial3D ReaderIdle = Mat(new Color("#e0533f"), 0.4f, 0, true), ReaderOk = Mat(new Color("#41d17c"), 0.4f, 0, true);

    /// <summary>A door in a steel or painted frame: leaves with a kick plate, vision panel, lever handles, hinges and a closer;
    /// secure doors get a badge reader on both sides of the wall. <paramref name="depth"/> is the wall thickness the frame wraps,
    /// <paramref name="wallMat"/> paints the wall piece above a door the same as the wall, <paramref name="walk"/> drops the amber
    /// plan-view marker for a steel threshold in first person.</summary>
    static void DoorModel(Node3D root, Door d, float y, float wallH, List<DoorLeaf> leaves, float depth = 0.25f, Material wallMat = null, bool walk = false, Dictionary<int, float> granted = null)
    {
        var reg = leaves == null ? null : new DoorLeaf { Floor = d.Floor, Roll = d.Type == DoorType.RollUp, Secure = Catalog.Doors[d.Type].Secure };
        var def = Catalog.Doors[d.Type];
        var w = def.Width;
        var center = d.Dir == 0 ? new Vector3(d.X, y, d.Z + w / 2f) : new Vector3(d.X + w / 2f, y, d.Z);
        var n = new Node3D { Position = center, RotationDegrees = new Vector3(0, d.Dir == 0 ? 90 : 0, 0) };
        root.AddChild(n);
        var h = Math.Min(2.3f, wallH);
        if (reg != null) { reg.At = center; reg.Height = h; reg.Dir = d.Dir; reg.Door = d; leaves.Add(reg); }
        if (reg != null && granted != null && granted.TryGetValue(d.Id, out var g)) reg.Granted = g;
        var leaf = d.Type switch
        {
            DoorType.Fire => new Color("#b8372b"),
            DoorType.Badge or DoorType.BadgeDouble => new Color("#46525d"),
            DoorType.RollUp => new Color("#9aa4ab"),
            DoorType.Mantrap => new Color("#9fd3ee", 0.45f),
            _ => new Color("#8a6b4f"),
        };
        var steel = d.Type is DoorType.Fire or DoorType.Badge or DoorType.BadgeDouble or DoorType.RollUp or DoorType.Mantrap;
        var frame = steel ? FrameSteel : FrameLight;
        // threshold: amber marker in the overview, brushed steel strip when walking
        if (walk) Box(n, new Vector3(0, 0.006f, 0), new Vector3(w, 0.012f, depth), Brushed, 0.35f, 0.9f);
        else Box(n, new Vector3(0, 0.01f, 0), new Vector3(w, 0.02f, 0.3f), Brand.Power);
        if (wallH > 2.3f)
        {
            var lintel = Box(n, new Vector3(0, 2.3f + (wallH - 2.3f) / 2, 0), new Vector3(w, wallH - 2.3f, depth), new Color("#c9d0d6"));
            if (wallMat != null) lintel.MaterialOverride = wallMat;
        }
        // frame: two jambs and a head that stand a little proud of the wall on both sides, so the opening has depth
        const float jamb = 0.06f;
        var fd = depth + 0.03f;
        // in the cut-away view the wall stops at the door height: lift the frame a few millimetres so its top does not
        // flicker against the top of the wall around it
        var fh = h >= wallH - 0.001f ? h + 0.006f : h;
        Box(n, new Vector3(-w / 2f + jamb / 2, fh / 2, 0), new Vector3(jamb, fh, fd), frame, 0.45f, steel ? 0.55f : 0f);
        Box(n, new Vector3(w / 2f - jamb / 2, fh / 2, 0), new Vector3(jamb, fh, fd), frame, 0.45f, steel ? 0.55f : 0f);
        Box(n, new Vector3(0, fh - jamb / 2, 0), new Vector3(w, jamb, fd), frame, 0.45f, steel ? 0.55f : 0f);
        if (walk)
            // architrave round the opening on both wall faces
            foreach (var face in new[] { -1f, 1f })
            {
                var az = face * (depth / 2 + 0.008f);
                Box(n, new Vector3(-w / 2f - 0.035f, h / 2 + 0.035f, az), new Vector3(0.07f, h + 0.07f, 0.016f), frame, 0.45f, steel ? 0.55f : 0f);
                Box(n, new Vector3(w / 2f + 0.035f, h / 2 + 0.035f, az), new Vector3(0.07f, h + 0.07f, 0.016f), frame, 0.45f, steel ? 0.55f : 0f);
                Box(n, new Vector3(0, h + 0.035f, az), new Vector3(w + 0.14f, 0.07f, 0.016f), frame, 0.45f, steel ? 0.55f : 0f);
            }
        if (d.Type == DoorType.RollUp)
        {
            // closed: the curtain fills the opening; it rolls up into the drum at the top when something passes
            var curtain = Box(n, new Vector3(0, h / 2, 0), new Vector3(w - 0.1f, 1, 0.08f), leaf, 0.5f, 0.4f);
            curtain.Scale = new Vector3(1, h, 1);
            Box(n, new Vector3(0, h + 0.12f, 0.04f), new Vector3(w, 0.24f, 0.24f), new Color("#7d878e"), 0.5f, 0.5f);
            if (reg != null) reg.Curtain = curtain;
            return;
        }
        var leafH = h - jamb - 0.015f;
        var leafW = (w - 2 * jamb) / w - 0.006f;
        for (var i = 0; i < w; i++)
        {
            // closed by default; the leaves swing open for someone passing
            var left = i % 2 == 0;
            var hx = -w / 2f + jamb + i * (w - 2 * jamb) / w + (left ? 0 : (w - 2 * jamb) / w);
            var hinge = new Node3D { Position = new Vector3(hx, 0, 0) };
            n.AddChild(hinge);
            reg?.Hinges.Add((hinge, left ? -1f : 1f));
            var s = left ? 1f : -1f;
            var mid = s * leafW / 2;
            var body = Box(hinge, new Vector3(mid, 0.008f + leafH / 2, 0), new Vector3(leafW, leafH, 0.045f), leaf, d.Type == DoorType.Mantrap ? 0.1f : steel ? 0.5f : 0.55f, steel ? 0.35f : 0f);
            if (d.Type == DoorType.Mantrap) continue;
            if (!steel) body.MaterialOverride = HallLook.WoodDoor;
            body.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
            foreach (var face in new[] { -1f, 1f })
            {
                var fz = face * 0.0235f;
                // stainless kick plate at the bottom
                Box(hinge, new Vector3(mid, 0.13f, fz), new Vector3(leafW - 0.06f, 0.2f, 0.004f), Brushed, 0.4f, 0.45f);
                // vision panel: dark glass in a steel bead, offset to the handle side
                var vx = s * leafW * 0.62f;
                // (only on a full-height door: in the cut-away overview it would poke out above the low wall)
                if (leafH > 1.9f)
                {
                    Box(hinge, new Vector3(vx, 1.45f, fz), new Vector3(0.2f, 0.7f, 0.006f), frame, 0.4f, 0.6f);
                    Box(hinge, new Vector3(vx, 1.45f, fz + face * 0.002f), new Vector3(0.15f, 0.65f, 0.006f), GlassDark, 0.05f, 0.15f);
                }
                // lever handle on a round rose
                var lx = s * (leafW - 0.08f);
                var rose = Cyl(hinge, new Vector3(lx, 1.02f, fz + face * 0.008f), 0.028f, 0.014f, Brushed);
                rose.RotationDegrees = new Vector3(90, 0, 0);
                rose.MaterialOverride = Mat(Brushed, 0.3f, 0.5f);
                Box(hinge, new Vector3(lx - s * 0.06f, 1.02f, fz + face * 0.055f), new Vector3(0.13f, 0.02f, 0.022f), Brushed, 0.3f, 0.5f);
                Box(hinge, new Vector3(lx, 1.02f, fz + face * 0.032f), new Vector3(0.02f, 0.02f, 0.05f), Brushed, 0.3f, 0.5f);
            }
            // hinges and an overhead closer
            foreach (var hy in new[] { 0.25f, 1.1f, leafH - 0.2f }) Box(hinge, new Vector3(s * 0.006f, hy, 0.026f), new Vector3(0.018f, 0.1f, 0.012f), frame, 0.4f, 0.7f);
            if (leafH > 1.9f) Box(hinge, new Vector3(s * 0.22f, leafH - 0.08f, -0.05f), new Vector3(0.3f, 0.06f, 0.055f), new Color("#8d949a"), 0.4f, 0.7f);
        }
        if (d.Type is DoorType.Badge or DoorType.BadgeDouble or DoorType.Mantrap)
            foreach (var face in new[] { -1f, 1f })
            {
                // badge reader on the wall next to the handle, on both sides: a dark body, a card pad and a status LED
                var rz = face * (depth / 2 + 0.014f);
                var rx = w / 2f + 0.2f;
                Box(n, new Vector3(rx, 1.15f, rz), new Vector3(0.085f, 0.13f, 0.024f), new Color("#1f252b"), 0.35f, 0.2f);
                Box(n, new Vector3(rx, 1.13f, rz + face * 0.0125f), new Vector3(0.055f, 0.055f, 0.002f), new Color("#59636c"), 0.25f, 0.3f);
                var led = Box(n, new Vector3(rx, 1.195f, rz + face * 0.0125f), new Vector3(0.045f, 0.008f, 0.003f), Brand.Ok, 0.4f, 0, true);
                led.MaterialOverride = ReaderIdle;
                led.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                reg?.Leds.Add(led);
            }
        if (d.Type == DoorType.Mantrap)
        {
            // a round glass booth with two sliding doors: one person at a time
            Cyl(n, new Vector3(0, h / 2, 0), 0.62f, h, new Color("#9fd3ee", 0.3f));
            Cyl(n, new Vector3(0, h + 0.04f, 0), 0.66f, 0.08f, new Color("#3a4652"));
            Box(n, new Vector3(0, h + 0.09f, 0.3f), new Vector3(0.2f, 0.04f, 0.04f), Brand.Ok, glow: true);
        }
    }

    void RoomFloor(Node3D root, Room r, float y)
    {
        var col = new Color(Catalog.Rooms[r.Type].Color);
        // finished offices get the floor of their interior style (oak, dark carpet, walnut)
        if (r.Stage == Stage.Done && GameState.Furnishable(r.Type)) col = StyleColors(_state.StyleOf(r)).floor;
        // unfinished rooms are see-through, but a corridor stays strong: it is the green route the rest is planned around
        if (r.Stage != Stage.Done) col = new Color(col, r.Type == RoomType.Corridor ? 0.9f : 0.55f);
        var floors = new List<MeshInstance3D>();
        if (r.Cells.Count == 0)
            floors.Add(Box(root, new Vector3(r.X + r.W / 2f, y + 0.015f, r.Z + r.D / 2f), new Vector3(r.W - 0.12f, 0.01f, r.D - 0.12f), col, 0.95f));
        else
            // a painted room of any shape: one strip per run of cells in a row
            foreach (var row in r.CellList().GroupBy(c => c.z))
            {
                var xs = row.Select(c => c.x).OrderBy(v => v).ToList();
                var start = xs[0]; var prev = start;
                for (var i = 1; i <= xs.Count; i++)
                {
                    if (i < xs.Count && xs[i] == prev + 1) { prev = xs[i]; continue; }
                    var len = prev - start + 1;
                    floors.Add(Box(root, new Vector3(start + len / 2f, y + 0.015f, row.Key + 0.5f), new Vector3(len, 0.01f, 1f), col, 0.95f));
                    if (i < xs.Count) { start = xs[i]; prev = start; }
                }
            }
        // a finished data hall gets a light raised floor of 600 mm tiles
        if (r.Type == RoomType.DataHall && r.Stage == Stage.Done) foreach (var fl in floors) fl.MaterialOverride = HallLook.Floor;
        // finished power rooms: sealed grey concrete (WorldView.PowerRooms)
        if (IsPowerRoom(r.Type) && r.Stage == Stage.Done) foreach (var fl in floors) fl.MaterialOverride = PowerFloor;
        if (r.Type == RoomType.DataHall) { HallFloorMark(root, r, y); return; }
        var label = new Label3D
        {
            Text = Loc.T(Catalog.Rooms[r.Type].NameKey).ToUpperInvariant(),
            Font = _font, FontSize = 64, PixelSize = 0.012f, OutlineSize = 0,
            Modulate = new Color("#1d2a36", 0.55f),
            Position = LabelSpot(r, y + 0.04f),
            RotationDegrees = new Vector3(-90, 0, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Disabled,
            DoubleSided = false,
            // the name helps from above; close by it would sit under the furniture and run under the walls, so it
            // fades out as the camera comes in (and is never seen in first person)
            VisibilityRangeBegin = 20, VisibilityRangeBeginMargin = 8,
            VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self,
        };
        root.AddChild(label);
    }

    /// <summary>Where a room's name goes: the middle of its box, or for an odd-shaped painted room the cell of the room closest to that.</summary>
    static Vector3 LabelSpot(Room r, float y)
    {
        var cx = r.X + r.W / 2f; var cz = r.Z + r.D / 2f;
        if (r.Cells.Count == 0 || r.Contains((int)cx, (int)cz)) return new Vector3(cx, y, cz);
        var best = r.CellList().OrderBy(c => (c.x + 0.5f - cx) * (c.x + 0.5f - cx) + (c.z + 0.5f - cz) * (c.z + 0.5f - cz)).First();
        return new Vector3(best.x + 0.5f, y, best.z + 0.5f);
    }

    // ---------------- construction sites ----------------
    void RebuildSites()
    {
        if (_state != null)
        {
            SyncSiteBanner();
            var sig = SiteSig();
            if (sig == _siteSig && _sites.GetChildCount() > 0) return;
            _siteSig = sig;
        }
        foreach (var c in _sites.GetChildren()) c.QueueFree();
        _cranes.Clear();
        if (_state == null) return;
        if (_state.GridRequest >= 0)
        {
            var g = _state.GridStation;
            _sites.AddChild(new Label3D
            {
                Text = $"{Catalog.GridLevels[_state.GridRequest].Mva:0} MVA · {(_state.InGridQueue ? Loc.T("grid_queue_place", _state.GridQueuePlace) : Loc.T("grid_days_left", Math.Ceiling(_state.GridDaysLeft)))}",
                Font = _font, FontSize = 56, PixelSize = 0.02f, OutlineSize = 12, OutlineModulate = new Color("#111D2B"),
                Modulate = Brand.Power, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
                Position = new Vector3(g.x + g.w / 2f, 6f, g.z + g.d / 2f),
            });
            foreach (var (x, z) in new[] { (g.x - 0.3f, g.z - 0.3f), (g.x + g.w + 0.3f, g.z - 0.3f), (g.x - 0.3f, g.z + g.d + 0.3f), (g.x + g.w + 0.3f, g.z + g.d + 0.3f) })
                Cyl(_sites, new Vector3(x, 0.5f, z), 0.12f, 1f, Brand.Amber, 0.04f);
        }
        foreach (var r in _state.Rooms.Where(r => r.Upgrade != 0 && r.Floor == _viewFloor))
        {
            var b = _state.BuildingOf(r);
            if (b == null || !Open(b)) continue;
            var tape = new Color(Brand.Cooling, 0.8f);
            var y = Base(r.Floor);
            Box(_sites, new Vector3(r.X + r.W / 2f, y + 0.04f, r.Z + 0.15f), new Vector3(r.W - 0.3f, 0.02f, 0.1f), tape);
            Box(_sites, new Vector3(r.X + r.W / 2f, y + 0.04f, r.Z + r.D - 0.15f), new Vector3(r.W - 0.3f, 0.02f, 0.1f), tape);
        }
        foreach (var b in _state.Buildings.Where(b => b.Stage != Stage.Done))
        {
            if (_state.IsPlanned(b)) PlanBuilding(_sites, b);
            else SiteBuilding(_sites, b);
        }
        if (!Underground)
            foreach (var b in _state.Buildings.Where(b => b.Stage == Stage.Done && b.Raising)) RaiseSite(_sites, b);
        // planned rooms: on the floor in view (inside a planned building, or an open finished one)
        foreach (var r in _state.Rooms.Where(r => _state.IsPlanned(r)))
        {
            var b = _state.BuildingOf(r);
            if (b == null || r.Floor != _viewFloor && !(r.Floor == 0 && _state.IsPlanned(b))) continue;
            if (b.Stage == Stage.Done && !Open(b)) continue;
            PlanRoom(_sites, r);
        }
        // separate walls: planned (blueprint blue) or going up
        foreach (var w in _state.Walls.Where(w => w.Stage != Stage.Done && w.Floor == _viewFloor))
        {
            var b = _state.Buildings.FirstOrDefault(x => x.Id == w.BuildingId);
            if (b == null || (b.Stage == Stage.Done && !Open(b))) continue;
            var y = Base(w.Floor);
            if (_state.IsPlanned(w.Id)) { Walls(_sites, w.Edges(), y, 0.4f, new Color(Brand.Cooling, 0.55f), new Color(Brand.Cooling, 0.55f), null); continue; }
            if (b.Stage != Stage.Done) continue;
            var p = (float)GameState.StageProgress(w);
            if (w.Glass) GlassWalls(_sites, w.Edges(), y, Math.Max(0.12f, CutH * p));
            else Walls(_sites, w.Edges(), y, Math.Max(0.12f, CutH * p), Brand.Wall, new Color("#d5dade"), null);
            foreach (var e in w.Edges())
            {
                var mid = e.dir == 0 ? new Vector3(e.x, y + 0.03f, e.z + 0.5f) : new Vector3(e.x + 0.5f, y + 0.03f, e.z);
                Box(_sites, mid, e.dir == 0 ? new Vector3(0.5f, 0.02f, 0.9f) : new Vector3(0.9f, 0.02f, 0.5f), new Color(Brand.Amber, 0.8f));
            }
        }
        // rooms being built inside finished buildings
        foreach (var r in _state.Rooms.Where(r => r.Walled && r.Stage != Stage.Done && !_state.IsPlanned(r)))
        {
            var b = _state.BuildingOf(r);
            if (b == null || b.Stage != Stage.Done || !Open(b) || r.Floor != _viewFloor) continue;
            var p = GameState.StageProgress(r);
            var y = Base(r.Floor);
            Walls(_sites, GameState.Perimeter(r.X, r.Z, r.W, r.D).Where(e => !_state.IsOuterEdge(e)), y, Math.Max(0.12f, CutH * (float)p), Brand.Wall, new Color("#d5dade"), null);
            var tape = new Color(Brand.Amber, 0.8f);
            Box(_sites, new Vector3(r.X + r.W / 2f, y + 0.03f, r.Z + 0.1f), new Vector3(r.W, 0.02f, 0.08f), tape);
            Box(_sites, new Vector3(r.X + r.W / 2f, y + 0.03f, r.Z + r.D - 0.1f), new Vector3(r.W, 0.02f, 0.08f), tape);
        }
    }

    /// <summary>A storey going up on a finished building: new walls rising on the roof, scaffolding, a crane and the progress.</summary>
    void RaiseSite(Node3D root, Building b)
    {
        var p = (float)GameState.RaiseProgress(b);
        var col = WallColor(b);
        var y = Base(b.Floors) + 0.3f;
        var h = Math.Max(0.25f, FloorH * p);
        var edges = GameState.Perimeter(b.X, b.Z, b.W, b.D).ToList();
        Walls(root, edges, y, h, col, col, b);
        var top = y + h;
        Scaffold(root, b, top + 1);
        var ci = 0;
        foreach (var (cx, cz, reach) in CranesFor(b, _state.PlotSize))
            PlaceCrane(root, b, cx, cz, reach, Math.Max(12, (b.Floors + 1) * FloorH + 8), ci++);
        root.AddChild(new Label3D
        {
            Text = $"{Loc.T("site_raising")} {Mathf.RoundToInt(p * 100)}%",
            Font = _font, FontSize = 56, PixelSize = 0.02f, OutlineSize = 12, OutlineModulate = new Color("#111D2B"),
            Modulate = Brand.Amber, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
            Position = new Vector3(b.X + b.W / 2f, top + 3f, b.Z + b.D / 2f),
        });
    }

    void SiteBuilding(Node3D root, Building b)
    {
        var p = (float)GameState.StageProgress(b);
        var col = WallColor(b);
        // site boundary tape and dug-out ground
        Box(root, new Vector3(b.X + b.W / 2f, 0.01f, b.Z + b.D / 2f), new Vector3(b.W + 1.2f, 0.02f, b.D + 1.2f), new Color("#8b6f4e"), 1f).MaterialOverride = SurfaceMat(new Color("#8b6f4e"), 1f);
        foreach (var (x, z) in new[] { (b.X - 0.6f, b.Z - 0.6f), (b.X + b.W + 0.6f, b.Z - 0.6f), (b.X - 0.6f, b.Z + b.D + 0.6f), (b.X + b.W + 0.6f, b.Z + b.D + 0.6f) })
            Cyl(root, new Vector3(x, 0.5f, z), 0.12f, 1f, Brand.Amber, 0.04f);
        if (b.Stage == Stage.Foundation)
        {
            var rows = (int)Math.Ceiling(b.D * p);
            if (rows > 0) Box(root, new Vector3(b.X + b.W / 2f, Slab / 2, b.Z + rows / 2f), new Vector3(b.W, Slab, rows), Brand.Concrete, 0.95f).MaterialOverride = SurfaceMat(Brand.Concrete, 0.95f);
            var ex = Excavator();
            ex.Position = new Vector3(b.X + b.W * 0.3f, 0, b.Z + Math.Min(b.D - 2, rows + 2));
            ex.RotationDegrees = new Vector3(0, 200, 0);
            root.AddChild(ex);
        }
        else
        {
            Box(root, new Vector3(b.X + b.W / 2f, Slab / 2, b.Z + b.D / 2f), new Vector3(b.W + 0.2f, Slab, b.D + 0.2f), Brand.Concrete, 0.95f).MaterialOverride = SurfaceMat(Brand.Concrete, 0.95f);
            var total = b.Floors * FloorH;
            var h = b.Stage == Stage.Walls ? Math.Max(0.2f, total * p) : total;
            var edges = GameState.Perimeter(b.X, b.Z, b.W, b.D).ToList();
            var doorEdges = _state.Doors.Where(d => d.Floor == 0).SelectMany(d => d.Edges()).ToHashSet();
            Walls(root, edges.Where(e => !doorEdges.Contains(e)), Slab, Math.Min(h, FloorH), col, col, b);
            for (var f = 1; f < b.Floors; f++)
            {
                var fh = h - f * FloorH;
                if (fh <= 0) break;
                Box(root, new Vector3(b.X + b.W / 2f, Base(f) - 0.1f, b.Z + b.D / 2f), new Vector3(b.W, 0.2f, b.D), Brand.Concrete, 0.95f);
                Walls(root, edges, Base(f), Math.Min(fh, FloorH), col, col, b);
            }
            foreach (var d in _state.Doors.Where(d => d.Floor == 0 && d.Edges().Any(e => edges.Contains(e)))) DoorModel(root, d, Slab, Math.Min(h, FloorH));
            // scaffold round every facade, a lift above the work
            Scaffold(root, b, Slab + h + 1);
            if (b.Stage == Stage.Roof)
            {
                var rows = (int)Math.Ceiling(b.D * p);
                if (rows > 0) Box(root, new Vector3(b.X + b.W / 2f, Slab + total + 0.12f, b.Z + rows / 2f), new Vector3(b.W + 0.3f, 0.24f, rows), new Color("#6f7a83")).MaterialOverride = RoofLook;
            }
        }
        var ci = 0;
        foreach (var (cx, cz, reach) in CranesFor(b, _state.PlotSize))
            PlaceCrane(root, b, cx, cz, reach, Math.Max(12, b.Floors * FloorH + 8), ci++);
        SiteDressing(root, b);
        // progress label over the site
        var label = new Label3D
        {
            Text = $"{Loc.T("stage_" + b.Stage.ToString().ToLowerInvariant())} {Mathf.RoundToInt(p * 100)}%",
            Font = _font, FontSize = 56, PixelSize = 0.02f, OutlineSize = 12, OutlineModulate = new Color("#111D2B"),
            Modulate = Brand.Amber, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
            Position = new Vector3(b.X + b.W / 2f, b.Floors * FloorH + 3f, b.Z + b.D / 2f),
        };
        root.AddChild(label);
    }

    /// <summary>
    /// Tower cranes for a building site: a small site gets one crane at its corner; a big one gets a grid of cranes inside the footprint,
    /// each covering its own part with a normal jib (at most 30 m), like a real large build. Always on the plot.
    /// </summary>
    public static List<(float x, float z, float reach)> CranesFor(Building b, int plot)
    {
        const float MaxReach = 30f, Cover = 28f;
        var list = new List<(float, float, float)>();
        if (Math.Max(b.W, b.D) <= 24)
        {
            var reach = Math.Min(MaxReach, Mathf.Sqrt(b.W * b.W + b.D * b.D) * 0.85f);
            float x = b.X - 2f, z = b.Z - 2f;
            // keep it on the plot: put it inside the corner when the site touches the edge
            if (x < 1) x = b.X + 1.5f;
            if (z < 1) z = b.Z + 1.5f;
            list.Add((x, z, Math.Max(8, reach)));
            return list;
        }
        int nx = Math.Max(1, (int)Math.Ceiling(b.W / Cover)), nz = Math.Max(1, (int)Math.Ceiling(b.D / Cover));
        float cw = b.W / (float)nx, cd = b.D / (float)nz;
        var r = Math.Min(MaxReach, Mathf.Sqrt(cw * cw + cd * cd) / 2 + 3);
        for (var i = 0; i < nx; i++)
            for (var j = 0; j < nz; j++)
                list.Add((Math.Clamp(b.X + cw * (i + 0.5f), 1, plot - 1), Math.Clamp(b.Z + cd * (j + 0.5f), 1, plot - 1), r));
        return list;
    }

    void RebuildPallets()
    {
        foreach (var c in _pallets.GetChildren()) c.QueueFree();
        if (_sim == null) return;
        var cells = _sim.YardCells().ToList();
        var n = Math.Min(cells.Count * 2, (_state.MaterialStock + 4) / 5);
        for (var i = 0; i < n; i++)
        {
            var (x, z) = cells[i / 2 % cells.Count];
            var p = Pallet(i);
            p.Position = new Vector3(x + 0.5f, (i % 2) * 0.72f, z + 0.5f);
            _pallets.AddChild(p);
        }
    }

    // ---------------- objects ----------------
    /// <summary>Height an object stands at: the ground, its floor, or the top of the roof.</summary>
    public static float ObjectY(GameState s, PlacedObject o) => ObjectY(o, s.BuildingAt(o.X, o.Z));

    /// <summary>Height of a device standing in building <paramref name="b"/> (the building at its cell, or null).</summary>
    static float ObjectY(PlacedObject o, Building b)
    {
        if (o.Floor == GameState.RoofFloor) return b == null ? 0 : Base(b.Floors) + 0.32f;
        return o.Floor != 0 || b != null ? Base(o.Floor) : 0f;
    }

    bool ObjectVisible(PlacedObject o, Building b)
    {
        if (b == null) return !Underground;
        if (b.Stage != Stage.Done) return _state.IsPlanned(b) && o.Floor == System.Math.Min(_viewFloor, b.Floors - 1);
        if (o.Floor == GameState.RoofFloor) return !Open(b);
        if (Catalog.IsShaft(o.Kind)) return Open(b);
        return Open(b) && o.Floor == _viewFloor;
    }

    void RebuildObjects()
    {
        foreach (var c in _objects.GetChildren()) c.QueueFree();
        _fans.Clear(); _gates.Clear(); _markers.Clear(); _speedGates.Clear(); _gongs.Clear(); _hostWalls.Clear(); _binNodes.Clear(); _lifeSig = "";
        if (_state == null) { _racks.Clear(); DrawCabling(new CableRuns()); if (_decorRoot != null && IsInstanceValid(_decorRoot)) foreach (var c in _decorRoot.GetChildren()) c.QueueFree(); _hallDecorSig = 0; return; }
        if (!Underground) using (Prof.Go("obj.GridStation")) GridStationModel();
        using (Prof.Go("obj.HallDecor")) HallDecor();
        using (Prof.Go("obj.PowerRooms")) PowerRooms();
        using (Prof.Go("obj.OfficeDecor")) OfficeDecor();
        var loop = Prof.Go("obj.loop");
        DropKeptNodesIfViewChanged();
        _closeUps.RemoveAll(m => !IsInstanceValid(m) || m.IsQueuedForDeletion());
        // made before the loop: a new root forgets every kept entry, so it must not happen after the first one is stored
        var keptRoot = KeptRoot;
        var seen = new HashSet<int>();
        var racks = new List<(PlacedObject, float)>();
        var trophyDesk = _state.Statuettes.Any() ? _state.TrophyDesk?.Id ?? -1 : -1;
        foreach (var o in _state.Objects)
        {
            // one building lookup for both questions (thousands of racks)
            var ob = _state.BuildingAt(o.X, o.Z);
            if (!ObjectVisible(o, ob)) continue;
            var (w, d) = GameState.Footprint(o);
            var y = ObjectY(o, ob);
            var pos = new Vector3(o.X + w / 2f, y, o.Z + d / 2f);
            if (o.Kind == ObjKind.Rack)
            {
                // racks and their servers are instanced per chunk by the rack renderer
                racks.Add((o, y));
                if (o.Status > ObjStatus.Delivered && o.Status != ObjStatus.Live) AddMarker(o, pos);
                continue;
            }
            var basis = Basis.Identity.Rotated(Vector3.Up, -Mathf.Pi / 2 * o.Rot);
            using var mk = Prof.Go("obj.node");
            var planned = _state.IsPlanned(o);
            // plain devices keep their node while nothing about them changed (see ObjNodeSig)
            var keepable = Keepable(o, trophyDesk);
            var nodeSig = keepable ? ObjNodeSig(o, pos, planned) : 0;
            if (keepable && _objNodes.TryGetValue(o.Id, out var kept) && kept.sig == nodeSig && IsInstanceValid(kept.node))
            {
                seen.Add(o.Id);
                foreach (var f in kept.node.GetChildren().OfType<Node3D>().Where(c => c.Name.ToString().StartsWith("Fan"))) _fans.Add(f);
                if (!planned && o.Def.Chain && o.Status > ObjStatus.Delivered && o.Status != ObjStatus.Live) AddMarker(o, pos);
                continue;
            }
            Node3D n;
            if (Catalog.IsShaft(o.Kind) && _state.BuildingAt(o.X, o.Z) is { } sb)
            {
                // stairs and lifts serve every floor: draw them on the floor in view
                var f = _viewFloor == GameState.BasementFloor && sb.Basement ? _viewFloor : Math.Clamp(_viewFloor, 0, sb.Floors - 1);
                n = Models.Shaft(o.Kind, f == sb.Floors - 1 && sb.Levels > 1);
                pos.Y = Base(f);
            }
            else { n = PowerKit(o) ?? Furniture(o, o.Id == trophyDesk) ?? Models.Object(o.Kind); AddCloseUp(n, o); }
            n.Position = o.Kind == ObjKind.Chair ? pos + basis * new Vector3(0, 0, ChairShift(_state, o)) : pos;
            n.Basis = basis;
            foreach (var f in n.GetChildren().OfType<Node3D>().Where(c => c.Name.ToString().StartsWith("Fan"))) _fans.Add(f);
            if (Catalog.IsVehicleStop(o.Kind)) _gates[o.Id] = (n, o.Kind, o.Def.W);
            if (o.Id == trophyDesk) AddStatuettes(n);
            if (o.Kind == ObjKind.LogoWall) LogoWallSign(n);
            if (o.Kind == ObjKind.SpeedGate) AddSpeedGate(n, o, pos);
            if (o.Kind == ObjKind.Gong) AddGong(n, o, pos);
            if (o.Kind == ObjKind.HostingWall) AddHostingWall(n);
            if (o.Kind == ObjKind.EwasteBin) _binNodes[o.Id] = n;
            if (keepable)
            {
                if (_objNodes.Remove(o.Id, out var stale) && IsInstanceValid(stale.node)) stale.node.QueueFree();
                _objNodes[o.Id] = (nodeSig, n);
                seen.Add(o.Id);
            }
            var parent = keepable ? keptRoot : _objects;
            if (planned) { Tint(n, PlanColor); parent.AddChild(n); continue; }
            if (o.Def.Chain && o.Status <= ObjStatus.Delivered) Tint(n, Brand.Ink);
            else if (o.Def.Chain && o.Status != ObjStatus.Live) AddMarker(o, pos);
            parent.AddChild(n);
            AddPlume(n, o);
            AddSmoke(n, o);
        }
        // kept nodes of devices that are gone, moved out of view or changed
        if (_objNodes.Count > seen.Count)
            foreach (var id in _objNodes.Keys.Where(id => !seen.Contains(id)).ToList())
            {
                if (IsInstanceValid(_objNodes[id].node)) _objNodes[id].node.QueueFree();
                _objNodes.Remove(id);
            }
        loop.Dispose();
        using (Prof.Go("obj.Batch")) BatchKept(keptRoot);
        using (Prof.Go("obj.ResilienceKit")) ResilienceKit();
        using (Prof.Go("obj.ToursKit")) ToursKit();
        using (Prof.Go("obj.GenCables")) GenCables();
        using (Prof.Go("obj.CoolPipes")) CoolPipes();
        using (Prof.Go("obj.HeatPipes")) HeatPipes();
        using (Prof.Go("obj.DockStaging")) DockStaging();
        _rackList = racks;
        using (Prof.Go("obj.racks")) _racks.Update(racks);
    }

    // ---- device nodes kept between rebuilds ----
    // Every state change (a deal signed, a rack placed) rebuilds the objects. Plain devices (CRAHs, PDUs, chillers,
    // furniture...) keep their node when nothing that shapes it changed; devices that register extra parts (gates,
    // gensets with smoke, cooling plumes, the lobby and hosting pieces, the trophy desk) are always made new.
    readonly Dictionary<int, (int sig, Node3D node)> _objNodes = new();
    Node3D _keptRoot;
    int _keptViewSig;

    Node3D KeptRoot
    {
        get
        {
            if (_keptRoot == null || !IsInstanceValid(_keptRoot)) { _keptRoot = new Node3D { Name = "KeptObjects" }; AddChild(_keptRoot); _objNodes.Clear(); DropBatches(); }
            return _keptRoot;
        }
    }

    bool Keepable(PlacedObject o, int trophyDesk) =>
        o.Id != trophyDesk && !Catalog.IsVehicleStop(o.Kind) && VaporOf(o.Kind) <= 0
        && o.Kind is not (ObjKind.Generator or ObjKind.LogoWall or ObjKind.SpeedGate or ObjKind.Gong or ObjKind.HostingWall or ObjKind.EwasteBin);

    /// <summary>What shapes a kept device node: where it stands, how it is turned, its build state and plan tint, its model.</summary>
    int ObjNodeSig(PlacedObject o, Vector3 pos, bool planned)
    {
        var h = new HashCode();
        h.Add((int)o.Kind); h.Add(o.X); h.Add(o.Z); h.Add(o.Rot); h.Add(o.Floor); h.Add((int)o.Status); h.Add(o.Level); h.Add(planned); h.Add(pos.Y);
        if (IsPowerKit(o.Kind)) h.Add(PowerFile(o));
        h.Add(FurnitureSig(o));
        if (Catalog.IsShaft(o.Kind) && _state.BuildingAt(o.X, o.Z) is { } sb) { h.Add(sb.Floors); h.Add(sb.Levels); h.Add(sb.Basement); }
        return h.ToHashCode();
    }

    /// <summary>A new game, another floor, roofs on or off, another detail level: make every device node new.</summary>
    void DropKeptNodesIfViewChanged()
    {
        var h = new HashCode();
        h.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_state));
        h.Add(_viewFloor); h.Add(_roofs); h.Add(_fullWalls); h.Add(_detail); h.Add(MovingParts); h.Add(Underground);
        h.Add(_logoKey);
        var sig = h.ToHashCode();
        if (sig == _keptViewSig) return;
        _keptViewSig = sig;
        foreach (var (_, c) in _objNodes) if (IsInstanceValid(c.node)) c.node.QueueFree();
        _objNodes.Clear();
    }

    /// <summary>Step 11: the award statuettes in a row on the left of the CEO's desk (at most seven, the newest).</summary>
    void AddStatuettes(Node3D desk)
    {
        var list = _state.Statuettes.TakeLast(7).ToList();
        for (var i = 0; i < list.Count; i++)
        {
            var st = Models.Statuette(list[i].Place);
            st.Position = new Vector3(-0.86f + i * 0.15f, Models.DeskTop, -0.33f);
            st.Scale = Vector3.One * 1.4f;
            st.RotationDegrees = new Vector3(0, 180, 0);
            desk.AddChild(st);
        }
    }

    void AddMarker(PlacedObject o, Vector3 pos)
    {
        var c = o.Status == ObjStatus.Placed ? Brand.Power : Brand.Fiber;
        var m = Marker(c);
        m.Position = pos + new Vector3(0, 2.7f, 0);
        m.Name = "Marker";
        _objects.AddChild(m);
        _markers.Add(m);
    }

    // ---------------- agents ----------------
    bool AgentVisible(Agent a)
    {
        if (Evacuated(a)) return false;
        var b = _state.BuildingAt((int)Math.Floor(a.X), (int)Math.Floor(a.Z));
        if (b == null || b.Stage != Stage.Done) return a.Floor == 0 && !Underground;
        return Open(b) && a.Floor == _viewFloor;
    }

    int _animTick;
    Vector3 _camPos;
    // reused every frame instead of allocated: agents seen this frame and the child nodes looked up per agent
    readonly HashSet<int> _alive = new();
    static readonly NodePath CargoPath = "Trailer/Cargo", TrailerPath = "Trailer", CratePath = "Crate", CartPath = "Cart", RackPath = "Rack", BikePath = "Bike";

    void SyncAgents(double delta)
    {
        if (_sim == null) return;
        _animTick++;
        var cam = GetViewport()?.GetCamera3D();
        _camPos = cam?.GlobalPosition ?? Vector3.Zero;
        CrowdFrame();
        var alive = _alive;
        alive.Clear();
        var t = (float)Time.GetTicksMsec() / 1000f;
        foreach (var a in _sim.Agents)
        {
            alive.Add(a.Id);
            if (!_agentNodes.TryGetValue(a.Id, out var n))
            {
                n = a.Role == Role.Truck ? Livery(Models.Truck(a.Load), a.Load) : Person(a.Role, a.Role is Role.Staff or Role.Guest ? a.EmpId : a.Id, a.Staff);
                _agentsRoot.AddChild(n);
                _agentNodes[a.Id] = n;
                n.Position = new Vector3((float)a.X, 0, (float)a.Z);
            }
            n.Visible = AgentVisible(a);
            var b = _state.BuildingAt((int)Math.Floor(a.X), (int)Math.Floor(a.Z));
            var y = a.Role == Role.Truck ? 0f : b != null && b.Stage != Stage.Foundation ? Base(a.Floor) : 0f;
            if (a.Role == Role.Truck || a.Car)
            {
                var target = new Vector3((float)a.X, y, (float)a.Z);
                n.Position = n.Position.DistanceTo(target) > 3 ? target : n.Position.Lerp(target, Mathf.Min(1, (float)delta * 12));
                n.Rotation = new Vector3(0, Mathf.LerpAngle(n.Rotation.Y, (float)a.Heading, Mathf.Min(1, (float)delta * 10)), 0);
            }
            // a commuter driving in or off is drawn as their car
            if (a.Car || _carNodes.ContainsKey(a.Id)) DriveCar(a, n, delta);
            if (a.Car) { n.Visible = false; continue; }
            if (a.Role == Role.Truck)
            {
                var cargo = n.GetNodeOrNull<Node3D>(CargoPath);
                if (cargo != null) cargo.Visible = a.Carry > 0;
                FollowTrailer(n, a, delta);
                if (n is VehicleRig truck && n.Visible)
                {
                    var back = a.ReverseFrom >= 0 && a.WayI >= a.ReverseFrom && a.Moving;
                    truck.Drive(delta, true, back, Indicate(a, back), Lamps.Night, n.GetNodeOrNull<Node3D>(TrailerPath));
                }
                continue;
            }
            var fig = (PersonFigure)n;
            var crate = n.GetNode<Node3D>(CratePath);
            crate.Visible = a.Role == Role.Builder && a.Loaded && a.Carry > 0 && a.Phase == 1;
            // movers of a customer migration push a trolley of servers: in to the racks, or out to the truck
            var cart = n.GetNode<Node3D>(CartPath);
            cart.Visible = a.Role == Role.Visitor && a.Carry > 0;
            var cabinet = n.GetNode<Node3D>(RackPath);
            cabinet.Visible = a.Role == Role.Fitter && a.CarryObj != 0 && a.Phase == 2;
            var bike = n.GetNodeOrNull<Node3D>(BikePath);
            if (a.Ride && bike == null)
            {
                bike = new Node3D { Name = "Bike" };
                Assets.Place(bike, "made/" + BikeModels[Math.Abs(a.EmpId) % BikeModels.Length] + ".glb", Vector3.Zero, 1, 0, Models.MadeMat);
                n.AddChild(bike);
            }
            if (bike != null) bike.Visible = a.Ride;
            var reel = AnimateReels(n, a, t);
            var pose = a.Ride ? PersonPose.Ride
                : a.Working && !reel ? PersonPose.Work
                : crate.Visible ? PersonPose.Carry
                : cart.Visible || cabinet.Visible ? PersonPose.Push
                : reel && !a.Working ? PersonPose.Reel
                : a.Moving ? PersonPose.Walk : PersonPose.Idle;
            if (reel && a.Working) pose = PersonPose.Work;
            if (!reel && !a.Ride) pose = StillPose(a, pose);
            // smooth walking, avoidance, glances and the animation (levelled by distance, only on screen)
            using (Prof.Go("ag.WalkPerson")) WalkPerson(a, fig, y, delta, pose, cam);
        }
        if (_agentNodes.Count > alive.Count) foreach (var id in _agentNodes.Keys.Where(id => !alive.Contains(id)).ToList())
        {
            _agentNodes[id].QueueFree(); _agentNodes.Remove(id); _trails.Remove(id); _gaits.Remove(id);
        }
        if (_carNodes.Count > 0) foreach (var id in _carNodes.Keys.Where(id => !alive.Contains(id)).ToList()) { _carNodes[id].QueueFree(); _carNodes.Remove(id); }
        using (Prof.Go("ag.SyncParked")) SyncParked();
    }

    readonly Dictionary<int, Node3D> _carNodes = new();
    readonly Dictionary<int, Node3D> _parkedNodes = new();

    /// <summary>A commuter's own car (model and paint fixed per employee), from <see cref="Vehicles"/>.</summary>
    static Node3D CarNode(int empId, bool electric) => Vehicles.Car(empId, electric);

    /// <summary>Which way a vehicle signals: 1 left, -1 right, 0 none, from the bend in its way about 10 m ahead.</summary>
    static int Indicate(Agent a, bool reversing)
    {
        if (!a.Moving || reversing) return 0;
        var (x, z) = Simulation.AheadOnWay(a, 10);
        double dx = x - a.X, dz = z - a.Z;
        if (dx * dx + dz * dz < 4) return 0;
        var ang = Mathf.Wrap((float)(Math.Atan2(dx, dz) - a.Heading), -Mathf.Pi, Mathf.Pi);
        return ang > 0.45f ? 1 : ang < -0.45f ? -1 : 0;
    }

    /// <summary>The car a commuter is driving: follows the agent, gone again once they have parked (the parked car takes over).</summary>
    void DriveCar(Agent a, Node3D person, double delta)
    {
        if (!a.Car)
        {
            if (_carNodes.Remove(a.Id, out var old)) old.QueueFree();
            return;
        }
        if (!_carNodes.TryGetValue(a.Id, out var car))
        {
            car = CarNode(a.EmpId, _sim.ModeOf(a.EmpId) == CommuteMode.ElectricCar);
            _agentsRoot.AddChild(car);
            _carNodes[a.Id] = car;
            car.Position = new Vector3((float)a.X, 0, (float)a.Z);
            car.Rotation = new Vector3(0, (float)a.Heading, 0);
        }
        car.Visible = !Underground;
        var target = new Vector3((float)a.X, 0, (float)a.Z);
        car.Position = car.Position.DistanceTo(target) > 4 ? target : car.Position.Lerp(target, Mathf.Min(1, (float)delta * 12));
        car.Rotation = new Vector3(0, Mathf.LerpAngle(car.Rotation.Y, (float)a.Heading, Mathf.Min(1, (float)delta * 6)), 0);
        if (car is VehicleRig rig && car.Visible)
        {
            var back = a.WayI < a.ReverseTo;
            rig.Drive(delta, true, back, Indicate(a, back), Lamps.Night);
        }
    }

    /// <summary>Cars standing in the bays: one node per parked car, added and removed as people come and go.</summary>
    void SyncParked()
    {
        foreach (var (key, p) in _sim.Parked)
        {
            if (_parkedNodes.ContainsKey(key)) continue;
            var car = CarNode(p.Emp, p.Electric);
            car.Position = new Vector3((float)p.X, 0, (float)p.Z);
            car.Rotation = new Vector3(0, (float)p.Heading, 0);
            _agentsRoot.AddChild(car);
            _parkedNodes[key] = car;
        }
        foreach (var key in _parkedNodes.Keys.Where(k => !_sim.Parked.ContainsKey(k)).ToList()) { _parkedNodes[key].QueueFree(); _parkedNodes.Remove(key); }
        foreach (var car in _parkedNodes.Values) car.Visible = !Underground;
    }

    /// <summary>Where each truck has been (newest last), so its trailer can follow the same line through bends.</summary>
    readonly Dictionary<int, List<Vector2>> _trails = new();

    /// <summary>
    /// The semi-trailer pivots at the kingpin and points at the spot on the truck's own track one axle-group length back,
    /// so it swings wide of nothing and cuts the bend a little, like a real one. Backing up to a dock it straightens out.
    /// </summary>
    void FollowTrailer(Node3D n, Agent a, double delta)
    {
        var tr = n.GetNodeOrNull<Node3D>("Trailer");
        if (tr == null) return;
        if (!_trails.TryGetValue(a.Id, out var trail)) _trails[a.Id] = trail = new List<Vector2>();
        var kp = new Vector2(n.Position.X, n.Position.Z);
        var reversing = a.ReverseFrom >= 0 && a.WayI >= a.ReverseFrom;
        var rel = tr.Rotation.Y;
        if (reversing)
        {
            // backing up the trailer leads: its rear runs along the way still to go, the cab follows round
            trail.Clear();
            var (rx, rz) = Simulation.AheadOnWay(a, Models.TrailerLength - 1.3f);
            var back = kp - new Vector2((float)rx, (float)rz);
            var lead = back.LengthSquared() < 1e-4f ? 0f : Mathf.Clamp(Mathf.Wrap(Mathf.Atan2(back.X, back.Y) - n.Rotation.Y, -Mathf.Pi, Mathf.Pi), -1.2f, 1.2f);
            if (!a.Moving) lead = 0;
            tr.Rotation = new Vector3(0, Mathf.LerpAngle(rel, lead, Mathf.Min(1, (float)delta * 4)), 0);
            return;
        }
        if (!a.Moving && trail.Count < 2)
        {
            trail.Clear();
            tr.Rotation = new Vector3(0, Mathf.LerpAngle(rel, 0, Mathf.Min(1, (float)delta * 2)), 0);
            return;
        }
        if (trail.Count == 0 || trail[^1].DistanceTo(kp) > 0.3f) trail.Add(kp);
        if (trail.Count > 80) trail.RemoveRange(0, trail.Count - 80);
        // walk back along the track to the point one axle-group length behind the kingpin
        const float reach = Models.TrailerLength - 1.3f;
        float left = reach; var from = kp; Vector2? hit = null;
        for (var i = trail.Count - 1; i >= 0; i--)
        {
            var d = from.DistanceTo(trail[i]);
            if (d >= left) { hit = from + (trail[i] - from) * (left / d); break; }
            left -= d; from = trail[i];
        }
        var want = 0f;
        if (hit is Vector2 h)
        {
            var dir = kp - h;
            var yaw = Mathf.Atan2(dir.X, dir.Y);
            want = Mathf.Wrap(yaw - n.Rotation.Y, -Mathf.Pi, Mathf.Pi);
            // turning round on the spot (start of the way back): start straight again
            if (Mathf.Abs(want) > Mathf.DegToRad(100)) { trail.Clear(); trail.Add(kp); want = 0; }
            want = Mathf.Clamp(want, -1.2f, 1.2f);
        }
        tr.Rotation = new Vector3(0, Mathf.LerpAngle(rel, want, Mathf.Min(1, (float)delta * 8)), 0);
    }

    /// <summary>
    /// Engineers walk with a reel of amber power cable or orange fiber in both hands; at the job the reel
    /// goes on the floor beside them and a cable run leads to the rack while the drum slowly unrolls.
    /// Electricians and network engineers on a repair carry one too.
    /// </summary>
    static bool AnimateReels(Node3D n, Agent a, float t)
    {
        var p = n.GetNodeOrNull<Node3D>("ReelP");
        var f = n.GetNodeOrNull<Node3D>("ReelF");
        if (p == null && f == null) return false;
        var kind = a.Role == Role.Engineer ? a.Cable
            : a.Target == 0 ? CableKind.None
            : a.Staff == StaffRole.NetworkEng ? CableKind.Fiber : CableKind.Power;
        if (a.Role == Role.Engineer && a.Phase == 0) kind = CableKind.None;
        var tool = (n as PersonFigure)?.Tool;
        if (tool != null) tool.Visible = kind == CableKind.None;
        foreach (var (reel, k) in new[] { (p, CableKind.Power), (f, CableKind.Fiber) })
        {
            if (reel == null) continue;
            reel.Visible = kind == k;
            if (!reel.Visible) continue;
            var down = a.Working;
            // on the floor beside the engineer at work; while walking the figure keeps it between its hands
            if (down) reel.Position = new Vector3(0.42f, 0.16f, 0.22f);
            reel.GetNode<Node3D>("Lead").Visible = down;
            var drum = reel.GetNode<Node3D>("Drum");
            drum.RotationDegrees = new Vector3(down ? t * 40 % 360 : a.Moving ? t * 90 % 360 : drum.RotationDegrees.X, 0, 0);
        }
        return kind != CableKind.None;
    }

    /// <summary>Sliding gates roll their leaf aside and barriers lift their arm, as far as the simulation has them open.</summary>
    void AnimateGates()
    {
        foreach (var (id, (node, kind, width)) in _gates)
        {
            if (!IsInstanceValid(node)) continue;
            var open = _sim != null && _sim.GateOpen.TryGetValue(id, out var v) ? (float)v : 0f;
            var eased = open * open * (3 - 2 * open);
            if (kind == ObjKind.Barrier)
            {
                var arm = node.GetNodeOrNull<Node3D>("Arm");
                if (arm != null) arm.RotationDegrees = new Vector3(0, 0, 82 * eased);
            }
            else
            {
                var leaf = node.GetNodeOrNull<Node3D>("Leaf");
                if (leaf != null) leaf.Position = new Vector3((width - 0.1f) * eased, 0, 0);
            }
        }
    }

    /// <summary>Doors open when a person, cart or vehicle comes close on the same floor and close again behind them.</summary>
    void Animate(double delta)
    {
        AnimateDoors(delta);
        AnimateSpeedGates(delta);
        HostingLife(delta);
        AnimateDocks(delta);
        if (MovingParts)
        foreach (var c in _cranes)
        {
            var jib = c.GetNodeOrNull<Node3D>("Jib");
            if (jib == null || !IsInstanceValid(jib)) continue;
            jib.RotateY((float)delta * (c.Name == "TowerCrane" ? 0.08f : 0.15f));
            if (jib.HasMeta("key")) _craneYaw[(long)jib.GetMeta("key")] = jib.Rotation.Y;
        }
        if (MovingParts)
        {
            foreach (var m in _markers) m.RotateY((float)delta * 2f);
            // spin round their own axis (a tilted wind turbine hub too), turbines slower than fans
            foreach (var f in _fans) if (IsInstanceValid(f)) f.RotateObjectLocal(Vector3.Up, (float)delta * (f.Name == "FanRotor" ? 1.6f : 9f));
        }
        // gates are gameplay (vehicles wait for them), so they always move
        AnimateGates();
        // server LEDs blink in their shader (ServerFill), nothing to do per frame here
    }

    // ---------------- power and cooling ----------------
    void GridStationModel()
    {
        var g = _state.GridStation;
        var m = Models.GridStation(_state.GridLevel, g.w, g.d);
        m.Position = new Vector3(g.x + g.w / 2f, 0, g.z + g.d / 2f);
        _objects.AddChild(m);
    }

    /// <summary>Cold aisle tiles and the glass corridor roof for upgraded halls, and the overhead cabling (trays, ladders, busbars).</summary>
    Node3D _decorRoot;
    int _hallDecorSig;

    /// <summary>
    /// Everything the hall decor depends on: the floor in view, the data halls and meet-me rooms on it, their buildings,
    /// every device on that floor (racks, and anything standing in an aisle) and the cable route plan. Most state changes
    /// (a deal signed, a policy set, a device elsewhere) leave it as it was, and then the trays and panels stay as they are.
    /// </summary>
    int HallDecorSig()
    {
        var h = new HashCode();
        h.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_state));
        h.Add(_viewFloor); h.Add(_roofs); h.Add(_detail); h.Add(_fullWalls);
        h.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Routes()));
        foreach (var b in _state.Buildings) { h.Add(b.Id); h.Add(b.X); h.Add(b.Z); h.Add(b.W); h.Add(b.D); h.Add((int)b.Stage); h.Add(Open(b)); }
        foreach (var r in _state.Rooms)
        {
            if (r.Floor != _viewFloor || r.Type is not (RoomType.DataHall or RoomType.MeetMe)) continue;
            h.Add(r.Id); h.Add((int)r.Type); h.Add(r.X); h.Add(r.Z); h.Add(r.W); h.Add(r.D); h.Add(r.Area); h.Add(r.BuildingId);
            h.Add((int)r.Stage); h.Add((int)r.Containment); h.Add(r.Busbar);
        }
        foreach (var o in _state.Objects)
        {
            if (o.Floor != _viewFloor && !Catalog.IsShaft(o.Kind)) continue;
            h.Add(o.Id); h.Add((int)o.Kind); h.Add(o.X); h.Add(o.Z); h.Add(o.Rot); h.Add((int)o.Status);
        }
        return h.ToHashCode();
    }

    void HallDecor()
    {
        if (_decorRoot == null || !IsInstanceValid(_decorRoot)) { _decorRoot = new Node3D { Name = "HallDecor" }; AddChild(_decorRoot); _hallDecorSig = 0; }
        var sig = HallDecorSig();
        if (sig == _hallDecorSig && _hallDecorSig != 0) return;
        _hallDecorSig = sig;
        foreach (var c in _decorRoot.GetChildren()) c.QueueFree();
        var tiles = new List<Transform3D>(); var glass = new List<Transform3D>(); var frames = new List<Transform3D>();
        var runs = new CableRuns();
        // row ends where a cable route carries on get no end cap (WorldView.CableRoutes.cs)
        var routes = Prof.Go("hd.Routes");
        var routed = Routes().Ends.Where(e => e.Floor == _viewFloor).Select(e => (e.X, e.Z, e.Kind)).ToHashSet();
        routes.Dispose();
        foreach (var r in _state.Rooms.Where(r => r.Type == RoomType.DataHall && r.Stage == Stage.Done && r.Floor == _viewFloor))
        {
            var b = _state.BuildingOf(r);
            if (b == null || b.Stage != Stage.Done || !Open(b)) continue;
            var y = Base(r.Floor);
            List<PlacedObject> racks;
            using (Prof.Go("hd.racks")) racks = _state.Objects.Where(o => o.Kind == ObjKind.Rack && o.Floor == r.Floor && r.Contains(o.X, o.Z) && o.Status >= ObjStatus.Placed).ToList();
            var aisleScope = Prof.Go("hd.aisle");
            if (r.Containment >= Containment.HotCold)
            {
                var aisle = new HashSet<(int, int)>();
                foreach (var o in racks)
                {
                    var (dx, dz) = FrontOffset(o.Rot);
                    var c = (o.X + dx, o.Z + dz);
                    if (r.Contains(c.Item1, c.Item2) && _state.ObjectAt(c.Item1, c.Item2, r.Floor) == null) aisle.Add(c);
                }
                foreach (var (x, z) in aisle)
                {
                    tiles.Add(new Transform3D(Basis.Identity, new Vector3(x + 0.5f, y + 0.03f, z + 0.5f)));
                    if (r.Containment >= Containment.ColdCorridor) glass.Add(new Transform3D(Basis.Identity, new Vector3(x + 0.5f, y + 2.16f, z + 0.5f)));
                }
                if (r.Containment >= Containment.ColdCorridor)
                    foreach (var (x, z) in aisle)
                        foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        {
                            // sliding doors at the open ends of the corridor
                            var n = (x + dx, z + dz);
                            if (aisle.Contains(n) || _state.ObjectAt(n.Item1, n.Item2, r.Floor) != null || !r.Contains(n.Item1, n.Item2)) continue;
                            var basis = dx != 0 ? Basis.Identity.Rotated(Vector3.Up, Mathf.Pi / 2) : Basis.Identity;
                            frames.Add(new Transform3D(basis, new Vector3(x + 0.5f + dx * 0.5f, y + 1.08f, z + 0.5f + dz * 0.5f)));
                        }
            }
            // overhead: fibre tray over the rack fronts, power ladder or busbar over the backs (WorldView.Cabling.cs).
            // Trays are only laid where racks stand (placed or live), so they grow with the hall.
            aisleScope.Dispose();
            List<RackRun> rows;
            using (Prof.Go("hd.Rows")) rows = CableRoutes.Rows(_state, r, racks);
            using (Prof.Go("hd.HallCabling")) HallCabling(runs, r, racks, rows, y, routed);
        }
        // meet-me rooms: a yellow FiberRunner over the frames, routers and switches
        foreach (var r in _state.Rooms.Where(r => r.Type == RoomType.MeetMe && r.Stage == Stage.Done && r.Floor == _viewFloor))
        {
            var b = _state.BuildingOf(r);
            if (b == null || b.Stage != Stage.Done || !Open(b)) continue;
            MmrCabling(runs, _state.Objects.Where(o => o.Floor == r.Floor && r.Contains(o.X, o.Z) && o.Status >= ObjStatus.Placed
                && o.Kind is ObjKind.Odf or ObjKind.CoreRouter or ObjKind.DistSwitch), Base(r.Floor));
        }
        using (Prof.Go("hd.panels")) {
        if (tiles.Count > 0) MultiMat(_decorRoot, new QuadMesh { Size = new Vector2(0.6f, 0.6f), Orientation = PlaneMesh.OrientationEnum.Y }, tiles, HallLook.Grate);
        AislePanels(_decorRoot, glass, frames); }
        // the runs carry on from the row ends to the meet-me room and the UPS/switch room (WorldView.CableRoutes.cs)
        using (Prof.Go("hd.RouteCabling")) RouteCabling(runs);
        using (Prof.Go("hd.DrawCabling")) DrawCabling(runs);
    }

    /// <summary>Cell offset in front of an object (the cold aisle side of a rack).</summary>
    public static (int dx, int dz) FrontOffset(int rot) => (rot % 4) switch { 1 => (-1, 0), 2 => (0, -1), 3 => (1, 0), _ => (0, 1) };

    /// <summary>Parking bay lines as stretched unit planes, 10 cm wide.</summary>
    /// <summary>
    /// Dashed centre lines (3 m line, 3 m gap) on straight asphalt roads of <see cref="Nav.TwoLaneWidth"/> to 12 m
    /// wide: a row or column of asphalt that wide, whose cells all continue at least 8 m along the road. Junctions
    /// and squares are wider than that, so the line stops there.
    /// </summary>
    IEnumerable<Transform3D> RoadCentreLines(int n, float y)
    {
        const int maxWidth = 12, minRun = 8;
        bool Road(int x, int z) => _state.InPlot(x, z) && _state.SurfaceAt(x, z) == Surface.Asphalt && !_curveCells.Contains(z * n + x);
        // length of the asphalt run through each cell, along x and along z
        var runX = new int[n * n]; var runZ = new int[n * n];
        for (var z = 0; z < n; z++)
            for (var x = 0; x < n;)
            {
                if (!Road(x, z)) { x++; continue; }
                var e = x; while (e < n && Road(e, z)) e++;
                for (var i = x; i < e; i++) runX[z * n + i] = e - x;
                x = e;
            }
        for (var x = 0; x < n; x++)
            for (var z = 0; z < n;)
            {
                if (!Road(x, z)) { z++; continue; }
                var e = z; while (e < n && Road(x, e)) e++;
                for (var i = z; i < e; i++) runZ[i * n + x] = e - z;
                z = e;
            }
        var dash = Basis.FromScale(new Vector3(0.14f, 1, 1));
        var dashX = Basis.FromScale(new Vector3(1, 1, 0.14f));
        // roads running along z: a row run of road width, every cell of it long along z
        for (var z = 0; z < n; z++)
            for (var x = 0; x < n;)
            {
                var w = runX[z * n + x];
                if (w == 0) { x++; continue; }
                var straight = w >= Nav.TwoLaneWidth && w <= maxWidth;
                for (var i = x; i < x + w && straight; i++) straight = runZ[z * n + i] >= Math.Max(minRun, w + 2);
                if (straight && z % 6 < 3) yield return new Transform3D(dash, new Vector3(x + w / 2f, y, z + 0.5f));
                x += w;
            }
        // roads running along x
        for (var x = 0; x < n; x++)
            for (var z = 0; z < n;)
            {
                var w = runZ[z * n + x];
                if (w == 0) { z++; continue; }
                var straight = w >= Nav.TwoLaneWidth && w <= maxWidth;
                for (var i = z; i < z + w && straight; i++) straight = runX[i * n + x] >= Math.Max(minRun, w + 2);
                if (straight && x % 6 < 3) yield return new Transform3D(dashX, new Vector3(x + 0.5f, y, z + w / 2f));
                z += w;
            }
    }

    static IEnumerable<Transform3D> ParkingStripes(IEnumerable<ParkingLayout.Line> lines, float y)
    {
        foreach (var l in lines)
        {
            var len = (float)l.Length;
            if (len < 0.1f) continue;
            var alongX = Math.Abs(l.Bx - l.Ax) > Math.Abs(l.Bz - l.Az);
            var basis = Basis.FromScale(alongX ? new Vector3(len, 1, 0.1f) : new Vector3(0.1f, 1, len));
            yield return new Transform3D(basis, new Vector3((float)(l.Ax + l.Bx) / 2, y, (float)(l.Az + l.Bz) / 2));
        }
    }

    /// <summary>While dragging parking: the bays as they will be painted, including the parking next to it that joins up.</summary>
    public void ShowGhostParking(Rect2I r)
    {
        var n = _state.PlotSize;
        bool In(int x, int z) => x >= r.Position.X && x < r.End.X && z >= r.Position.Y && z < r.End.Y;
        var lines = ParkingLayout.Lines(n, (x, z) => In(x, z) || (_state.SurfaceAt(x, z) == Surface.Parking && !_curveCells.Contains(z * n + x)),
            (x, z) => !In(x, z) && (_state.SurfaceAt(x, z) == Surface.Asphalt || _curveCells.Contains(z * n + x)),
            (r.Position.X, r.Position.Y, r.End.X - 1, r.End.Y - 1));
        var mat = new StandardMaterial3D { AlbedoColor = new Color("#f2f2ee"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        var mesh = new PlaneMesh { Size = new Vector2(1, 1) };
        foreach (var xf in ParkingStripes(lines, 0.08f))
            _ghost.AddChild(new MeshInstance3D { Mesh = mesh, Transform = xf, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    // ---------------- ghosts ----------------
    public void ClearGhost() { foreach (var c in _ghost.GetChildren()) c.QueueFree(); }

    StandardMaterial3D GhostMat(Color c, float alpha = 0.45f) => new() { AlbedoColor = new Color(c, alpha), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = false };

    public void ShowGhostRect(Rect2I r, Color c, float y, string text = null, bool fenceOutline = false, bool outline = false)
    {
        ClearGhost();
        if (fenceOutline)
        {
            foreach (var (x, z) in GameState.FenceCells(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y))
                _ghost.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.9f, 1.6f, 0.9f) }, Position = new Vector3(x + 0.5f, y + 0.8f, z + 0.5f), MaterialOverride = GhostMat(c) });
        }
        else
        {
            _ghost.AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(r.Size.X, r.Size.Y) }, Position = new Vector3(r.Position.X + r.Size.X / 2f, y + 0.06f, r.Position.Y + r.Size.Y / 2f), MaterialOverride = GhostMat(c) });
            if (outline)
            {
                // low walls along the edges show exactly where the room will go, also on a busy floor
                var wall = new StandardMaterial3D { AlbedoColor = new Color(c.Lightened(0.25f), 0.85f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
                float x0 = r.Position.X, z0 = r.Position.Y, w = r.Size.X, d = r.Size.Y, hgt = 0.5f, t = 0.12f;
                foreach (var (pos, size) in new[]
                {
                    (new Vector3(x0 + w / 2, y + hgt / 2, z0 + t / 2), new Vector3(w, hgt, t)),
                    (new Vector3(x0 + w / 2, y + hgt / 2, z0 + d - t / 2), new Vector3(w, hgt, t)),
                    (new Vector3(x0 + t / 2, y + hgt / 2, z0 + d / 2), new Vector3(t, hgt, d)),
                    (new Vector3(x0 + w - t / 2, y + hgt / 2, z0 + d / 2), new Vector3(t, hgt, d)),
                })
                    _ghost.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = pos, MaterialOverride = wall, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            }
        }
        if (text != null)
            _ghost.AddChild(new Label3D
            {
                Text = text, Font = _font, FontSize = 64, PixelSize = 0.014f, OutlineSize = 14, OutlineModulate = new Color("#111D2B"),
                Modulate = Brand.Ink, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
                Position = new Vector3(r.Position.X + r.Size.X / 2f, y + 2.2f, r.Position.Y + r.Size.Y / 2f),
            });
    }

    public void ShowGhostObjects(IEnumerable<(PlacedObject o, bool ok)> objs, string text = null)
    {
        ClearGhost();
        Vector3 last = default;
        foreach (var (o, ok) in objs)
        {
            var (w, d) = GameState.Footprint(o);
            var y = ObjectY(_state, o);
            var n = Models.Object(o.Kind);
            n.Position = last = new Vector3(o.X + w / 2f, y, o.Z + d / 2f);
            n.RotationDegrees = new Vector3(0, -90 * o.Rot, 0);
            Tint(n, ok ? Brand.Ok : Brand.Critical);
            _ghost.AddChild(n);
            // a clear arrow on the floor pointing out of the front
            var (fw, fd) = (o.Def.W, o.Def.D);
            var arrow = new MeshInstance3D { Mesh = FrontArrow, MaterialOverride = GhostFlat(ok ? Brand.Amber : Brand.Critical, 0.95f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            arrow.Position = new Vector3(0, 0.05f, fd / 2f + 0.08f);
            arrow.Scale = Vector3.One * Math.Clamp(fw * 0.9f, 0.8f, 2.2f);
            n.AddChild(arrow);
            if (o.Kind == ObjKind.Rack)
            {
                // racks are worked on from both sides: show the cold aisle in front and the hot aisle behind
                var front = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(0.96f, 0.96f) }, MaterialOverride = GhostFlat(Brand.Cooling, 0.5f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = new Vector3(0, 0.03f, 1) };
                var back = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(0.96f, 0.96f) }, MaterialOverride = GhostFlat(Brand.Fiber, 0.5f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = new Vector3(0, 0.03f, -1) };
                n.AddChild(front); n.AddChild(back);
            }
        }
        if (text != null)
            _ghost.AddChild(new Label3D
            {
                Text = text, Font = _font, FontSize = 64, PixelSize = 0.014f, OutlineSize = 14, OutlineModulate = new Color("#111D2B"),
                Modulate = Brand.Ink, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, Position = last + new Vector3(0, 3f, 0),
            });
    }

    static ArrayMesh _frontArrow;
    /// <summary>Flat arrow on the floor, pointing along +z from the origin (shaft and a wide head).</summary>
    static ArrayMesh FrontArrow
    {
        get
        {
            if (_frontArrow != null) return _frontArrow;
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            st.SetNormal(Vector3.Up);
            void Tri(Vector2 a, Vector2 b, Vector2 c)
            {
                foreach (var p in new[] { a, c, b }) st.AddVertex(new Vector3(p.X, 0, p.Y));
            }
            Vector2 V(float x, float z) => new(x, z);
            // shaft
            Tri(V(-0.08f, 0), V(0.08f, 0), V(0.08f, 0.3f)); Tri(V(-0.08f, 0), V(0.08f, 0.3f), V(-0.08f, 0.3f));
            // head
            Tri(V(-0.26f, 0.3f), V(0.26f, 0.3f), V(0, 0.62f));
            _frontArrow = st.Commit();
            return _frontArrow;
        }
    }

    static StandardMaterial3D GhostFlat(Color c, float alpha) => new()
    {
        AlbedoColor = new Color(c, alpha), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = alpha < 1 ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = false,
    };

    public void ShowGhostDoor(Door d, bool ok, string text = null)
    {
        ClearGhost();
        var w = Catalog.Doors[d.Type].Width;
        var y = Base(d.Floor);
        var pos = d.Dir == 0 ? new Vector3(d.X, y + 1.1f, d.Z + w / 2f) : new Vector3(d.X + w / 2f, y + 1.1f, d.Z);
        var size = d.Dir == 0 ? new Vector3(0.4f, 2.2f, w) : new Vector3(w, 2.2f, 0.4f);
        _ghost.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = pos, MaterialOverride = GhostMat(ok ? Brand.Ok : Brand.Critical) });
        if (text != null)
            _ghost.AddChild(new Label3D
            {
                Text = text, Font = _font, FontSize = 64, PixelSize = 0.014f, OutlineSize = 14, OutlineModulate = new Color("#111D2B"),
                Modulate = Brand.Ink, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
                Position = pos + new Vector3(0, 1.9f, 0),
            });
    }

    /// <summary>Wall being dragged: a see-through wall on each edge, green where it goes up, red where it cannot.</summary>
    public void ShowGhostWalls(IEnumerable<(int x, int z, int dir)> edges, ISet<(int x, int z, int dir)> free, int floor, string text, bool glass)
    {
        ClearGhost();
        var y = Base(floor);
        Vector3 last = default;
        foreach (var e in edges)
        {
            var ok = free.Contains(e);
            var pos = e.dir == 0 ? new Vector3(e.x, y + 0.6f, e.z + 0.5f) : new Vector3(e.x + 0.5f, y + 0.6f, e.z);
            var size = e.dir == 0 ? new Vector3(0.16f, 1.2f, 1f) : new Vector3(1f, 1.2f, 0.16f);
            _ghost.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = pos, MaterialOverride = GhostMat(ok ? (glass ? Brand.Cooling : Brand.Ok) : Brand.Critical), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            last = pos;
        }
        if (text != null)
            _ghost.AddChild(new Label3D
            {
                Text = text, Font = _font, FontSize = 64, PixelSize = 0.014f, OutlineSize = 14, OutlineModulate = new Color("#111D2B"),
                Modulate = Brand.Ink, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
                Position = last + new Vector3(0, 1.6f, 0),
            });
    }

    /// <summary>Cells being painted with a room type (the paint tool), tinted in the room colour.</summary>
    public void ShowGhostCells(IEnumerable<(int x, int z)> cells, Color c, int floor, string text)
    {
        ClearGhost();
        var y = Base(floor);
        var list = cells.ToList();
        if (list.Count == 0) return;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new PlaneMesh { Size = new Vector2(0.94f, 0.94f) }, InstanceCount = list.Count };
        for (var i = 0; i < list.Count; i++) mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, new Vector3(list[i].x + 0.5f, y + 0.07f, list[i].z + 0.5f)));
        // painted tiles show strongly so a light room colour does not vanish on the pale floor
        _ghost.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = GhostMat(c, 0.8f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        if (text != null)
        {
            var cx = (float)list.Average(p => p.x) + 0.5f; var cz = (float)list.Average(p => p.z) + 0.5f;
            _ghost.AddChild(new Label3D
            {
                Text = text, Font = _font, FontSize = 64, PixelSize = 0.014f, OutlineSize = 14, OutlineModulate = new Color("#111D2B"),
                Modulate = Brand.Ink, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true,
                Position = new Vector3(cx, y + 2.2f, cz),
            });
        }
    }
}
