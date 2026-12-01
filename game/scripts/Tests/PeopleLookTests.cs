using System;
using System.Linq;
using DatacenterArchitect.Sim;
using DatacenterArchitect.World;
using Godot;

namespace DatacenterArchitect.Tests;

/// <summary>People HD pass: every role gets its own clothes and gear, guards carry no weapon, looks stay the same per person.</summary>
public static partial class TestRunner
{
    static void PeopleLookTests()
    {
        PersonFigure Make(Role r, int id, StaffRole st = StaffRole.Support) => People.Create(r, id, st);
        bool Has(Node n, string pattern) => n.FindChildren(pattern, "", true, false).Count > 0;
        string Head(Node n) => n.FindChildren("*_Head", "MeshInstance3D", true, false).OfType<MeshInstance3D>().First().Mesh.ResourcePath + "";
        bool Helmet(Node n) => n.FindChildren("*_Head", "MeshInstance3D", true, false).OfType<MeshInstance3D>()
            .Any(mi => Enumerable.Range(0, mi.Mesh.GetSurfaceCount()).Any(i => mi.Mesh.SurfaceGetMaterial(i)?.ResourceName is "Worker_Yellow" or "Visor" or "Beige"));

        // security: a uniform (Swat/Soldier body) without helmet, visor or pistol, with cap and radio; both builds
        for (var id = 30; id < 36; id++)
        {
            var g = Make(Role.Staff, id, StaffRole.Guard);
            Check(Has(g, "Swat_Body") || Has(g, "Soldier_Body"), $"guard {id} wears the security uniform");
            Check(!Has(g, "Pistol"), "guards carry no pistol");
            Check(!Helmet(g), "guards wear a cap, not a riot helmet");
            Check(Has(g, "GearHead") && Has(g, "GearChest"), "guard has cap and radio");
            g.Free();
        }
        // builders keep their helmet; indoor technicians go bare-headed with a hi-vis vest and pouches
        var b = Make(Role.Builder, 3);
        Check(Helmet(b) && Has(b, "GearHips"), "builder has a helmet and a tool belt");
        b.Free();
        foreach (var st in new[] { StaffRole.Electrical, StaffRole.Cooling, StaffRole.NetworkEng })
        {
            var t = Make(Role.Staff, 12, st);
            Check(!Helmet(t), $"{st} works indoors without a helmet");
            Check(Has(t, "Worker_Body") && Has(t, "GearHips"), $"{st} wears workwear with pouches");
            var vest = t.FindChildren("Worker_Body", "MeshInstance3D", true, false).OfType<MeshInstance3D>().First();
            var hivis = Enumerable.Range(0, vest.Mesh.GetSurfaceCount()).Select(vest.GetSurfaceOverrideMaterial).OfType<ShaderMaterial>()
                .Any(m => (int)m.GetShaderParameter("trim") == (int)Trim.HiVis);
            Check(hivis, $"{st} vest has reflective bands");
            t.Free();
        }
        // visitors wear a visitor pass, office people an ID card; directors no lanyard
        var v = Make(Role.Visitor, 5);
        Check(Has(v, "Badge"), "visitor wears the visitor pass");
        v.Free();
        var team = Make(Role.Staff, Simulation.TeamEmpBase + 3, StaffRole.Helpdesk);
        Check(Has(team, "IdCard"), "office team member wears an ID card");
        team.Free();
        var ceo = Make(Role.Staff, Simulation.ExecEmpBase + (int)Exec.Ceo, StaffRole.Helpdesk);
        Check(Has(ceo, "Suit_Body") && !Has(ceo, "IdCard"), "the CEO wears a suit and no lanyard");
        ceo.Free();
        // directors and managers: some wear glasses (frames on the head bone)
        var legal = Make(Role.Staff, Simulation.ExecEmpBase + (int)Exec.Legal, StaffRole.Helpdesk);
        Check(Has(legal, "GearHead"), "glasses on the legal director");
        legal.Free();
        // every person keeps the same look; skin always gets the skin shader
        var a1 = Make(Role.Staff, 77, StaffRole.Support); var a2 = Make(Role.Staff, 77, StaffRole.Support);
        Check(Head(a1) == Head(a2), "same person, same head");
        var body1 = a1.FindChildren("*_Body", "MeshInstance3D", true, false).OfType<MeshInstance3D>().First();
        var body2 = a2.FindChildren("*_Body", "MeshInstance3D", true, false).OfType<MeshInstance3D>().First();
        Check(Enumerable.Range(0, body1.Mesh.GetSurfaceCount()).All(i => body1.GetSurfaceOverrideMaterial(i) == body2.GetSurfaceOverrideMaterial(i)), "same person, same (shared) clothes materials");
        Check(a1.Model.Scale == a2.Model.Scale, "same person, same build");
        a1.Free(); a2.Free();
        // a crowd shares materials: 200 people make only a limited number of distinct clothes materials
        var mats = new System.Collections.Generic.HashSet<Material>();
        for (var i = 0; i < 200; i++)
        {
            var p = Make(i % 3 == 0 ? Role.Visitor : Role.Staff, 100 + i, (StaffRole)(i % 18));
            foreach (var mi in p.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
                for (var k = 0; k < mi.GetSurfaceOverrideMaterialCount(); k++) if (mi.GetSurfaceOverrideMaterial(k) is { } m) mats.Add(m);
            p.Free();
        }
        Check(mats.Count < 400, $"crowd materials are shared ({mats.Count})");
        // other builds and heights exist
        var scales = Enumerable.Range(0, 30).Select(i => { var p = Make(Role.Visitor, 200 + i); var s = p.Model.Scale; p.Free(); return s; }).ToList();
        Check(scales.Select(s => Mathf.Snapped(s.Y, 0.01f)).Distinct().Count() > 5 && scales.Select(s => Mathf.Snapped(s.X, 0.01f)).Distinct().Count() > 5, "people differ in height and build");
    }
}
