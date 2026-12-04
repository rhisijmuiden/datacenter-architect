using System;
using System.Collections.Generic;
using System.Linq;
using DatacenterArchitect.Core;
using DatacenterArchitect.Sim;
using Godot;

namespace DatacenterArchitect.UI;

/// <summary>
/// Multi-site phase M3: the backbone on the region map. Rented links follow the carriers' route through the cities on the
/// way (you see the detour), an own trench runs straight. A wavelength is a dashed line, dark fiber a solid one, an own
/// route a thick line with a glow; while it is being dug the dug part is solid and a little crew crawls along the rest.
/// Light pulses run along live links, faster with more traffic, and every link carries its round-trip time.
/// </summary>
public partial class RegionMap
{
    /// <summary>The link picked in the side card (drawn brighter).</summary>
    public BackboneLink Link;
    /// <summary>A planned link to preview (from, to, kind), drawn as a faint line.</summary>
    public (GameState a, GameState b, LinkKind kind)? Planned;

    bool Animating() => (Layers & MapLayer.Backbone) != 0 && Company?.Invoke()?.Hq.Links.Count > 0;

    /// <summary>The points a link runs through on the map (km space).</summary>
    static List<Vector2> LinkPoints(GameState from, GameState to, LinkKind kind, IList<string> via)
    {
        var pts = new List<Vector2> { CampusAt(from) };
        if (kind != LinkKind.OwnRoute && via != null)
            for (var i = 1; i < via.Count - 1; i++) pts.Add(At(Cities.Get(via[i])));
        pts.Add(CampusAt(to));
        return pts;
    }

    static float Length(IReadOnlyList<Vector2> p)
    {
        var len = 0f;
        for (var i = 0; i + 1 < p.Count; i++) len += p[i].DistanceTo(p[i + 1]);
        return len;
    }

    /// <summary>The point at a share (0..1) of the way along a polyline.</summary>
    static Vector2 Along(IReadOnlyList<Vector2> p, float t)
    {
        var want = Length(p) * Math.Clamp(t, 0, 1);
        for (var i = 0; i + 1 < p.Count; i++)
        {
            var seg = p[i].DistanceTo(p[i + 1]);
            if (want <= seg || i + 2 == p.Count) return seg < 1e-6f ? p[i] : p[i].Lerp(p[i + 1], Math.Clamp(want / seg, 0, 1));
            want -= seg;
        }
        return p[^1];
    }

    static List<Vector2> Part(IReadOnlyList<Vector2> p, float t0, float t1)
    {
        var total = Length(p);
        var outp = new List<Vector2> { Along(p, t0) };
        var run = 0f;
        for (var i = 0; i + 1 < p.Count; i++)
        {
            run += p[i].DistanceTo(p[i + 1]);
            var t = total < 1e-6f ? 1 : run / total;
            if (t > t0 && t < t1) outp.Add(p[i + 1]);
        }
        outp.Add(Along(p, t1));
        return outp;
    }

    void DrawBackbone(Company company, Font font, Font semi)
    {
        var hq = company.Hq;
        if ((Layers & MapLayer.Backbone) == 0) return;
        var groups = hq.Links.GroupBy(l => (l.A, l.B)).ToList();
        foreach (var g in groups)
        {
            var list = g.OrderBy(l => l.Kind).ToList();
            for (var i = 0; i < list.Count; i++)
            {
                var l = list[i];
                var a = hq.Company?.ById(l.A); var b = hq.Company?.ById(l.B);
                if (a == null || b == null) continue;
                // two or three links between the same campuses lie side by side
                var off = (i - (list.Count - 1) / 2f) * 6;
                DrawLink(hq, l, LinkPoints(a, b, l.Kind, l.Via), off, font, semi);
            }
        }
        if (Planned is { } p && p.a != null && p.b != null)
        {
            var via = p.kind == LinkKind.OwnRoute ? null : Backbone.CarrierRoute(p.a.CityDef.Id, p.b.CityDef.Id).via;
            var pts = LinkPoints(p.a, p.b, p.kind, via).Select(Screen).ToArray();
            var pulse = 0.55f + 0.45f * Mathf.Sin((float)_clock * 3);
            for (var i = 0; i + 1 < pts.Length; i++) DrawDashedLine(pts[i], pts[i + 1], new Color(Brand.Amber, 0.8f * pulse), 2.5f, 5, true, true);
        }
    }

