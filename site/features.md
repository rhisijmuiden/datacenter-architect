---
title: Everything in the game
kicker: Start
lead: A tour of everything you can do in Datacenter Architect, from the first plot of grass to a campus with thousands of racks. Every feature links to the page that explains it.
description: The full feature list of Datacenter Architect, with screenshots.
---

{% include shot.html src="hero-ultra" wide=true caption="A datacenter campus at the end of a summer day on Ultra graphics: chillers and vapour plumes on the roof, generators, the office and the car park." %}

## Design the whole site

- Buy an **empty plot** or a **city plot**, and buy the land next door when you need more room.
- Draw **asphalt, parking bays, footpaths, bike paths** and **curved roads**; roads from 6 m wide get a centre line, kerbs and gullies, and traffic keeps right. Street lamps line the public road.
- A **fence** (mesh, weld mesh or palisade) with a **sliding gate**, **barrier**, **intercom** and **guard booth**, **EV chargers**, **bike sheds**, benches, picnic tables, planters, flagpoles, a smoking shelter and a site sign.
- **Trucks and cars drive like the real thing**: they keep their lane, take bends in smooth arcs, back an articulated trailer onto the loading dock and switch on their lights at night.
- A **forklift** at every loading bay unloads the crated racks and equipment; a red/green bay signal shows when a truck is docking.
- **Plan mode** (<kbd>B</kbd>): draw for free, see the total and build it all at once. **Undo and redo** for every build action.

<div class="shots">
{% include shot.html src="site" caption="A working starter campus." %}
{% include shot.html src="trucks" caption="Articulated trucks and the panel van on the car park." %}
{% include shot.html src="forklift" caption="The forklift unloads a rack at the loading dock." %}
{% include shot.html src="gate" caption="Barrier, guard booth, access pillar and bike rack at the way in." %}
</div>

More: [Site and buildings]({{ '/buildings/' | relative_url }}).

## Buildings and rooms

- **Datacenters, offices and warehouses** in brick, cladding or concrete, with parapets, downpipes, canopies over the entrances and windows that show the room behind them.
- **A real building site**: a site fence with your banners, cabins, toilets, a skip, scaffolding round the facades, a tower crane on big sites and a lighting tower at night.
- **Floors, stairs, passenger and freight lifts**, a **basement** for the power plant, and **add a floor** to a finished building.
- **Rooms by walls and paint**: put up walls and glass walls, then paint the floor with a room type. Data hall, meet-me room, UPS and battery rooms, NOC, SOC, R&D lab, offices, canteen, customer lounge, lobby and more.
- **Office zones** that lay themselves out: drag a room of any size and it puts its own door on the corridor and fills itself with desk islands, meeting tables, printers, whiteboards, lockers, canteen tables or lab benches to fit. Team offices, meeting rooms, the NOC and the lab get a **glass front**.
- **The lobby** furnishes itself: reception counter, logo wall, speed gates, a guard podium and check-in kiosks. Visitors check in before they go further.
- **Doors** open as people walk up; badge doors, double badge doors, fire doors, roll-up doors and mantraps.
- **In-game help** (**?**) for every room: what it does, when you need it and what goes inside, and the build bar frames what a room still needs.

<div class="shots">
{% include shot.html src="building-site" caption="A building site with fence banners, stacked cabins and toilets." %}
{% include shot.html src="scaffold" caption="An extra floor going up inside scaffolding." %}
{% include shot.html src="office-zones" caption="Office zones that lay themselves out." %}
{% include shot.html src="glass-office" caption="Glass fronts on the directors' room and the team offices." %}
{% include shot.html src="lobby" caption="A lobby with counter, logo wall and speed gates." %}
{% include shot.html src="rooms-paint" caption="A building split into rooms with a wall and a glass wall." %}
</div>

More: [Rooms]({{ '/rooms/' | relative_url }}).

## Data halls full of racks

- **Smart drag**: one wide drag fills a hall with pairs of rows, cold aisles between the fronts and hot aisles between the pairs.
- Racks arrive by truck, are wheeled in by fitters and connected by engineers who unroll amber power and orange fiber cables.
- **Detailed racks**: perforated doors (now and then one stands open), server fronts and backs, patch cords, blinking port LEDs, printed row labels, overhead fiber trays, cable ladders and busbars.
- Every hall gets a **code** (DH-01), a name, a colour band and the **logo** of the customer who rents it.
- The **data hall card** puts power, network and cooling against what the racks need, with redundancy per system and the best upgrades first.
- **Blueprints**: save a hall you like and place copies in any game, turned (<kbd>R</kbd>) and mirrored (<kbd>M</kbd>).
- **Building management**: every hall in one table, level them all up in one go.
- **Server generations**: customers replace their servers every 4 to 6 years, and each generation uses more power per rack (and has its own LED colour). No room in the hall? After 90 days the customer moves to a rival. Old servers go through a **refurbish room** (resell, donate to schools, recycle or reuse in your hosting) and a yellow **e-waste container**, with a monthly e-waste report.
- **Racks offline?** A warning names the hall and the cause, and a **Fix** button takes you straight to the solution.

