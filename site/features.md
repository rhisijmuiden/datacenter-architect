---
title: Everything in the game
kicker: Start
lead: A tour of everything you can do in Datacenter Architect, from the first plot of grass to a campus with thousands of racks. Every feature links to the page that explains it.
description: The full feature list of Datacenter Architect, with screenshots.
---

{% include shot.html src="hero-ultra" wide=true caption="A datacenter campus at the end of a summer day on Ultra graphics: chillers and vapour plumes on the roof, generators, the office and the car park." %}

## Design the whole site

- Buy an **empty plot** or a **city plot**, and buy the land next door when you need more room.
- Draw **asphalt, parking bays, footpaths, bike paths** and **curved roads**; roads from 6 m wide get a centre line and traffic keeps right.
- A **fence** with a **sliding gate**, **barrier**, **intercom** and **guard booth**, **EV chargers**, **bike sheds**, benches, lamp posts and trees.
- **Trucks and cars drive like the real thing**: they keep their lane, take bends in smooth arcs and back an articulated trailer onto the loading dock.
- **Plan mode** (<kbd>B</kbd>): draw for free, see the total and build it all at once. **Undo and redo** for every build action.

<div class="shots">
{% include shot.html src="site" caption="A working starter campus." %}
{% include shot.html src="trucks-dock" caption="A truck reversing onto the loading dock." %}
</div>

More: [Site and buildings]({{ '/buildings/' | relative_url }}).

## Buildings and rooms

- **Datacenters, offices and warehouses** in brick, cladding or concrete, built by builders, cranes and trucks you can follow.
- **Floors, stairs, passenger and freight lifts**, a **basement** for the power plant, and **add a floor** to a finished building.
- **Rooms by walls and paint**: put up walls and glass walls, then paint the floor with a room type. Data hall, meet-me room, UPS and battery rooms, NOC, SOC, R&D lab, offices, canteen, customer lounge and more.
- **Office zones** that lay themselves out: drag a room of any size and it puts its own door on the corridor and fills itself with desk islands, meeting tables, canteen tables, video walls or lab benches to fit.
- **Doors** open as people walk up; badge doors, double badge doors, fire doors, roll-up doors and mantraps.
- **In-game help** (**?**) for every room: what it does, when you need it and what goes inside.

<div class="shots">
{% include shot.html src="rooms-paint" caption="A building split into rooms with a wall and a glass wall." %}
{% include shot.html src="help" caption="The in-game help page for the data hall." %}
</div>

More: [Rooms]({{ '/rooms/' | relative_url }}).

## Data halls full of racks

- **Smart drag**: one wide drag fills a hall with pairs of rows, cold aisles between the fronts and hot aisles between the pairs.
- Racks arrive by truck, are wheeled in by fitters and connected by engineers who unroll amber power and orange fiber cables.
- Every hall gets a **code** (DH-01), a name, a colour band and the **logo** of the customer who rents it.
- The **data hall card** puts power, network and cooling against what the racks need, with redundancy per system and the best upgrades first.
- **Blueprints**: save a hall you like and place copies in any game, turned (<kbd>R</kbd>) and mirrored (<kbd>M</kbd>).
- **Building management**: every hall in one table, level them all up in one go.
- **Server generations**: customers replace their servers every 4 to 6 years, and each generation uses more power per rack (and has its own LED colour). No room in the hall? After 90 days the customer moves to a rival. Old servers go through a **refurbish room** (resell, donate to schools, recycle or reuse in your hosting) and a yellow **e-waste container**, with a monthly e-waste report.
- **Racks offline?** A warning names the hall and the cause, and a **Fix** button takes you straight to the solution.

<div class="shots">
{% include shot.html src="hall-card" caption="The data hall card." %}
{% include shot.html src="blueprint-placed" caption="Placing a copy of a hall from a blueprint." %}
{% include shot.html src="bms" caption="Building management." %}
{% include shot.html src="outage" caption="Racks offline, with the fix one click away." %}
</div>

More: [Racks online]({{ '/racks/' | relative_url }}).

## Power, cooling and network

- **Power**: grid connections from 2 to 50 MVA (with lead times and a grid queue), transformers, switchgear with ATS, UPS with batteries, PDUs of 75, 150 and 300 kW or a busbar, **A/B feeds**, generators **N+1** with diesel tanks. The **power tree** shows every link from switchboard to rack and the route to **N+1 and 2N**.
- **Own energy**: solar fields, wind turbines and batteries, an hourly energy balance, a battery policy and the **green datacenter label**.
- **Cooling**: CRAH units in the halls, chillers, cooling towers and dry coolers outside or on the roof, hot/cold aisles and a cold corridor for a lower **PUE**. The weather counts. A **heat exchanger** sells waste heat to the neighbour next to the plot (greenhouses, district heating or a pool), paid per MWh and most in winter.
- **Network**: your own **cable entries** and **main ducts**, carriers, an **internet exchange**, **peering** with rivals, core routers, distribution switches and edge switches per hall, all in the **network tree**.
- Overlays for power (<kbd>P</kbd>), cooling (<kbd>H</kbd>) and network (<kbd>N</kbd>) with moving dots.

