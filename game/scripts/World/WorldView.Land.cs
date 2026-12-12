using System;
using System.Collections.Generic;
using DatacenterArchitect.Core;
using Godot;

namespace DatacenterArchitect.World;

/// <summary>
/// The land around the site in HD: rolling hills on the horizon (a height-field ring with woods and fields painted in by
/// vertex colour over the grass photo texture), and the public roads with kerbs, edge lines, gully grates, worn wheel
/// tracks and the odd repaired patch.
/// </summary>
public partial class WorldView
{
    /// <summary>A ring of low hills from 260 m out, flat under the site and the near surroundings.</summary>
    static void Hills(Node3D root, int s)
    {
        var centre = new Vector2(s / 2f, s / 2f);
        var noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.0035f, FractalOctaves = 4, Seed = 11 };
        var woods = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.012f, FractalOctaves = 3, Seed = 5 };
        const int n = 120;
        const float size = 1900, inner = 270, outer = 760;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float H(float x, float z)
        {
            var r = new Vector2(x, z).DistanceTo(centre);
            var t = Mathf.SmoothStep(inner, outer, r);
            var h = (noise.GetNoise2D(x, z) * 0.5f + 0.55f) * 70 + 8;
            return t * h - 0.6f;
        }
        var cell = size / n;
        var verts = new Vector3[n + 1, n + 1];
        var cols = new Color[n + 1, n + 1];
        for (var j = 0; j <= n; j++)
            for (var i = 0; i <= n; i++)
            {
                var x = centre.X - size / 2 + i * cell; var z = centre.Y - size / 2 + j * cell;
                verts[i, j] = new Vector3(x, H(x, z), z);
                // dark woods on the slopes, lighter fields in the valleys, all over the grass texture
                var w = woods.GetNoise2D(x, z);
                var c = new Color(1, 1, 1);
                if (w > 0.1f) c = new Color(0.55f, 0.66f, 0.5f).Lerp(new Color(0.42f, 0.52f, 0.4f), Mathf.Clamp((w - 0.1f) * 3, 0, 1));
                else if (w < -0.35f) c = new Color(1.18f, 1.08f, 0.78f);
                cols[i, j] = c;
            }
        for (var j = 0; j < n; j++)
            for (var i = 0; i < n; i++)
            {
                var a = verts[i, j]; var b = verts[i + 1, j]; var c = verts[i + 1, j + 1]; var d = verts[i, j + 1];
                // skip quads that stay flat and hidden under the ground plane
                if (a.Y < 0 && b.Y < 0 && c.Y < 0 && d.Y < 0) continue;
                void V(int ii, int jj) { st.SetColor(cols[ii, jj]); st.AddVertex(verts[ii, jj]); }
                V(i, j); V(i + 1, j); V(i + 1, j + 1);
                V(i, j); V(i + 1, j + 1); V(i, j + 1);
            }
        st.GenerateNormals();
        var mat = GrassMat(Brand.Grass, 60);
        mat.VertexColorUseAsAlbedo = true;
        root.AddChild(new MeshInstance3D { Name = "Hills", Mesh = st.Commit(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _hillMat = mat;
    }

    static StandardMaterial3D _hillMat;

    /// <summary>Kerbs, edge lines, gully grates, wheel tracks and patches on the public road (along x at z = s + 1 .. s + 7)
    /// and the side road (along z at x = -12 .. -6).</summary>
    static void RoadDetail(Node3D root, int s)
    {
        var kerb = Textured(new StandardMaterial3D { AlbedoColor = Lift(new Color("#b9b5ad")), Roughness = 0.85f }, "concrete_floor_02", 1.2f, 10, 0.6f);
        var kerbLook = WeatherCoat.Ground(kerb, false);
        var kerbs = new List<Transform3D>();
        var lines = new List<Transform3D>();
        var grates = new List<Transform3D>();
        var tracks = new List<Transform3D>();
        var patches = new List<Transform3D>();
        var rng = new Random(77);
        // public road: kerbs on both sides (the side road meets it at x -12 .. -6, no kerb there on the north side)
        for (var x = s / 2f + -420; x < s / 2f + 480; x += 1)
        {
            // a raised kerb on the pavement side; a flush concrete edge on the site side, where driveways cross it
            kerbs.Add(new Transform3D(Basis.FromScale(new Vector3(0.98f, 0.13f, 0.16f)), new Vector3(x + 0.5f, 0.05f, s + 7.05f)));
            if (x + 1 < -12.4f || x > -5.6f) kerbs.Add(new Transform3D(Basis.FromScale(new Vector3(0.98f, 0.03f, 0.2f)), new Vector3(x + 0.5f, -0.003f, s + 0.95f)));
        }
        lines.Add(new Transform3D(Basis.FromScale(new Vector3(900, 1, 0.1f)), new Vector3(s / 2f, -0.008f, s + 6.6f)));
        // the northern edge line stops at the junction
        float west = s / 2f - 450, east = s / 2f + 450;
        lines.Add(new Transform3D(Basis.FromScale(new Vector3(-12.6f - west, 1, 0.1f)), new Vector3((west - 12.6f) / 2, -0.008f, s + 1.4f)));
        lines.Add(new Transform3D(Basis.FromScale(new Vector3(east + 5.4f, 1, 0.1f)), new Vector3((east - 5.4f) / 2, -0.008f, s + 1.4f)));
        for (var x = -400f; x < 500; x += 22 + (float)rng.NextDouble() * 8)
        {
            if (x > -16 && x < -2) continue;
            grates.Add(new Transform3D(Basis.FromScale(new Vector3(0.6f, 0.02f, 0.35f)), new Vector3(x, -0.005f, s + 6.75f)));
            if (rng.Next(2) == 0) grates.Add(new Transform3D(Basis.FromScale(new Vector3(0.6f, 0.02f, 0.35f)), new Vector3(x + 9, -0.005f, s + 1.25f)));
        }
        // wheel tracks: two darker bands per lane
        foreach (var z in new[] { 1.9f, 3.1f, 4.9f, 6.1f })
            tracks.Add(new Transform3D(Basis.FromScale(new Vector3(900, 1, 0.55f)), new Vector3(s / 2f, -0.0125f, s + z)));
        for (var i = 0; i < 14; i++)
        {
            var px = -380 + (float)rng.NextDouble() * 860; var w = 1.5f + (float)rng.NextDouble() * 3;
            patches.Add(new Transform3D(Basis.FromScale(new Vector3(w, 1, 1.2f + (float)rng.NextDouble() * 1.6f)), new Vector3(px, -0.0128f, s + 2 + (float)rng.NextDouble() * 4)));
        }
        // side road: kerbs, edge lines and tracks along z
        for (var z = -180f; z < s + 1; z += 1)
            foreach (var x in new[] { -12.05f, -5.95f })
                kerbs.Add(new Transform3D(Basis.FromScale(new Vector3(0.2f, 0.03f, 0.98f)), new Vector3(x, -0.003f, z + 0.5f)));
        foreach (var x in new[] { -11.6f, -6.4f })
            lines.Add(new Transform3D(Basis.FromScale(new Vector3(0.1f, 1, s + 180)), new Vector3(x, -0.009f, (s - 180) / 2f)));
        foreach (var x in new[] { -10.9f, -9.7f, -8.3f, -7.1f })
            tracks.Add(new Transform3D(Basis.FromScale(new Vector3(0.5f, 1, s + 180)), new Vector3(x, -0.0127f, (s - 180) / 2f)));
        var plane = new PlaneMesh { Size = Vector2.One };
        MultiMat(root, new BoxMesh { Size = Vector3.One }, kerbs, kerbLook).CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
        Multi(root, plane, lines, new Color("#ece6cc"), false);
        MultiMat(root, new BoxMesh { Size = Vector3.One }, grates, new StandardMaterial3D { AlbedoColor = new Color("#24272b"), Metallic = 0.6f, Roughness = 0.5f });
        var trackMat = new StandardMaterial3D
        {
            AlbedoColor = new Color("#15181c", 0.22f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.6f,
            AlbedoTexture = Grain, Uv1Triplanar = true, Uv1WorldTriplanar = true, Uv1Scale = Vector3.One / 6f,
        };
        MultiMat(root, plane, tracks, trackMat);
        MultiMat(root, plane, patches, SurfaceMat(new Color("#3a3f46"), 0.8f));
    }
}
