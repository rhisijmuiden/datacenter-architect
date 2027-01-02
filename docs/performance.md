# Performance

The game has to stay smooth with very large data halls (thousands of racks). This note records how the
3D world and the simulation are kept cheap, and how to measure it.

## Benchmark

```
godot --path game -- --bench 10000 [--bench-seconds 8] [--bench-out result.json]
```

Builds one hall with N live racks (rows of 60, hot and cold aisles), starts the game at normal speed with the roof
off and reports, as JSON:

- `place_rack_ms`: placing one more rack and rebuilding the 3D world, as the player feels it
- `full_touch_ms`: a change that also rebuilds walls, paving and fences
- per view (`overview`, `closeup`): frame times (p50, p95), FPS, and the simulation and world update time per frame

Run it on a real PC for real frame rates. In the cloud the GPU is emulated in software (lavapipe), so only the
relative numbers and the CPU-side timings mean anything there.

## How the world stays cheap

- **Racks are instanced per chunk.** `World/RackRenderer.cs` cuts the halls into chunks of 16 × 16 cells. Each chunk
  is one MultiMesh for rack bodies, one for fronts, one for racks still on their way and one for all servers.
  A chunk only rebuilds when one of its racks changes (a signature of id, position, rotation and status).
- **Servers are one quad each.** `World/ServerFill.cs` picks a fixed mix of 1U to 7U units per rack from its id.
  Every unit is a single instanced quad; its bays, vents, ports and LEDs are drawn by one shader, and the LEDs blink
  on the GPU from `TIME` and per-instance data. No script touches an LED per frame.
- **Level of detail:** each chunk draws the detailed cabinet model (frame, rails, cable managers, PDUs, about 4k
  triangles) up to `RackRenderer.CabinetRange` and a plain box beyond; server fronts up to `ServerRange`, server backs
  and door handles up to the cabinet range, and the cords behind each server up to `CordRange` (all three per Detail
  level, `RackRenderer.SetDetail`). The switch is a visibility range, so it costs no script time per frame. Chunks are
  frustum-culled by the engine.
- **Lookups are O(1).** `GameState.ObjectAt` uses a cell index that is rebuilt when the state changes, and is
  extended in place when an object is added, so placing a row of racks does not get slower as the hall grows.
- **Placing a rack does not rebuild the layout.** Only gates, lifts and roof plant change walls, roofs or fences
  (`GameState.ShapesLayout`), so other objects touch the state without a layout rebuild.
- **Walkers never search for places they cannot reach.** `Nav` labels the connected areas of each floor once per
  layout change (`Nav.Connected`). A walk to one cell (`Simulation.GoTo`) first checks that label and then searches
  with A* aimed at the cell; the search buffers are reused instead of allocated per search. Before this, staff that
  picked a spot boxed in between racks flooded the whole site again and again: at 10 000 racks the simulation took
  9.8 ms per frame on average with spikes of 350 ms; now 0.8 ms (headless, debug build).
- **Daily staff check** works out the advised team size once per role instead of once per employee.
- **The HUD checklist** only rebuilds its labels when a goal changes, and the ambient sound hands its samples to
  the engine in one buffer per frame instead of one call per sample.

## Measurements (cloud, software GPU, debug build, 640 × 360)

| Racks | Place one rack, before → after | Frame (overview), before → after |
|---|---|---|
| 1 000 | 115 ms → 6 ms | 222 ms → 207 ms |
| 5 000 | 915 ms → 19 ms | 334 ms → 278 ms |
| 10 000 | 3 240 ms → 43 ms | 442 ms → 314 ms |

"After" also draws about twenty servers per rack (around 200 000 server fronts at 10 000 racks), which "before"
did not have. Simulation per frame at 10 000 racks: about 3 ms on average (debug build; release builds are faster).

## Rebuild pass (2026-12-03)

The HD rounds made placing a rack in a 10 000-rack hall slow again (about 200 ms, headless, debug build). Measured with
`--bench 10000` and fixed:

- **Pathfinding grid** (`Nav.Rebuild`): looked up the building under every cell of every floor id (ten of them) with a
  search through the buildings. It now marks the buildings on a grid once and skips floors no finished building has.
- **Grass mask** (`WorldView.GrassMask`): wrote the mask texel by texel through the engine and searched buildings and
  objects per texel. It now fills a byte array from a grid of blocked cells and hands it over in one call.
- **Paving** (`WorldView.Surfaces`): searched the buildings for every cell once per surface type. One pass now works
  out the surface and "open grass" per cell; surface types that are not on the plot are skipped.
- **Overhead cabling** (`WorldView.DrawCabling`): every rack placement recreated every tray, ladder and busbar chunk.
  Chunks now live under their own node with a hash of their segments, and only changed chunks are replaced.
- **MultiMesh filling** (`Assets.Fill`): instance transforms, colours and custom data go to the engine in one buffer
  instead of one call per instance (used by `Assets.Many`, `WorldView.Multi/MultiMat`, room lights, `ServerFill`).