    void DrawLink(GameState hq, BackboneLink l, List<Vector2> km, float off, Font font, Font semi)
    {
        var pts = km.Select(Screen).ToList();
        if (pts.Count < 2) return;
        // shift sideways so parallel links don't overlap
        var dir = (pts[^1] - pts[0]).Normalized();
        var side = new Vector2(-dir.Y, dir.X) * off;
        for (var i = 0; i < pts.Count; i++) pts[i] += side;
        var sel = ReferenceEquals(l, Link);
        var col = new Color(Brand.Fiber, sel ? 1f : 0.85f);
        var width = l.Kind switch { LinkKind.OwnRoute => 4f, LinkKind.DarkFiber => 3f, _ => 2f } + (sel ? 1.5f : 0);
        var arr = pts.ToArray();

        if (l.State == LinkState.Digging)
        {
            // the dug part solid, the rest dotted; the crew (an amber dot with a little arm) works at the head
            var t = (float)l.Progress;
            var done = Part(pts, 0, t).ToArray();
            if (done.Length >= 2) DrawPolyline(done, col, width, true);
            var rest = Part(pts, t, 1).ToArray();
            for (var i = 0; i + 1 < rest.Length; i++) DrawDashedLine(rest[i], rest[i + 1], new Color(Brand.Fiber, 0.35f), 2, 4, true, true);
            var head = Along(pts, t);
            var bob = Mathf.Sin((float)_clock * 6) * 2;
            DrawCircle(head, 6, new Color(Brand.Amber, 0.25f));
            DrawRect(new Rect2(head - new Vector2(4, 3), new Vector2(8, 5)), Brand.Amber);
            DrawLine(head + new Vector2(2, -2), head + new Vector2(7, -6 + bob), Brand.Amber, 1.5f, true);
            DrawLine(head + new Vector2(7, -6 + bob), head + new Vector2(10, -2 + bob), Brand.Amber, 1.5f, true);
            Tag(head + new Vector2(0, -18), Loc.T("bb_map_digging", (l.Progress * 100).ToString("0", Culture)), Brand.Amber, font, 11);
            return;
        }
        if (l.State == LinkState.Ordered)
        {
            for (var i = 0; i + 1 < arr.Length; i++) DrawDashedLine(arr[i], arr[i + 1], new Color(Brand.Fiber, 0.4f), 2, 3, true, true);
            return;
        }
        if (l.Kind == LinkKind.OwnRoute) DrawPolyline(arr, new Color(Brand.Fiber, 0.18f), width + 6, true);
        if (l.Kind == LinkKind.Wave)
            for (var i = 0; i + 1 < arr.Length; i++) DrawDashedLine(arr[i], arr[i + 1], col, width, 7, true, true);
        else DrawPolyline(arr, col, width, true);
        // light pulses run both ways; more traffic, more pulses
        var len = Length(pts);
        if (len > 20)
        {
            var use = l.Capacity <= 0 ? 0 : Math.Clamp(l.UsedGbps / l.Capacity, 0, 1);
            var n = 1 + (int)(use * 4) + (int)(len / 160);
            var full = l.UsedGbps > l.Capacity + 1e-9;
            var dot = full ? Brand.Critical : new Color("#c58bff");
            for (var k = 0; k < n; k++)
            {
                var t = (float)((_clock * 0.25 + k / (double)n) % 1);
                DrawCircle(Along(pts, t), 2.5f, dot);
                DrawCircle(Along(pts, 1 - t), 2f, new Color(dot, 0.6f));
            }
        }
        // the round trip, halfway (the longest leg for a route through cities)
        if (len > 70)
        {
            var mid = Along(pts, 0.5f) + new Vector2(0, -12) + side;
            Tag(mid, l.RttMs.ToString("0.0", Culture) + " ms", sel ? Brand.Amber : Brand.Fiber, semi, 12);
        }
    }

    /// <summary>A live link under the mouse (for the hover cursor and a click that selects it).</summary>
    public BackboneLink LinkAt(Vector2 at)
    {
        var company = Company?.Invoke();
        if (company == null || (Layers & MapLayer.Backbone) == 0) return null;
        BackboneLink best = null; var bd = 7f;
        foreach (var l in company.Hq.Links)
        {
            var a = company.ById(l.A); var b = company.ById(l.B);
            if (a == null || b == null) continue;
            var pts = LinkPoints(a, b, l.Kind, l.Via).Select(Screen).ToList();
            for (var i = 0; i + 1 < pts.Count; i++)
            {
                var d = at.DistanceTo(Geometry2D.GetClosestPointToSegment(at, pts[i], pts[i + 1]));
                if (d < bd) { bd = d; best = l; }
            }
        }
        return best;
    }
}
