---
title: Rooms
kicker: Build
lead: Inside a finished building you draw your own rooms. Every room type has a job, and most of them need certain equipment inside before they do it.
description: Every room in Datacenter Architect, what it does, what goes inside and what it needs.
---

## How rooms work

You make a room the way you would in a real building: **walls first, then the floor paint that gives the space its job.**

1. **Walls.** Pick **Inner wall** or **Glass wall** under **Rooms** and drag along the grid lines inside a finished building. Builders put them up. Close a space with walls and a door. Drag from corner to corner for a box: all its missing sides go up at once. As soon as your walls close a room, its **door goes in by itself** on the corridor side (a double door in a datacenter or warehouse); place a door yourself on that room and the automatic one moves there. A wall that stops up to two metres short of another wall or the facade is joined to it by itself, pointing at the top of a wall picks that wall, and while the wall tool is out **amber posts** mark loose wall ends, so a gap is easy to spot.
2. **Paint.** Pick a room type and paint the floor tiles. The tiles you paint are the room: where it touches a room of another type and a piece of wall is missing, that wall goes up by itself, so paint never runs into the room next door. A closed room without a door gets one. Paint over another room to change its type. Prefer the old way? Tick **room with walls** and drag a whole rectangular room with its walls in one go.
3. **Doors.** Put a **door** in a wall (Buildings › Doors); near a wall the door slides onto the nearest spot where it fits. People and racks only get in through a door. Every door except the mantrap is wide enough for racks; a **roll-up door** is for the loading dock and the warehouse. Click a door to swap it on the spot, for example for a badge door.
4. **Furnish** the room (Interior, Power, Cooling, Network). Equipment that belongs in a specific room can only stand there: a UPS only in a UPS room, a core router only in the meet-me room.
5. Click the room for the **inspector**: what it does, what it holds and a **checklist** of what it still needs.
6. The **bulldozer** asks what to remove: everything, the room type only, walls, doors or the interior. Everything that would go **glows red** before you let go, with a count above the drag. **Remove room type** wipes the paint but leaves walls, doors and equipment standing.
7. Not sure what a room is for? The **?** button at the bottom of the left rail opens the in-game **help**: every room with what it does, when you need it and what has to go inside, plus pages on redundancy, power, cooling and network. The tooltip of each room in the build bar and the **More in the help** button in the inspector lead there too.

{% include shot.html src="rooms-paint" caption="Rooms by walls and paint: a datacenter split by a solid wall and a glass wall into a data hall, a UPS room and a meet-me room. A battery room is being painted into a corner of the UPS room." %}

Rooms connect through **corridors**. Keep a corridor running from the loading dock to every hall and technical room, so fitters can wheel equipment in.

## Datacenter rooms

### Data hall
**What it does:** holds the racks you rent out. This is where the money is made.<br>
**Put inside:** racks in rows, **CRAH units** for cooling, **PDUs** (or a busbar upgrade) for power, **edge switches** for the network. Optional: crash carts, camera domes.<br>
**Needs:** a double door, a free aisle in front of and behind every rack, power from the chain, enough cooling, and a network path.<br>
**In the inspector:** the **data hall card** (see below), containment upgrade (hot/cold aisles, cold corridor), busbar and **Save as blueprint**. The zone (full racks, colocation per U, cages, private hall or own cloud) and the customer types a hall takes are set under **Company › Contracts**.

{% include shot.html src="hall" caption="A data hall with rows of racks under orange fiber trays, CRAH units along the wall and the loading dock next door. The inspector on the right shows a rack that is live, running, online and for sale." %}

#### Hall names, codes and the hall card

Every data hall gets a fixed code (**DH-01**, **DH-02**, ...) on the floor and on a sign by the door, and you can give it a name and a colour band. A hall rented whole to one customer shows their logo on the wall.

Click a hall for the **data hall card**. **Capacity** puts the need of all racks in the hall against what the hall gets: power per A and B side, network ports and cooling, each with its redundancy level. **Upgrades** lists what would help most, sorted by priority, with a button that starts the upgrade or puts the right tool in your hand.

{% include shot.html src="hall-card" caption="The data hall card: power per side, network ports and cooling against the racks' needs, with the redundancy of each system." %}

#### Blueprints: design a hall once, copy it

Happy with a hall? Click it and choose **Save as blueprint**. A blueprint keeps the floor, the walls (glass too), the doors, every rack with its direction, PDUs with their A/B side, switches, CRAH units, containment and the busbar. Blueprints live in your profile, so they work in every game.

The **Data halls** tray starts with your blueprints. With one in hand a see-through copy shows where the hall goes, what it costs and what is inside; <kbd>R</kbd> turns it, <kbd>M</kbd> mirrors it. One click puts the whole hall on the build list (one step for <kbd>Ctrl</kbd>+<kbd>Z</kbd>), and your staff build it.

{% include shot.html src="blueprint-placed" caption="A blueprint being placed: a see-through copy of a finished hall, with its racks, price and size, turned to fit the new building." %}

### Meet-me room (MMR)
**What it does:** the network heart of the building. Carriers, the internet exchange and peers connect here; customers order cross-connects to them.<br>
**Put inside:** **ODFs** (patch frames, 48 ports each), **core routers** (32 ports, 400 Gbit/s) and a **distribution switch**.<br>
**Needs:** a cable entry outside with a main duct to this building. Tip: a badge door, because certificates and security-minded customers look at it.

### Transformer room
**What it does:** steps down medium voltage from the grid. Needed once you upgrade the grid connection beyond the compact 2 MVA station.<br>
**Put inside:** **transformers** (2.5 MVA each).