<div class="shots">
{% include shot.html src="hd-racks" caption="A cold aisle between rows of racks, with fiber trays above." %}
{% include shot.html src="rack-open" caption="An open rack: servers, switches and patch cords." %}
{% include shot.html src="hall-card" caption="The data hall card." %}
{% include shot.html src="blueprint-placed" caption="Placing a copy of a hall from a blueprint." %}
{% include shot.html src="bms" caption="Building management." %}
{% include shot.html src="outage" caption="Racks offline, with the fix one click away." %}
</div>

More: [Racks online]({{ '/racks/' | relative_url }}).

## Power, cooling and network

- **Power**: grid connections from 2 to 50 MVA (with lead times and a grid queue), transformers, switchgear with ATS, UPS with batteries, PDUs of 75, 150 and 300 kW or a busbar, **A/B feeds**, generators **N+1** with diesel tanks. The **power tree** shows every link from switchboard to rack and the route to **N+1 and 2N**.
- **Power rooms you can walk into**: cast-resin transformers behind mesh, switchboards with a mimic diagram, modular UPS units with touch screens, battery racks or lithium-ion cabinets, cable ladders, rubber mats, warning signs and the hum of the mains.
- **Generators** are 20 ft containers. They test-run every Monday morning and start in earnest when the grid fails: a red alarm, black smoke on a cold start, then clean exhaust. Diesel tanks and battery containers stand in the yard.
- **Own energy**: solar fields, wind turbines and batteries, an hourly energy balance, a battery policy and the **green datacenter label**.
- **Cooling**: CRAH units in the halls, chillers, cooling towers and dry coolers outside or on the roof with insulated pipes to the building, hot/cold aisles and a glass **cold corridor** for a lower **PUE**. The weather counts. A **heat exchanger** sells waste heat to the neighbour next to the plot (greenhouses, district heating or a pool), paid per MWh and most in winter.
- **Network**: your own **cable entries** and **main ducts**, carriers, an **internet exchange**, **peering** with rivals, core routers, distribution switches and edge switches per hall, all in the **network tree**. The meet-me room has a yellow fiber runner over the frames.
- Overlays for power (<kbd>P</kbd>), cooling (<kbd>H</kbd>) and network (<kbd>N</kbd>) with moving dots.

<div class="shots">
{% include shot.html src="ups-room" caption="A UPS room with modular UPS units and cable ladders." %}
{% include shot.html src="switch-room" caption="The main switchboard in the switch room." %}
{% include shot.html src="battery-room" caption="A battery room with open battery racks." %}
{% include shot.html src="gensets" caption="Grid failure: the generators start with a puff of black smoke." %}
{% include shot.html src="yard" caption="A diesel tank and a battery container in the yard." %}
{% include shot.html src="power-tree" caption="The power tree with a PDU selected." %}
{% include shot.html src="cooling-yard" caption="Dry coolers in the cooling yard." %}
{% include shot.html src="cooling-pipes" caption="Supply and return pipes from the cooling tower to the building." %}
{% include shot.html src="cold-corridor" caption="A cold corridor with glass roof panels." %}
{% include shot.html src="mmr" caption="The meet-me room with the fiber runner over the frames." %}
{% include shot.html src="energy" caption="Own energy: solar, wind and the battery per hour." %}
{% include shot.html src="nettree" caption="The network tree." %}
</div>

More: [Power]({{ '/power/' | relative_url }}), [Cooling]({{ '/cooling/' | relative_url }}), [Network]({{ '/network/' | relative_url }}).

## Run a company

- Hire a **CEO** and a board of directors; managers, sales reps and **office teams** fill the offices by themselves.
- **Customers** of many types (banks, government, AI companies, streaming, green cloud, ...) with their own requirements. Sign requests, **tenders** and big contracts, and pick the halls they go in.
- **Money**: rent, power and network costs, salaries, loans, and an **IPO** later on.
- **Reputation, security and certificates** (ISO 27001, Tier III, **Tier IV**, PCI DSS, government seal, green label), with an **inspector who walks the site** with your compliance officer and leaves red flags at what he finds (Show and Fix per finding), **tours** for school classes, journalists, VIP customers and carriers through a **viewing gallery** with glass onto the hall, and a **research tree** with a lab.
- **Growth**: AI rivals, news, acquisitions, **own campuses in real cities that you build yourself (up to 8, switch with tabs or Ctrl+1..8, the others keep running in the background)**, a **region map** with plots for sale that each have their own grid capacity, queue, carriers nearby and distance to the exchange, a **fiber backbone** between your campuses (rent a wavelength, lease dark fiber with DWDM or dig your own trench; distance is latency) with **geo contracts** on top (geo-backup, active-passive DR under 10 ms, active-active under 3 ms, an edge pack), **disasters you see happen** (lightning, floods, hall fires) with lightning rods, flood barriers, wadis and gas suppression, failover to the partner campus and a quarterly **DR test** with incident reports, **managed sites in other countries** and your own **hosting company** with its own menu: dashboards for revenue, bandwidth (95th percentile), customers and churn, a server heatmap and support tickets, plus policies (oversubscription, support level, abuse, stock, peaks, backup, marketing), a customer ladder and rival hosters, an own hosting hall with rack kinds, burn-in room, DDoS scrubber and a support floor with a gong, hosting locations from a template, and reviews on Hostkeurder, a status page with post-mortems and events like a customer going viral or the intern and the DNS, and a **GPU/AI cloud** with 40 to 100 kW GPU racks, liquid cooling with CDUs, GPU-hours on demand and AI start-ups that want 512 GPUs for yesterday.
- Control rooms come alive: the **NOC**, **SOC** and **security room** have video walls with live dashboards, maps and camera feeds.

