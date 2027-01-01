using System;
using System.Linq;
using DatacenterArchitect.Sim;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect.Tests;

/// <summary>The small parts on the cooling, power and network equipment (World/WorldView.Details.cs).</summary>
public static partial class TestRunner
{
    static void CloseUpTests()
    {
        foreach (var name in WorldView.DetailedModels)
        {
            var body = Assets.Mesh("made/" + name + ".glb");
            var parts = Assets.Mesh("made/" + name + "_detail.glb");
            Check(body != null && parts != null, $"{name} has its model and its detail model");
            if (body == null || parts == null) continue;
            var (a, b) = (body.GetAabb(), parts.GetAabb());
            // small parts may stick out a little (a pipe, a lifting eye, a work light on the tower), never into the next cell
            Check(b.Position.X > a.Position.X - 0.15f && b.End.X < a.End.X + 0.15f && b.Position.Z > a.Position.Z - 0.15f && b.End.Z < a.End.Z + 0.15f
                && b.Position.Y > -0.02f && b.End.Y < a.End.Y + 0.6f, $"{name}: the small parts stay on the machine ({a} / {b})");
            var tris = Enumerable.Range(0, parts.GetSurfaceCount()).Sum(i => parts.SurfaceGetArrayIndexLen(i) / 3);
            Check(tris is > 500 and < 35000, $"{name}: the small parts stay light enough ({tris} triangles)");
        }
        var kinds = new[] { ObjKind.Crah, ObjKind.Chiller, ObjKind.DryCooler, ObjKind.CoolingTower, ObjKind.Cdu, ObjKind.Pdu, ObjKind.Pdu75, ObjKind.Pdu300, ObjKind.CoreRouter, ObjKind.DistSwitch, ObjKind.Spine, ObjKind.EdgeSwitch24, ObjKind.EdgeSwitch48, ObjKind.Odf, ObjKind.Dwdm };
        Check(kinds.All(k => Array.IndexOf(WorldView.DetailedModels, Models.MadeFile(k)) >= 0), "every cooling, PDU and network device has small parts");
        Check(WorldView.CloseUp.Zip(WorldView.CloseUp.Skip(1)).All(p => p.First < p.Second), "a higher detail level shows the small parts from further away");
    }
}
