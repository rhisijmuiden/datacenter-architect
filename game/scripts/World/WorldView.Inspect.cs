using System;
using System.Collections.Generic;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// Round Z3 (sketch board 11), rack inspection in first person: the walker opens a rack's perforated front door (E), a
/// cyan frame follows the unit under the crosshair, a failed or worn disk blinks amber, and T switches on a thermal
/// camera that paints the floor's heat field (cold aisles blue, hot aisles red) over the picture.
/// </summary>
public partial class WorldView
{
    List<(PlacedObject, float)> _rackList = new();
    Node3D _inspectRoot;
    Node3D _doorPivot;
    PlacedObject _openRack;
    float _doorOpen, _doorTarget;
    MeshInstance3D _focusFrame, _faultLed;
    (int rack, int u) _focus = (-1, -1);
    MeshInstance3D _thermal;
    ImageTexture _heatTex;
    double _heatTimer;
    string _heatKey = "";

    /// <summary>The rack the walker has open (or is opening/closing), or null.</summary>
    public PlacedObject OpenRack => _openRack;
    /// <summary>Thermal camera on (first person only).</summary>
    public bool Thermal { get; set; }

    /// <summary>The floor height a rack stands on (racks in a hall stand on the raised floor).</summary>
    public float RackY(PlacedObject o) => _state == null ? 0 : ObjectY(_state, o);

    /// <summary>Open a rack's front door. A rack that already stands open (about one in twenty) just becomes the inspected one.</summary>
    public void OpenRackDoor(PlacedObject o)
    {
        if (o == null) return;
        if (_openRack != null && _openRack != o) DropRack();
        EnsureInspectRoot();
        _openRack = o;
        _doorTarget = 1;
        if (RackRenderer.DoorOpen(o.Id) && o.Status == ObjStatus.Live) { _doorOpen = 1; return; }
        if (RackRenderer.Opened.Add(o.Id)) { _racks.Update(_rackList); BuildDoor(o); _doorOpen = 0; }
    }

    /// <summary>Swing the door shut; the instanced door comes back when it is closed.</summary>
    public void CloseRackDoor()
    {
        if (_openRack == null) return;
        _doorTarget = 0;
        if (_doorPivot == null) DropRack();
    }

    /// <summary>The door is open far enough to see (and point at) the servers.</summary>
    public bool RackVisible => _openRack != null && _doorOpen > 0.6f && _doorTarget > 0;

    void DropRack()
    {
        if (_openRack != null && RackRenderer.Opened.Remove(_openRack.Id)) _racks.Update(_rackList);
        _doorPivot?.QueueFree(); _doorPivot = null;
        _openRack = null; _doorOpen = 0; _doorTarget = 0;
        SetUnitFocus(null, null);
    }

    void EnsureInspectRoot()
    {
        if (_inspectRoot != null) return;
        _inspectRoot = new Node3D { Name = "Inspect" };
        AddChild(_inspectRoot);
    }

    void BuildDoor(PlacedObject o)
    {
        _doorPivot?.QueueFree();
        var f = RackInspect.Frame(o, RackY(o));
        // the hinge on the left edge of the door (seen from the front), the same swing the renderer uses for open racks
        _doorPivot = new Node3D { Name = "RackDoor", Transform = f * new Transform3D(Basis.Identity, new Vector3(-0.47f, 1.05f, 0.494f)) };
        _doorPivot.AddChild(new MeshInstance3D { Mesh = RackRenderer.Door, MaterialOverride = HallLook.Door, Position = new Vector3(0.47f, 0, 0) });
        _doorPivot.AddChild(new MeshInstance3D { Mesh = RackRenderer.Door, MaterialOverride = HallLook.Door, Position = new Vector3(0.47f, 0, -0.002f), RotationDegrees = new Vector3(0, 180, 0) });
        if (Assets.Mesh("made/rack_handle.glb", RackRenderer.RackMat) is { } handle)
            _doorPivot.AddChild(new MeshInstance3D { Mesh = handle, Position = new Vector3(0.86f, 0, 0.002f) });
        _inspectRoot.AddChild(_doorPivot);
    }

    /// <summary>Frame the unit under the crosshair (null = none) and show its failed disk blinking.</summary>
    public void SetUnitFocus(PlacedObject o, ServerFill.Unit? unit)
    {
        var key = o == null || unit == null ? (-1, -1) : (o.Id, unit.Value.U);
        if (key == _focus) return;
        _focus = key;
        _focusFrame?.QueueFree(); _focusFrame = null;
        if (o == null || unit == null) return;
        EnsureInspectRoot();
        var u = unit.Value;
        var f = RackInspect.Frame(o, RackY(o));
        var h = u.Height * ServerFill.UHeight;
        var cy = ServerFill.Bottom + (u.U + u.Height / 2f) * ServerFill.UHeight;
        var mesh = FrameMesh(ServerFill.Width + 0.012f, h + 0.006f, 0.004f);
        _focusFrame = new MeshInstance3D { Mesh = mesh, MaterialOverride = FocusMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Transform = f * new Transform3D(Basis.Identity, new Vector3(0, cy, ServerFill.FrontZ + 0.006f)) };
        _inspectRoot.AddChild(_focusFrame);
    }