- **Overlays** (`Overlay.Sync`): the power overlay took about 34 ms and rebuilt twice a second. It now rebuilds at once
  when something is built or removed and otherwise every 3 s. The bench reports `overlay_rebuild_ms` per overlay.

| 10 000 racks, headless debug | before | after |
|---|---|---|
| Place one rack | 200 ms | 70-80 ms |
| Full touch (walls, paving, fences) | 476 ms | 160-220 ms |
| Power overlay rebuild | 34 ms, twice a second | 34 ms, on change or every 3 s |

## Optimisation round (2026-12-08)

`--bench` now also prints where the time goes: `Prof.Go("name")` scopes (`game/scripts/Prof.cs`, only on while
benchmarking) are reported per section as `[ms per frame, calls per frame, max ms]` in `place_sections`,
`touch_sections`, `state_sections` and `<view>_sections`. `state_touch_ms` measures a change that does not touch
the layout (a deal signed, a device delivered), which happens far more often than building.

- **Device nodes are kept** (`WorldView.RebuildObjects`): plain devices keep their node while kind, place, turn,
  floor, status, level and plan tint stay the same (`ObjNodeSig`); a new game, floor, roof/detail switch drops them all
  (`DropKeptNodesIfViewChanged`). Animated or special objects (gates, generators, speed gates, gong, ...) are still
  rebuilt.
- **Hall decor is skipped** when nothing it draws changed (`HallDecorSig`, persistent `_decorRoot`).
- **Pathfinding grid** (`Nav.Rebuild`): a full rebuild only when `LayoutRevision` changes; device changes only update
  the cells they block.
- **Object cell index** (`GameState.ObjectAt`): a flat array per floor instead of a dictionary.
- **Cached work**: site goals (layout part on `LayoutRevision`, rest once per game hour), outage list per analysis,
  hosting rack roles once per frame, night lights list every 2 s, grass mask only when blocked cells change,
  HUD counts in one pass, area sound counts racks around the camera only.
- **Overlay dots** go to the engine in one buffer per frame; cable runs and overlay instances use `Assets.Fill`.
- Dead code removed (unused helpers in Catalog, Commute, Disasters, HallReport, Hosting, Walls, Smoke, Lifecycle).

| 10 000 racks, headless debug | before | after |
|---|---|---|
| Place one rack | 85-91 ms | 37-40 ms |
| State change without building (deal, delivery) | 75-80 ms | 9-11 ms |
| World CPU per frame, close-up | 5.2 ms | 0.8 ms |
| Full layout touch (walls, paving) | 155-200 ms | unchanged |

Still open: draw calls (~3 800 at 10 000 racks), `Infra.Analyze` (3-6 ms every 0.05 game h), `RebuildLayout`
(80-115 ms per layout change) and the power overlay rebuild (25-55 ms).

## Optimisation round 2 (2026-12-08): draw calls, layout rebuild, power overlay

- **Layout parts kept by signature** (`WorldView.Kept`): paving (`SurfacesSig`), fences and the plot meadow are only
  rebuilt when what they draw changed; walls of a new building no longer redraw the whole site's paving.
  `SmoothSurface` only visits the cells of its own surface type plus neighbours and builds one flat mesh.
- **Device batching** (`World/WorldView.Batches.cs`): kept device nodes are merged per 32 m chunk into one MultiMesh
  per (mesh, material, shadow). Animated, transparent, scripted or per-position shader parts stay separate; meshes
  with a mix are split per surface.
- **Rack doors and ghost racks** are drawn in 64 m blocks instead of per 16 m chunk.
- **Power overlay**: the 3 s refresh keeps line/plate instances when their buffers are unchanged, rack rows are
  memoised and dots are written straight to the instance buffer (no GPU readback).
- New bench fields: `paint_road_ms`, `overlay_sections`, `power_refresh`, `<view>_draw_calls_no_shadow`,
  `<view>_census`, `<view>_shadow_census`.

| 10 000 racks, headless debug | before | after |
|---|---|---|
| Full layout touch (walls, paving) | 152-165 ms | 88-113 ms |
| Paint a road | 197 ms | 129 ms |
| Draw calls, overview | 2 484 | 1 634 |
| Draw calls, close-up (incl. shadows) | 3 766 | 3 526 (601 without shadows) |
| Power overlay, first build | 67-80 ms | 53-61 ms |
| Power overlay, 3 s refresh | full rebuild | 7 ms |
| Place one rack | 36-38 ms | 38 ms |

Still open: shadow passes in the close-up (about 2 900 draw calls, mostly world MultiMeshes in four cascades),
`Infra.Analyze` (3-5 ms), the meadow (~30 ms) and surface lines (~15 ms) when paving changes.

## Godot 4.7 and the shadow round (2026-12-12)