<div class="shots">
{% include shot.html src="customers" caption="Incoming customer requests." %}
{% include shot.html src="noc" caption="The NOC video wall." %}
</div>

More: [Company and customers]({{ '/company/' | relative_url }}), [Security, research, growth]({{ '/growth/' | relative_url }}).

## A living site, without micromanagement

- Managers **hire, roster and train** by themselves; you set **policies** and **service plans**.
- Equipment **wears, breaks and gets repaired** while you watch; city power cuts, heat waves, cable cuts and other events keep you on your toes.
- **Everyone dresses for the job**: builders and fitters in hi-vis and helmets outdoors, guards in uniform, the board in suits, office teams with a lanyard, NOC staff with a headset, canteen staff in whites and visitors with a visitor pass.
- Staff commute by car or bike, park, work at their desks, fetch coffee, chat with colleagues, sit in meetings and lunch in the canteen.
- **Notifications** are coloured by how serious they are, fold together and fly the camera to the place they are about.

<div class="shots">
{% include shot.html src="people-crews" caption="Site crews: builders, fitters and technicians." %}
{% include shot.html src="people-office" caption="Office people and security." %}
{% include shot.html src="office-life" caption="An office full of people on a weekday." %}
{% include shot.html src="staff-site" caption="A broken CRAH unit with a technician on the way." %}
</div>

More: [Staff and incidents]({{ '/staff/' | relative_url }}).

## A world to look at

- **Day and night, four seasons and weather**: rain with puddles and splashes, snow on roofs and paving, hoar frost, morning mist, fog, storms and lightning. Deciduous trees lose their leaves in winter and show their bare branches.
- **Nights** with stars, the Milky Way and a moon with phases; offices glow warm, street lamps and wall lights cast cones of light, cars drive with their headlights on and cranes carry red aviation lights.
- **HD graphics** up to **Ultra**: 2K photo textures, FSR 2 upscaling, volumetric haze, reflections, weathered facades, blade grass, trees with real leaves, drifting clouds and vapour plumes over the cooling towers.
- **Walk around in first person** (<kbd>F</kbd>) through your halls, power rooms and offices; hold your badge to the reader (<kbd>E</kbd>) to open secure doors. The servers get louder as you come closer.
- **Look inside a rack** (<kbd>E</kbd>): point at a server for its card (customer, generation, power A/B, air in and out, ports and switch), report a blinking failed disk (<kbd>R</kbd>), and a **thermal camera** (<kbd>T</kbd>) with blue cold aisles and red hot aisles.
- **Photo mode** (<kbd>F9</kbd>), an automatic **timelapse** of your campus, generative music and ambient sound.
- Your own **company logo** on the facade, the trucks, the staff, the site banners and the rack doors.

<div class="shots">
{% include shot.html src="rain-night" caption="A rainy night: wet paving, street lamps and lit windows." %}
{% include shot.html src="snow-hd" caption="Snow on the roofs, the paving and the trees." %}
{% include shot.html src="winter-trees" caption="Bare winter branches over the yard." %}
{% include shot.html src="offices-glow" caption="Offices glowing warm in the evening." %}
{% include shot.html src="facade-evening" caption="Lit windows and glass facades at dusk." %}
{% include shot.html src="cars-night" caption="Cars with their lights on at night." %}
{% include shot.html src="walk-hall" caption="First person in a data hall." %}
{% include shot.html src="walk-outside" caption="First person outside, by the data hall entrance." %}
</div>

More: [World and progress]({{ '/world/' | relative_url }}).

## Progress and play styles

- A **career** with goals, a **tutorial** coach, **scenarios** with medals, a **weekly challenge** with the same start for everybody and a ranking with AI players, and **creative mode** with unlimited money and instant build.
- **Statistics** over the years, **achievements** across all your saves and the yearly **Datacenter of the year** award with statuettes on your desk.
- **Windows 11, macOS and Linux**, English and Dutch, local saves with three rotating autosaves, and updates from the in-game Info screen with a stable and a test channel.

<div class="shots">
{% include shot.html src="progress" caption="Two years of statistics." %}
{% include shot.html src="award" caption="Statuettes on the trophy desk." %}
</div>

More: [Install, updates, saves]({{ '/game/' | relative_url }}).