    /// <summary>A rectangle outline of thin bars (w × h, bar thickness t) facing +z.</summary>
    static ArrayMesh FrameMesh(float w, float h, float t)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        void Quad(float x0, float y0, float x1, float y1)
        {
            st.SetNormal(Vector3.Back);
            st.AddVertex(new Vector3(x0, y0, 0)); st.AddVertex(new Vector3(x1, y0, 0)); st.AddVertex(new Vector3(x1, y1, 0));
            st.AddVertex(new Vector3(x0, y0, 0)); st.AddVertex(new Vector3(x1, y1, 0)); st.AddVertex(new Vector3(x0, y1, 0));
        }
        float hw = w / 2, hh = h / 2;
        Quad(-hw, -hh, hw, -hh + t); Quad(-hw, hh - t, hw, hh);
        Quad(-hw, -hh, -hw + t, hh); Quad(hw - t, -hh, hw, hh);
        return st.Commit();
    }

    static StandardMaterial3D _focusMat;
    static StandardMaterial3D FocusMat => _focusMat ??= new StandardMaterial3D
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.33f, 0.82f, 0.95f), CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        NoDepthTest = false,
    };

    static ShaderMaterial _faultMat;
    /// <summary>A disk LED that blinks amber, about twice a second.</summary>
    static ShaderMaterial FaultMat => _faultMat ??= new ShaderMaterial { Shader = new Shader { Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled;
void fragment() {
    float on = step(0.45, fract(TIME * 2.1));
    vec2 d = UV - 0.5;
    float m = 1.0 - smoothstep(0.32, 0.5, length(d));
    ALBEDO = vec3(1.0, 0.6, 0.1) * mix(0.25, 3.2, on);
    ALPHA = m;
}
" } };

    /// <summary>Keep the amber LED on the faulty unit of the open rack while the door is open.</summary>
    void SyncFault()
    {
        var o = _openRack;
        var fault = o == null ? RackFault.None : _state.FaultOf(o);
        if (o == null || fault == RackFault.None || _doorOpen < 0.3f)
        {
            if (_faultLed != null) { _faultLed.QueueFree(); _faultLed = null; }
            return;
        }
        var units = RackInspect.Units(_state, o);
        var i = RackInspect.FaultIndex(o, units);
        if (i < 0) return;
        var key = $"{o.Id}:{i}";
        if (_faultLed != null && (string)_faultLed.GetMeta("key") == key) return;
        _faultLed?.QueueFree();
        EnsureInspectRoot();
        var u = units[i];
        // the disk bay's LED sits on the right of the drive bays; which bay comes from the card's disk number
        var bay = RackInspect.FaultDisk(o) - 1;
        var x = -ServerFill.Width / 2 + 0.06f + (bay % 8) * 0.055f;
        var y = ServerFill.Bottom + (u.U + u.Height * 0.5f) * ServerFill.UHeight;
        _faultLed = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(0.014f, 0.014f) }, MaterialOverride = FaultMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Transform = RackInspect.Frame(o, RackY(o)) * new Transform3D(Basis.Identity, new Vector3(x, y, ServerFill.FrontZ + 0.004f)) };
        _faultLed.SetMeta("key", key);
        _inspectRoot.AddChild(_faultLed);
    }

    void SyncInspect(double delta)
    {
        var dt = (float)Math.Min(delta, 0.1);
        if (_openRack != null)
        {
            if (!_state.Objects.Contains(_openRack)) DropRack();
            else
            {
                _doorOpen = Mathf.MoveToward(_doorOpen, _doorTarget, dt * 2.4f);
                if (_doorPivot != null)
                {
                    var e = _doorOpen * _doorOpen * (3 - 2 * _doorOpen);
                    _doorPivot.Rotation = new Vector3(0, -1.75f * e, 0);
                }
                if (_doorTarget <= 0 && _doorOpen <= 0) DropRack();
            }
        }
        if (_state != null) SyncFault();
        SyncThermal(delta);
    }

    // ---------------- thermal camera ----------------

    const string ThermalCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;

uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform sampler2D heat : filter_linear, repeat_disable;
// x, z of the field's corner and its size in metres
uniform vec4 heat_rect = vec4(0.0, 0.0, 1.0, 1.0);
uniform float outside = 12.0;
uniform float floor_y = 0.0;
uniform float has_field = 0.0;

