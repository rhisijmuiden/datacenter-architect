---
title: Network and fiber
kicker: Systems
color: fiber
lead: Customers pay for racks that are online. Bring fiber onto your site, sign carriers, and build the path from your cable entry to every rack row.
description: Network and fiber in Datacenter Architect, carriers, the internet exchange, peering, cable entries, main ducts, core routers and edge switches.
---

## The path to the internet

<ul class="chain fiber">
<li><b>Cable entry</b>on the edge of your plot</li>
<li><b>Main duct</b>you draw it to the building</li>
<li><b>ODF</b>patch frame in the MMR</li>
<li><b>Core router</b>in the MMR</li>
<li><b>Distribution switch</b>in the MMR</li>
<li><b>Edge switch</b>in every hall</li>
<li><b>Rack</b>online</li>
</ul>

A rack is **online** when it has a port on an **edge switch** in its own hall, that switch has an uplink on a **distribution switch** (or straight on a **core router**), and the core reaches a carrier, the internet exchange or a peer through the ODFs in the meet-me room. Racks that run but are offline earn no rent.

| Equipment | Where | Ports | Capacity |
|---|---|---|---|
| Cable entry | Within 2 m of the plot edge | Carriers connect here | € 25,000 |
| Main duct | From the entry to the MMR building | 4, 7 or 12 subducts | € 90, € 130 or € 180 per metre |
| ODF (patch frame) | Meet-me room | 48 | Every carrier and cross-connect takes a port |
| Core router | Meet-me room | 32 | 400 Gbit/s |
| Distribution switch | Meet-me room | 64 | 2 × 400G; gives every hall switch an uplink |
| Edge switch 24 / 48 | Data hall | 24 / 48 racks | 2 × 100G / 4 × 100G |
| Spine 400 | Data hall | 96 racks | 8 × 400G, for big halls |

{% include shot.html src="duct" caption="Network overlay (N) with the duct tool: two cable entries with their main ducts to the meet-me room, and a third 7-way duct being drawn from the west border. The ghost shows length, price, handholes and whether it reaches the MMR building." %}

## Cable entries and the main duct

There are no street pits to hook onto: you bring fiber onto the site yourself.

1. Place a **cable entry** (Network in the build bar) on the border of your plot, within 2 m of the edge. Carriers connect there.
2. Draw the **main duct** from the entry to the building with the meet-me room, like a road: straight runs with 90° corners (<kbd>R</kbd> puts the corner on the other side). A **handhole** appears at both ends and at every corner, with orange marker posts along the route.
3. Pick a size: **4-way**, **7-way** or **12-way**. Every carrier, IX port and dark fiber takes one subduct along the whole route, so the narrowest duct decides how many fit. Click a duct to upgrade it; you only pay the difference per metre.

Ducts that touch form one network, so one collector duct along the road with a single trunk to the building works fine. A duct cannot run through a building and you cannot build on top of one.

**Two separate routes**: two cable entries in use whose ducts share nothing count as **N+1**. If a digger cuts one cable, the other keeps you online, as long as it has free subducts.

## The network tree

**Infrastructure › Network tree** shows the whole path as a tree: incoming fiber pairs per carrier, IX and peer, the core routers with their ports, the distribution switches and, per hall, the edge switches with their used ports and uplink. Click a line for details, a port map and a tip.

- **Hall switches** (Edge 24, Edge 48, Spine 400) stand in a data hall and only serve that hall. One port is one rack.
- **A/B**: with two or more switches in a hall, a rack gets an A and a B port on different switches while there are ports left. All racks A/B is **2N**; a single switch is a single point of failure.
- The **distribution switch** takes one core port and gives every hall switch an uplink. Without a free distribution port a hall switch hangs straight on a core port; when those run out too, its racks stay offline.

{% include shot.html src="nettree" caption="Infrastructure › Network tree: carriers and the IX coming in, the core routers, the distribution switch and the edge switches per hall with their ports and A/B redundancy." %}

## Carriers, the IX and peering

Under **Infrastructure › Network** (<kbd>F4</kbd>) you sign contracts. A port takes 20 days to deliver (an upgrade 10).

| Carrier | Price per Mbit | Character |
|---|---|---|
| Lowlands Transit | € 0.32 | Tier 1 |
| Kanaal Net | € 0.29 | Regional |
| NordFiber | € 0.26 | Budget |
| Eurolink | € 0.38 | Premium |
| Polder-IX | port only | Internet exchange |

- You order a **port** (1G, 10G, 100G or 400G) with a **commit**: you pay the port and the commit every month. From a 10G commit you get 15% off, from 100G 30%.
- **Burst**: traffic above the commit is billed at the 95th percentile, at 1.5 × the price (1.2 × with a NOC). The busiest 5% of hours do not count.
- The **internet exchange** costs only the port and takes about a quarter of your traffic for free, until the port is full.
- **Peering**: with AI rivals switched on, rival datacenters ask to peer over dark fiber. Some rent a rack in your MMR and pay you, bigger ones ask a monthly fee. A peer takes 7 to 10% of your traffic.

Traffic goes to the IX and peers first and the rest over transit. Each online rack does about 0.25 Gbit/s, quiet in the morning and busiest around 20:00. If traffic does not fit, customers pay less rent for the part they lose.

{% include shot.html src="network-panel" caption="Infrastructure › Network: carriers, ports and commits, the IX, peering requests and warnings for single points of failure." %}

{% include shot.html src="mmr" caption="The meet-me room: frames full of patch cords under the yellow fiber runner." %}

## Network redundancy

The network screen shows N, N+1 or 2N per link and warns about **single points of failure**:

- only **one carrier** – sign a second one (customers often ask for two or more carriers);
- only **one route** – a second cable entry with its own duct that shares nothing with the first;
- only **one meet-me room** – a second MMR on the other side of the building;
- only **one core router** – add a second;
- a **hall with one switch** – add a second edge switch, so every rack gets an A and a B port.

## Cross-connects and the NOC

- **Cross-connects**: the more networks in your MMR, the more customers order a cross-connect from their rack to a carrier. An engineer patches it at an ODF (a free port is needed). Each one brings € 250 once and € 60 a month.
- **NOC**: a NOC room with a **video wall** watches the network. More traffic goes over the IX and peering, burst gets cheaper and you get a warning when transit is over 85% at peak time. With the 24/7 NOC service plan every fault is seen right away.

## Network checklist

1. A cable entry on the plot edge and a main duct to the building, a meet-me room with ODFs, a core router and a distribution switch.
2. Edge switches in every hall (one port per rack, two switches for A/B).
3. Two carriers on two routes, plus the IX.
4. Commit a bit above your average traffic; burst handles the peaks.
5. Upgrade ports before the NOC warns you at 85%.