<div class="shots">
{% include shot.html src="power-tree" caption="The power tree with a PDU selected." %}
{% include shot.html src="energy" caption="Own energy: solar, wind and the battery per hour." %}
{% include shot.html src="nettree" caption="The network tree." %}
{% include shot.html src="duct" caption="Drawing a main duct from a cable entry." %}
</div>

More: [Power]({{ '/power/' | relative_url }}), [Cooling]({{ '/cooling/' | relative_url }}), [Network]({{ '/network/' | relative_url }}).

## Run a company

- Hire a **CEO** and a board of directors; managers, sales reps and **office teams** fill the offices by themselves.
- **Customers** of many types (banks, government, AI companies, streaming, green cloud, ...) with their own requirements. Sign requests, **tenders** and big contracts, and pick the halls they go in.
- **Money**: rent, power and network costs, salaries, loans, and an **IPO** later on.
- **Reputation, security and certificates** (ISO 27001, Tier III, **Tier IV**, PCI DSS, government seal, green label), with an **inspector who walks the site** with your compliance officer and leaves red flags at what he finds (Show and Fix per finding), **tours** for school classes, journalists, VIP customers and carriers through a **viewing gallery** with glass onto the hall, and a **research tree** with a lab.
- **Growth**: AI rivals, news, acquisitions, **own campuses in real cities that you build yourself (up to 8, switch with tabs or Ctrl+1..8, the others keep running in the background)**, a **region map** with plots for sale that each have their own grid capacity, queue, carriers nearby and distance to the exchange, a **fiber backbone** between your campuses (rent a wavelength, lease dark fiber with DWDM or dig your own trench; distance is latency) with **geo contracts** on top (geo-backup, active-passive DR under 10 ms, active-active under 3 ms, an edge pack), **disasters you see happen** (lightning, floods, hall fires) with lightning rods, flood barriers, wadis and gas suppression, failover to the partner campus and a quarterly **DR test** with incident reports, **managed sites in other countries** and your own **hosting company** with its own menu: dashboards for revenue, bandwidth (95th percentile), customers and churn, a server heatmap and support tickets, plus policies (oversubscription, support level, abuse, stock, peaks, backup, marketing), a customer ladder and rival hosters, an own hosting hall with rack kinds, burn-in room, DDoS scrubber and a support floor with a gong, hosting locations from a template, and reviews on Hostkeurder, a status page with post-mortems and events like a customer going viral or the intern and the DNS, and a **GPU/AI cloud** with 40 to 100 kW GPU racks, liquid cooling with CDUs, GPU-hours on demand and AI start-ups that want 512 GPUs for yesterday.

<div class="shots">
{% include shot.html src="customers" caption="Incoming customer requests." %}
{% include shot.html src="office-life" caption="An office full of people on a weekday." %}
</div>

More: [Company and customers]({{ '/company/' | relative_url }}), [Security, research, growth]({{ '/growth/' | relative_url }}).

## A living site, without micromanagement

- Managers **hire, roster and train** by themselves; you set **policies** and **service plans**.
- Equipment **wears, breaks and gets repaired** while you watch; city power cuts, heat waves, cable cuts and other events keep you on your toes.
- Staff commute by car or bike, park, work at their desks, fetch coffee and lunch in the canteen.
- **Notifications** are coloured by how serious they are, fold together and fly the camera to the place they are about.

<div class="shots">
{% include shot.html src="staff-site" caption="A broken CRAH unit with a technician on the way." %}
{% include shot.html src="toasts" caption="Grouped, clickable notifications." %}
</div>

More: [Staff and incidents]({{ '/staff/' | relative_url }}).

## A world to look at

- **Day and night, four seasons and weather**: rain, snow, fog, storms and lightning.
- **HD graphics** up to **Ultra**: 2K photo textures, FSR 2 upscaling, volumetric haze, reflections, weathered facades and vapour plumes over the cooling towers.
- **Walk around in first person** (<kbd>F</kbd>) through your halls and offices; hold your badge to the reader (<kbd>E</kbd>) to open secure doors. The servers get louder as you come closer.
- **Look inside a rack** (<kbd>E</kbd>): point at a server for its card (customer, generation, power A/B, air in and out, ports and switch), report a blinking failed disk (<kbd>R</kbd>), and a **thermal camera** (<kbd>T</kbd>) with blue cold aisles and red hot aisles.
- **Photo mode** (<kbd>F9</kbd>), an automatic **timelapse** of your campus, generative music and ambient sound.
- Your own **company logo** on the facade, the trucks, the staff and the rack doors.

<div class="shots">
{% include shot.html src="walk-hall" caption="First person in a data hall." %}
{% include shot.html src="snow" caption="A clear winter day with frost on the grass." %}
{% include shot.html src="badge" caption="A badge reader in first person." %}
{% include shot.html src="night" caption="The campus at night." %}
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