### Switchgear room
**What it does:** main distribution. The switchgear has the **ATS** that switches to the generators when the grid fails. No switchgear = generators cannot take over.<br>
**Put inside:** **switchgear** (4 MW each).

### UPS room
**What it does:** bridges a power cut until the generators run.<br>
**Put inside:** **UPS** units (500 kW each) and optionally **battery cabinets**.

### Battery room
**What it does:** room for the UPS batteries.<br>
**Put inside:** **battery cabinets** (40 kWh each). Batteries can also stand in the UPS room.

### Loading dock
**What it does:** trucks deliver racks, equipment and customer servers here.<br>
**Needs:** an outer wall with a **roll-up door** next to the asphalt. Every roll-up door gets its own numbered loading bay; more doors means more trucks at once. Cannot go in a basement.

### Storage
**What it does:** stock of spare parts, servers and pallets.<br>
**Put inside:** pallet racks, workbenches, pallet jacks, a shredder.

### Corridor
**What it does:** connects rooms. People, trolleys and racks move through corridors. Camera domes can hang here.

## Office rooms

| Room | What it does | Put inside | Needed when |
|---|---|---|---|
| Director's office | The CEO's own office; a second one is the shared directors' room | Desk and chair (a plant is nice) | One for the CEO, then one with a desk for each other board member |
| Office | Workplaces for sales, support and helpdesk | A desk per person | When you hire sales people and support staff |
| Meeting room | Meetings | Meeting table, chairs | From 6 people in the company |
| Staff canteen | Staff happiness | Coffee machine, vending machine, microwave, tables | From 10 people; a canteen worker makes it better |
| Customer lounge | Visiting customers wait and work here | Sofas, terminals, vending machine, coffee | From 25 people; customers like it |
| Lobby | Receives customers and visitors at a main entrance; they check in before walking to their rack | A main entrance (outer door) on the ground floor; dragged on open floor it gets its own walls and a door into the building, then furnishes itself with counter, logo wall, speed gates, guard podium, check-in kiosk and seating | One per entrance; works in the office and the datacenter building. Speed gates add access security, the logo wall and kiosk add reputation |
| Security room | Guards watch the site | Security video wall, glass lodge | For guards (or a guard booth at the gate) and a higher security level |
| NOC | Network operations centre: watches power, cooling and network 24/7 | NOC video wall, desks | For NOC operators; more traffic over the IX and peering, cheaper burst |
| SOC | Security operations centre against cyber attacks | SOC desks | For SOC analysts and the 24/7 SOC |
| R&D lab | Research | Lab benches, one researcher per bench | For the research tree |
| Support floor | The hosting company's support team: answers up to 25% more tickets | Two desks and a hosting wall; furnishes itself with rows of desks, the wall and a gong | For your own hosting company. The gong is struck on a big contract and every 1,000 customers |
| Burn-in room | New hosting servers run 48 hours on test before they go to a customer | A burn-in rack (12 servers per 48 h); furnishes itself with rows of racks and a workbench | For your own hosting company: catches the ~3% of servers that are dead on arrival. Burn-in racks also work in a warehouse |
| Refurbish room | Old servers from customer refreshes are tested, wiped and passed on | Refurbish benches (8 servers a day each); furnishes itself with benches, pallet racks and a shredder | When customers replace their servers. The policy (resell, donate to schools, recycle, own hosting) is under Infrastructure › Server lifecycle; without the room a contractor takes everything for a fee |
| Warehouse store | Servers for your own hosting company, spare parts | Pallet racks (24 servers each), workbenches, pallet jacks, shredder | In a warehouse building |

**Office zones lay themselves out.** Drag an office room of any size next to a corridor (or open floor): the walls go up, the room puts its own door on the corridor side (a badge door for the NOC, SOC, security room and lab, double doors for the canteen and lounge) and furnishes itself for its size. A 6 x 6 team office holds one island of four desks, 11 x 11 sixteen; a big canteen gets tables for 36. Big zones (60 m² or 12 m long) also get a fire door. The inspector shows how many desks or seats the zone holds. Switch a team office to the Tech style and it becomes a helpdesk with rows of desks; after resizing a painted zone, or with **Lay out again**, it is furnished anew. Team offices, the shared directors' room, meeting rooms, the NOC and the lab show their corridor side as a glass front, and the zones add the small things an office needs: a printer, a mobile whiteboard, armchairs in the lounge and lockers in the security room. Painting a zone into a space you already closed in with walls just gives it the type. A zone painted open on the floor in an older game shows **Build walls and door** in its inspector.

{% include shot.html src="office" caption="Office rooms furnish themselves in a style. The inspector shows what the office still needs, for example a meeting room once you have six people." %}

> **Which rooms do I need first?** Data hall, loading dock, switchgear room, UPS room, meet-me room and a corridor in the datacenter, plus a director's office and an office for sales. Everything else comes when the game asks for it: the Overview shows advice when a room is missing.
{: .tip}

## Doors

| Door | Width | Use |
|---|---|---|
| Single | 1 | Offices, staff |
| Double | 2 | Halls; racks fit through |
| Fire | 1 | Between hall and UPS or battery room |
| Badge | 1 | Halls, MMR, customer areas; counts for the security level |
| Badge double | 2 | Secure halls that racks still have to fit through |
| Roll-up | 3 | Loading dock and warehouse; racks and trucks |
| Mantrap | 1 | Entrance to the secure area, after research |

Doors are closed and open by themselves when someone walks up to them. When you walk around in first person, a badge door stays shut until you hold up your pass with <kbd>E</kbd>: the reader beeps and its light turns from red to green.