The game moved from Godot 4.5.1 / .NET 8 to **Godot 4.7.2 / .NET 10** (the sister game Logistics Architect already runs on
it). Besides the engine's own renderer and C# speed-ups, this round went after the close-up view, where about three
quarters of the draw calls were sun shadow passes (every caster is drawn once per cascade, four cascades):

- **Sun shadow atlas** 4096 on shadow quality Medium and High (8192 only on Ultra); the project default is 4096 too.
- **Racks cast their shadow through one plain box** per rack (`RackRenderer`, a `ShadowsOnly` MultiMesh per chunk); the
  detailed cabinet with its several surfaces no longer casts.
- **Overhead cabling casts no sun shadow** (`WorldView.DrawCabling`): it hangs under the roof.
- **Shadow proxies** (`Assets.ShadowProxy` / `ProxyShadow`): a model with several material surfaces casts through a
  single-surface copy of itself (positions and normals only) in a `ShadowsOnly` twin. Used by `Assets.Many` and the
  device batches (`WorldView.BatchKept`); surfaces with alpha, discard or vertex animation keep their own shadow, except
  the plain far trees, whose shadow may stand still while the crown sways. LED and screen surfaces that stay on a
  device node no longer cast.
- **Weather in one pass** (`WeatherCoat.Fold`): paving, roofs and weathered model materials are drawn by a generated
  shader that copies the engine's triplanar maths and adds the rain/snow/frost coat, instead of an overlay
  `NextPass` that drew every wet surface twice. Materials it cannot copy keep the overlay. Code that changes a folded
  source material afterwards must call `WeatherCoat.Sync` (the seasons do for the roofs).
- The bench prints `<view>_shadow_meshes`: shadow casters grouped by mesh name.

| 2 000 racks, cloud (lavapipe), debug | Godot 4.5.1 before | Godot 4.7.2 after |
|---|---|---|
| Close-up draw calls (with shadows) | 2 681 | 1 373 (-49 %) |
| of which sun shadow passes | 2 006 | 698 (-65 %) |
| Overview draw calls (with shadows) | 1 633 | 1 557 |
| Draw calls without shadows (both views) | 651 / 675 | 651 / 675 |

Measured with the branch code built against Godot 4.5.1 (same engine as the baseline), because Godot 4.7.2 crashes
on the cloud's lavapipe driver during the bench, also with the unchanged code before this round (an engine/driver
issue, see CLAUDE.md). Draw calls are exact; CPU timings on the shared cloud machine scatter by 2-3x between runs,
also in sections this round did not touch, so they are not compared here. Frame times need a real GPU (pc-reinder).

Real GPU (pc-reinder, RTX 3060, 1920x1080, 10 000 racks, `--bench 10000 --bench-seconds 8`): the installed Godot 4.5.1
release build ran 182 fps in the overview and 59 fps close up; this branch on Godot 4.7.2 (debug, run from the
editor binary) ran 220 fps (p95 6.4 ms) and 130 fps (p95 8.1 ms). No crash on the real driver.

## Close-up detail of the equipment (2027-01-01)

The small parts of the cooling, power and network equipment (`*_detail.glb`) have a visibility range of 7 to 20 m and
cast no shadow. Real GPU (pc-reinder, RTX 3060, 1920x1080, `--bench 10000 --bench-seconds 5`, two runs each, before and
after in turn):

| | before | after |
|---|---|---|
| overview fps | 110 / 125 | 116 / 125 |
| overview frame p95 | 14.1 / 12.0 ms | 13.4 / 12.3 ms |
| overview draw calls | 1634 | 1634 |
| close-up fps | 81 / 82 | 83 / 82 |
| close-up frame p95 | 17.5 / 17.7 ms | 17.6 / 17.6 ms |

The differences are within the spread between two runs of the same version. The bench cameras do not stand next to a
machine, so this measures big halls and not a close-up of one unit.

## Own furniture and lighter models at a distance (2027-01-02)

Godot makes lighter versions (LODs) of every model on import, but `Assets.Merge` threw them away for most of our own
models, because Blender exports a joined model around its first part. `Assets.Moved` now bakes that offset in and keeps
them; the device batches and the shadow proxies carry them too. Software GPU, 640 x 360, `--bench 2000 --plain-servers`:

| | before | after |
|---|---|---|
| overview triangles | 2 337 393 | 1 047 563 (-55 %) |
| close-up triangles | 11 277 678 | 3 631 404 (-68 %) |
| overview draw calls | 1 424 | 1 428 |
| close-up draw calls | 1 238 | 1 243 |

Triangles and draw calls are exact; frame times were not compared (no real GPU in this run). The benchmark hall has no
offices, so the furniture itself is in the office numbers below (`--zones-demo`, 1600 x 900, medium preset).


| Office building with every zone | before | after |
|---|---|---|
| triangles | 7 562 732 | 7 114 346 (-6 %) |
| draw calls | 3 261 | 3 203 (-2 %) |
