using System;
using System.Collections.Generic;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// The lobby (Sim/Lobby.cs) in the world: the company logo and name on the logo wall, and the glass flaps of the
/// speed gates that swing open when someone walks through and close behind them.
/// </summary>
public partial class WorldView
{
    sealed class GateFlaps
    {
        public Node3D Left, Right;
        public Vector3 At;
        public int Floor;
        public float Open;
    }

    readonly List<GateFlaps> _speedGates = new();

    /// <summary>The logo and the company name on the dark plate of a logo wall (local space: front +Z).</summary>
    void LogoWallSign(Node3D wall)
    {
        // the plate's face is 0.25 m behind the centre (the wall stands against the room wall at -Z)
        const float face = -0.235f;
        var name = _state.Options.Company ?? "";
        var hasName = name.Length > 0;
        LogoArt.Quad(wall, new Vector3(hasName ? -0.7f : 0, 1.62f, face), 0.82f);
        if (!hasName) return;
        // as large as fits between the logo and the right edge of the plate
        var px = Math.Min(0.0042f, 1.28f / Math.Max(1f, _font.GetStringSize(name, HorizontalAlignment.Left, -1, 96).X));
        wall.AddChild(new Label3D
        {
            Text = name, Font = _font, FontSize = 96, PixelSize = px, OutlineSize = 0,
            Modulate = new Color(_state.Logo.Primary).Lightened(0.35f), HorizontalAlignment = HorizontalAlignment.Left,
            Position = new Vector3(-0.2f, 1.62f, face + 0.005f), Shaded = true, DoubleSided = false,
        });
    }

    /// <summary>Remember a speed gate's flaps so they can open for walkers.</summary>
    void AddSpeedGate(Node3D n, PlacedObject o, Vector3 pos)
    {
        if (n.GetNodeOrNull<Node3D>("FlapL") is not { } l || n.GetNodeOrNull<Node3D>("FlapR") is not { } r) return;
        _speedGates.Add(new GateFlaps { Left = l, Right = r, At = pos, Floor = o.Floor });
    }

    /// <summary>Flaps open (turn 90° along the passage) while a person is within reach, and close again after them.</summary>
    void AnimateSpeedGates(double delta)
    {
        if (_speedGates.Count == 0 || _sim == null) return;
        var step = (float)Math.Min(delta, 0.1) * 4f;
        var me = Walker != null && Walker.Camera.Current ? Walker.Feet : (Vector3?)null;
        const float reach = 0.9f;
        foreach (var g in _speedGates)
        {
            if (!IsInstanceValid(g.Left)) continue;
            var near = false;
            foreach (var a in _sim.Agents)
            {
                if (a.Floor != g.Floor || a.Role is Role.Truck) continue;
                float dx = (float)a.X - g.At.X, dz = (float)a.Z - g.At.Z;
                if (dx * dx + dz * dz < reach * reach) { near = true; break; }
            }
            if (!near && me is { } p && Walker.Floor == g.Floor)
            {
                float dx = p.X - g.At.X, dz = p.Z - g.At.Z;
                near = dx * dx + dz * dz < reach * reach;
            }
            var target = near ? 1f : 0f;
            if (Mathf.IsEqualApprox(g.Open, target)) continue;
            g.Open = Mathf.MoveToward(g.Open, target, step);
            var e = g.Open * g.Open * (3 - 2 * g.Open);
            g.Left.RotationDegrees = new Vector3(0, -90 * e, 0);
            g.Right.RotationDegrees = new Vector3(0, 180 + 90 * e, 0);
        }
    }
}