void vertex() {
    POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

vec3 palette(float c) {
    float k = clamp((c - 16.0) / 32.0, 0.0, 1.0) * 7.0;
    vec3 s0 = vec3(0.07, 0.04, 0.23), s1 = vec3(0.12, 0.25, 0.82), s2 = vec3(0.09, 0.72, 0.9), s3 = vec3(0.25, 0.85, 0.54);
    vec3 s4 = vec3(0.95, 0.89, 0.23), s5 = vec3(1.0, 0.48, 0.12), s6 = vec3(0.91, 0.14, 0.12), s7 = vec3(1.0, 0.95, 0.9);
    if (k < 1.0) return mix(s0, s1, k);
    if (k < 2.0) return mix(s1, s2, k - 1.0);
    if (k < 3.0) return mix(s2, s3, k - 2.0);
    if (k < 4.0) return mix(s3, s4, k - 3.0);
    if (k < 5.0) return mix(s4, s5, k - 4.0);
    if (k < 6.0) return mix(s5, s6, k - 5.0);
    return mix(s6, s7, clamp(k - 6.0, 0.0, 1.0));
}

void fragment() {
    float depth = textureLod(depth_tex, SCREEN_UV, 0.0).r;
    vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
    view.xyz /= view.w;
    vec3 world = (INV_VIEW_MATRIX * vec4(view.xyz, 1.0)).xyz;
    float t = outside;
    if (depth <= 0.000001) t = outside - 25.0; // open sky reads very cold
    else {
        vec2 uv = (world.xz - heat_rect.xy) / heat_rect.zw;
        if (has_field > 0.5 && uv.x >= 0.0 && uv.y >= 0.0 && uv.x <= 1.0 && uv.y <= 1.0) t = texture(heat, uv).r;
        // hot air rises: warm air pools under the ceiling over hot aisles, the floor is a little cooler
        float h = world.y - floor_y;
        float hot = clamp((t - 22.0) / 14.0, 0.0, 1.0);
        t += max(h - 1.0, 0.0) * 1.7 * hot - (h < 0.08 ? 1.0 : 0.0);
    }
    vec3 base = textureLod(screen_tex, SCREEN_UV, 0.0).rgb;
    float lum = dot(base, vec3(0.299, 0.587, 0.114));
    // shapes stay readable: a touch of the picture's brightness and lit edges where the depth jumps
    float edge = clamp(length(vec2(dFdx(view.z), dFdy(view.z))) * 3.0, 0.0, 1.0);
    vec3 col = palette(t);
    col *= 0.78 + 0.45 * clamp(lum * 1.8, 0.0, 1.0);
    col = mix(col, vec3(1.0), edge * 0.18);
    // sensor grain
    float g = fract(sin(dot(FRAGCOORD.xy + TIME * 61.0, vec2(12.9898, 78.233))) * 43758.5453);
    col += (g - 0.5) * 0.035;
    // the palette is in display colours: to linear, and a little stronger so the tonemapper keeps it vivid
    col = pow(clamp(col, 0.0, 1.0), vec3(2.2));
    float grey = dot(col, vec3(0.2126, 0.7152, 0.0722));
    ALBEDO = mix(vec3(grey), col, 1.35) * 0.85;
    ALPHA = 0.995;
}
";

    void SyncThermal(double delta)
    {
        var on = Thermal && Walker != null && Walker.Camera.Current;
        if (!on)
        {
            if (_thermal != null) _thermal.Visible = false;
            return;
        }
        if (_thermal == null)
        {
            _thermal = new MeshInstance3D
            {
                Name = "Thermal", Mesh = new QuadMesh { Size = new Vector2(2, 2) }, ExtraCullMargin = 16384,
                MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = ThermalCode } },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_thermal);
        }
        _thermal.Visible = true;
        var mat = (ShaderMaterial)_thermal.MaterialOverride;
        var outside = _state.Weather.TempC;
        mat.SetShaderParameter("outside", (float)outside);
        mat.SetShaderParameter("floor_y", Walker.Inside != null || Walker.Floor != 0 ? Base(Walker.Floor) : 0f);
        _heatTimer -= delta;
        var b = Walker.Inside;
        var key = b == null ? "" : $"{b.Id}:{Walker.Floor}";
        if (_heatTimer > 0 && key == _heatKey) return;
        _heatTimer = 1.5;
        _heatKey = key;
        if (b == null) { mat.SetShaderParameter("has_field", 0f); return; }
        var field = RackInspect.HeatField(_state, b, Walker.Floor, outside, out var area);
        int w = area.Size.X * RackInspect.HeatRes, d = area.Size.Y * RackInspect.HeatRes;
        var bytes = new byte[field.Length * 4];
        Buffer.BlockCopy(field, 0, bytes, 0, bytes.Length);
        var img = Image.CreateFromData(w, d, false, Image.Format.Rf, bytes);
        if (_heatTex == null || _heatTex.GetWidth() != w || _heatTex.GetHeight() != d) _heatTex = ImageTexture.CreateFromImage(img);
        else _heatTex.Update(img);
        mat.SetShaderParameter("heat", _heatTex);
        mat.SetShaderParameter("heat_rect", new Vector4(area.Position.X, area.Position.Y, area.Size.X, area.Size.Y));
        mat.SetShaderParameter("has_field", 1f);
    }

    /// <summary>Leaving first person: close the rack and switch the thermal camera off.</summary>
    public void EndInspect()
    {
        Thermal = false;
        if (_thermal != null) _thermal.Visible = false;
        DropRack();
    }
}
