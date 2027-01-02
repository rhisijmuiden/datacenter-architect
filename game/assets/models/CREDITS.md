# 3D model credits

All third-party models in this folder are public domain (CC0 1.0). Credit is not required, but given gladly.

| Folder | Models | Author | Licence | Source |
|---|---|---|---|---|
| `made/` | Trees (oak, lime, maple, birch, poplar, beech, horse chestnut, alder, ornamental cherry, weeping and pollard willow, spruce, fir, Scots pine, larch), shrubs, grass tufts, flowers, all datacenter equipment (generator, transformer, switchgear, UPS, batteries, PDU, tanks, chiller, dry cooler, cooling tower, CRAH, core router, spine, ODF, battery container), street furniture, fences, the articulated lorry with its trailers and loads, staff cars (hatchback, saloon, estate, SUV, electric fastback and crossover) and a panel van with their wheels, excavator, mobile crane, pallets, gatehouse, barrier, gates, intercom, solar panels, wind turbine, rooftop units, outdoor seating (street bench, park bench, picnic table, terrace set), street furniture (waste bin, Corten planter, flagpole, smoking shelter, wayfinding totem), facade windows, warehouse fittings (pallet racks, workbench, pallet jack, shredder), city bikes and an e-bike, a bike shed with e-bike charging and an EV charging post, overhead hall cabling (fibre trays with waterfalls, FiberRunner, power cable ladders, busbar trunking A/B with tap-off boxes, trapeze hangers, and the routes out of the hall: junction pieces, ladder rises, busbar end-feed units, fire-stop wall sleeves and risers, with end caps on trays, busbars and ladders), control-room furniture (NOC video wall, security video wall with desk and PTZ console, SOC analyst desk), HD leaf-card versions of the trees and shrubs (`*_hd.glb`, leaf atlas `assets/textures/foliage/leaf_atlas.png` drawn by `tools/textures/foliage_atlas.py`), the grid station (kiosk, brick station, switch house, line gantry), fiber handhole covers and duct marker posts, detailed cooling (CRAH, air-cooled chiller, dry cooler, cooling tower, chilled-water pipe sleepers/bands/valves/wall sleeves, cold-corridor roof panels and sliding doors, coolant distribution unit (CDU) with pump doors and primary/secondary pipe stubs), lobby fittings (reception counter, logo wall, speed gates with glass flaps, check-in kiosk, guard podium), the customer rack cabinet (frame, split side panels, 19-inch rails, finger cable managers, A/B 0U PDUs, door handles) with the cords behind servers and the patch cords of top-of-rack switches, detailed power rooms (cast-resin transformer in its enclosure, main switchboard with ACB/MCCBs/mimic, modular UPS, open VRLA battery rack and lithium-ion battery cabinet with low-poly far versions, power cable ladders and busduct, rubber mats, signs, CO2 extinguisher, eyewash station, EPO button, single-line diagram), building-site gear (tube-and-fitting scaffold with debris netting, temporary mesh fence with banners, welfare cabins with a stair, portable toilet, site store, skip, rebar, pipes, formwork, cable drum, lighting tower, flat-top tower crane) hosting gear (burn-in rack with status LEDs per shelf, DDoS scrubber appliance, hosting wall with screens and the brand, gong in its wooden frame with a hanging disc), backbone gear (DWDM / DCI cabinet with transponder line cards, mux/demux shelves, optical amplifiers and violet wavelength LEDs; orange cable route marker post with a sign board), disaster and resilience gear (wadi rain garden with boulders, reeds and an overflow grate, sandbag run, trailer dewatering pump with hoses, fire engine with blue light bars, gas-suppression cylinder bank, VESDA smoke detector, lightning air terminal, assembly point sign), visitor and audit gear (touring coach, exhibit stand with a screen, the auditor's red finding flag, certification plaque with gold stars), waste heat and hardware lifecycle gear (plate heat exchanger skid with pumps and a canopy, Venlo greenhouse block with tomato rows, district heating station with chimney and buffer tank, swimming pool hall, ESD refurbish bench with a drive-wipe dock, yellow e-waste roll-off container with its scrap heap, hook-lift lorry with its arm and container, pallet of old servers, crate of tomatoes), close-up detail sets for the cooling, power and network equipment (`*_detail.glb`: screws, gaskets, printed technical labels, gauges, refrigerant lines, transceivers with pull tabs, cable tags), office furniture and indoor equipment (sit-stand and walnut desks with laptops, monitor arms, lamps and desk clutter, task, meeting and canteen chairs, meeting and canteen tables, bookcase, sofa, ficus, palm and sansevieria, coffee corner, kitchen unit with microwave, vending machine, security terminal, crash cart, dome camera, glass lodge, lab bench), and loading-dock gear (dock leveller, foam door seals, rubber bumpers, loading light, bay signal, bollard, wheel chock, forklift, crated racks and boxes) | Made for this game with `tools/models/blender/` | CC0 1.0 (same as the game's own art) | this repository |
| `city/` | City Kit (Commercial) 2.1: office blocks and towers | [Kenney](https://kenney.nl) | CC0 1.0 | opengameart.org/content/city-kit-commercial |
| `suburb/` | City Kit (Suburban) 2.0: houses | [Kenney](https://kenney.nl) | CC0 1.0 | opengameart.org/content/city-kit-suburban |
| `industry/` | City Kit (Industrial) 2.0: sheds | [Kenney](https://kenney.nl) | CC0 1.0 | opengameart.org/content/city-kit-industrial |
| `../textures/ground/` | Photo textures: leafy grass, asphalt 02, square concrete pavers, herringbone pavement, red brick pavers, raked dirt, gravel floor, concrete floor 02, red brick, corrugated iron 02, concrete wall 008 | [Poly Haven](https://polyhaven.com) | CC0 1.0 | polyhaven.com (2k JPG, prepared with `tools/textures/prep_ground.py` at 2048 px) |
| `people/` | Ultimate Modular Men and Ultimate Modular Women: Worker, Suit, Casual, Casual 2, Casual Hoodie, Farmer, Formal, Swat and Soldier (security uniforms, no weapons; rigged, with Idle, Walk, Run, Interact and Wave animations), plus the heads only of Adventurer and Beach (men) and Adventurer and SciFi (women) as extra faces and hair styles (`*_Head.glb`) | [Quaternius](https://quaternius.com) | [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) | quaternius.com; copied from the CC0 mirror in github.com/LuanDucate/Ducz.CharacterCreator |
| `people/anims_male.glb`, `people/anims_female.glb` | Movement clips: sitting, typing, talking, coffee, rack work, lifting, carrying, pushing, cable reel, cycling | Own work (`tools/models/blender/people_anims.py`), made on the skeleton of the Quaternius people above | Skeleton CC0 1.0 | made for this game |
| `../map/europe.txt` | Coastlines, lakes, rivers and country borders of north-west Europe for the region map | [Natural Earth](https://www.naturalearthdata.com) 1:50m | Public domain | github.com/nvkelso/natural-earth-vector (prepared with `tools/map/prep_map.py`) |

## How the files were prepared

`tools/models/prep.mjs` (gltf-transform) keeps only the animations the game uses, removes the pistol that the
Suit outfit carries, and prunes unused data. `tools/models/smooth.py` replaces the flat-shaded normals with smooth
ones, so the low-poly figures read as rounded people instead of facets:

```
node tools/models/prep.mjs Male/Worker.glb /tmp/p.glb
python3 tools/models/smooth.py /tmp/p.glb game/assets/models/people/Male_Worker.glb
```

Extra heads keep only the head mesh and the skeleton (`tools/models/prep_head.mjs`):

```
node tools/models/prep_head.mjs Male/Beach.glb /tmp/h.glb
python3 tools/models/smooth.py /tmp/h.glb game/assets/models/people/Male_Beach_Head.glb
```

Colours of clothes, skin and hair are set in the game (`World/People.cs`), not in the files; fabric, hi-vis bands, belts, prints, skin and beards are shaders in `World/PeopleLook.cs`, and caps, lanyards, radios, glasses, headsets and tool pouches are small meshes added there too.

The game's own models are built by Python scripts that run in Blender 4.2+ (or with the `bpy` module from PyPI):

```
python3 tools/models/blender/plants.py game/assets/models/made   # trees, shrubs, grass, flowers
python3 tools/models/blender/infra.py game/assets/models/made    # equipment, street furniture, fences
python3 tools/models/blender/vehicles.py game/assets/models/made # lorry, trailers, loads, excavator, crane, pallet
python3 tools/models/blender/cars.py game/assets/models/made     # staff cars, EVs, panel van, car/van/lorry wheels
python3 tools/models/blender/site.py game/assets/models/made     # gatehouse, barrier, gates, solar, wind, rooftop unit
python3 tools/models/blender/buildings.py game/assets/models/made # facade windows, warehouse fittings
python3 tools/models/blender/racks.py game/assets/models/made     # customer rack cabinet, door handle, server and switch cords
python3 tools/models/blender/commute.py game/assets/models/made  # bikes, e-bike, EV charger
python3 tools/models/blender/outdoor.py game/assets/models/made  # benches, picnic/terrace sets, bike rack + shed, bollard, gatehouse, intercom, barrier, waste bin, planter, flagpole, smoking shelter, wayfinding sign
python3 tools/models/blender/environment.py game/assets/models/made # grid station, line gantry, fiber handhole, duct marker
python3 tools/textures/foliage_atlas.py                         # leaf atlas for the HD trees (run before plants.py)
python3 tools/models/blender/cabling.py game/assets/models/made  # hall cabling: trays, ladders, busbars, hangers (near + far) and the route_* pieces
python3 tools/models/blender/control.py game/assets/models/made  # NOC wall, security wall, SOC desk (screens drawn by World/Screens.cs)
python3 tools/models/blender/office.py game/assets/models/made   # printer, mobile whiteboard, armchair, locker bank
python3 tools/models/blender/furniture.py game/assets/models/made # desks and what stands on them, chairs, tables, bookcase, sofa, plants, pantry, vending, terminal, crash cart, dome camera, glass lodge, lab bench
python3 tools/models/blender/hosting.py game/assets/models/made  # burn-in rack, DDoS scrubber, hosting wall, gong + disc
python3 tools/models/blender/backbone.py game/assets/models/made  # DWDM cabinet for the MMR, cable route marker post
python3 tools/models/blender/disasters.py game/assets/models/made  # wadi, sandbags, flood pump, fire engine, gas bank, VESDA, lightning rod, assembly sign
python3 tools/models/blender/tours.py game/assets/models/made      # coach, info stand, finding flag, tier plaque and star
python3 tools/models/blender/lifecycle.py game/assets/models/made  # heat exchanger, greenhouse, heat station, pool hall, refurbish bench, e-waste container + fill, hook-lift lorry + arm, server pallet, tomato crate
python3 tools/models/blender/cooling.py game/assets/models/made  # CRAH, chiller, dry cooler, cooling tower, chilled-water pipe pieces, cold-corridor roof/doors, CDU
python3 tools/models/blender/details.py game/assets/models/made  # close-up detail sets (*_detail) of the cooling, power and network equipment
python3 tools/models/blender/power.py game/assets/models/made    # transformer, switchgear, UPS, batteries (+ _far), power ladders, busduct, mats, wall furniture
python3 tools/models/blender/construction.py game/assets/models/made # building site (scaffold, fence, cabins, stores, tower crane) and loading dock (leveller, seals, forklift, crates)
python3 tools/models/blender/preview.py out.png a.glb b.glb      # contact sheet (Cycles, CPU)
```

The ground and wall photo textures are prepared with `tools/textures/prep_ground.py`: it keeps the detail but takes
out most of the photo's own colour, so the game can tint them with its palette and the seasons.
Inside the game, `--gallery made/a.glb,made/b.glb` with `--screenshot` shows models in a row on an empty plot.

