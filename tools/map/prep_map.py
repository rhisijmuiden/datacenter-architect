"""Builds game/assets/map/europe.txt for the region map (multi-site phase M2) from Natural Earth (public domain).

Download the 1:50m GeoJSON files ne_50m_land, ne_50m_admin_0_boundary_lines_land, ne_50m_rivers_lake_centerlines
and ne_50m_lakes from https://github.com/nvkelso/natural-earth-vector (geojson/) into one folder, then:

    pip install shapely mapbox_earcut
    python3 tools/map/prep_map.py <folder> game/assets/map/europe.txt

Output, one record per line, coordinates as lon lat in degrees with two decimals:
    F x y x y x y ...   land triangles (three points each), already triangulated
    C x y x y ...       coastline ring (outline)
    W x y x y ...       lake triangles
    B x y x y ...       country border
    R x y x y ...       river
"""
import json, sys
import numpy as np
import mapbox_earcut as earcut
from shapely.geometry import shape, box, Polygon, MultiPolygon, LineString, MultiLineString

BBOX = box(-12.0, 36.0, 24.0, 63.5)
TOL = 0.015

def load(folder, name):
    with open(f"{folder}/{name}.geojson", encoding="utf-8") as f:
        return json.load(f)["features"]

def polys(g):
    if isinstance(g, Polygon): return [g]
    if isinstance(g, MultiPolygon): return list(g.geoms)
    if hasattr(g, "geoms"): return [p for x in g.geoms for p in polys(x)]
    return []

def lines(g):
    if isinstance(g, LineString): return [g]
    if isinstance(g, MultiLineString): return list(g.geoms)
    if hasattr(g, "geoms"): return [l for x in g.geoms for l in lines(x)]
    return []

def fmt(pts): return " ".join(f"{x:.2f} {y:.2f}" for x, y in pts)

def triangles(p):
    rings = [list(p.exterior.coords)[:-1]] + [list(r.coords)[:-1] for r in p.interiors]
    verts = np.array([pt for r in rings for pt in r], dtype=np.float64)
    ends = np.cumsum([len(r) for r in rings]).astype(np.uint32)
    if len(verts) < 3: return []
    idx = earcut.triangulate_float64(verts, ends)
    return [tuple(verts[i]) for i in idx]

def main(folder, out):
    rows = []
    def area_polys(name, tag, outline):
        for f in load(folder, name):
            g = shape(f["geometry"]).intersection(BBOX)
            for p in polys(g):
                p = p.simplify(TOL, preserve_topology=True)
                if p.is_empty or p.area < 0.004: continue
                tri = triangles(p)
                if tri: rows.append(tag + " " + fmt(tri))
                if outline: rows.append("C " + fmt(list(p.exterior.coords)))
    area_polys("ne_50m_land", "F", True)
    area_polys("ne_50m_lakes", "W", False)
    for name, tag, keep in (("ne_50m_admin_0_boundary_lines_land", "B", lambda p: True),
                            ("ne_50m_rivers_lake_centerlines", "R", lambda p: (p.get("scalerank") or 9) <= 7)):
        for f in load(folder, name):
            if not keep(f["properties"]): continue
            for l in lines(shape(f["geometry"]).intersection(BBOX)):
                l = l.simplify(TOL)
                if len(l.coords) >= 2: rows.append(tag + " " + fmt(list(l.coords)))
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        f.write("# Natural Earth 1:50m (public domain), clipped to north-west Europe; built by tools/map/prep_map.py\n")
        f.write("\n".join(rows) + "\n")
    print(out, len(rows), "rows")

if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
