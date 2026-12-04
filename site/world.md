---
title: World and progress
kicker: Run
lead: Day and night, seasons and weather, a walk through your own halls, a photo mode, and a record of everything you achieved.
description: Day and night, weather, first-person walking, photo mode, statistics, scenarios, achievements and awards in Datacenter Architect.
---

## Day, night and seasons

The sun follows the clock and the time of year: long days and a high sun in June, short and low in December. At night office windows glow, lamp posts and facade lights switch on and trucks drive with their headlights on. Spring brings blossom, summer deep green, autumn orange leaves and winter bare trees and sometimes snow that stays a few days.

{% include shot.html src="night" caption="Evening on the campus: lit windows, lamp posts and facade lights." %}

## Weather

Sun, clouds, rain, thunderstorms with lightning, snow and fog, changing every half day. Every savegame has its own fixed weather, so loading a game gives the same weather again. Next to the clock you see the weather, temperature and season; the tooltip is the forecast.

With **weather plays along** switched on at the start of a game, the weather also counts: cold days give free cooling, a heatwave takes 20% off your heat rejection, storms cause power cuts more often, snow and fog slow trucks down and clouds dim your solar panels. Off, it is just for looks.

The **sun** and **cloud** buttons top right switch day/night and weather on or off at any time (also under Options › Graphics). Off means a sunny summer afternoon.

{% include shot.html src="snow" nl=true caption="A clear winter day in December: a low sun, long shadows, bare trees and frost on the grass." %}

{% include shot.html src="rain-night" caption="A rainy night: wet paving, street lamps along the road and lit office windows." %}

{% include shot.html src="snow-hd" caption="Snow on the roofs, the paving and the trees." %}

## Walk around

Press <kbd>F</kbd> (or the walker button top right) to walk through your datacenter yourself. <kbd>W</kbd><kbd>A</kbd><kbd>S</kbd><kbd>D</kbd> walk, <kbd>Shift</kbd> runs, the mouse looks around, <kbd>Page Up</kbd>/<kbd>Page Down</kbd> take the stairs or a lift and <kbd>Esc</kbd> or <kbd>F</kbd> brings you back. Doors open as you walk up to them. Doors with a badge reader (data halls, MMR, mantraps) stay shut until you press <kbd>E</kbd> to hold your badge to the reader: it beeps, turns green and the door opens. Your badge always works. You cannot walk through walls, fences or racks, and the servers get louder as you come closer. Coming in from daylight, your eyes need a moment to adjust to the hall (Options › Graphics › Eye adaptation).

### Look inside a rack

Walk up to a rack and press <kbd>E</kbd>: its perforated front door swings open (racks in a locked cage beep your badge first). Point the crosshair at a server and a small card shows what it is: the unit, the model and server generation, the customer, power on the A and B feed, air in and out, its ports and the hall switch they go to, and its status. Every number comes from the simulation. A failed disk blinks amber: press <kbd>R</kbd> to report it and an engineer comes for the repair; a worn disk with a warning can be swapped before it fails. <kbd>T</kbd> switches on a **thermal camera**: cold aisles show blue, hot aisles red, and a rack that runs too hot stands out. Press <kbd>E</kbd> again or walk away to close the rack.

{% include shot.html src="rack-card" caption="An open rack in first person: the crosshair on a server shows its card." %}

{% include shot.html src="thermal" caption="The thermal camera: blue cold aisle, red hot aisle." %}

{% include shot.html src="walk-hall" caption="Walking through a data hall in first person on Ultra graphics: lit ceilings, cable trays, the raised floor and rows of racks." %}

{% include shot.html src="badge" caption="First person at a badge door: hold up your pass with E, the reader turns green and the door opens." %}

{% include shot.html src="walk-outside" caption="Walking outside in first person, past the data hall entrance." %}

## Photo mode and timelapse

- **Photo mode** (<kbd>F9</kbd> or the camera button): the interface disappears and the clock stops. Choose the time of day for the photo, one of seven filters, depth of field, and a **cinematic camera** that floats slowly around the campus. <kbd>F12</kbd> or <kbd>Enter</kbd> saves a photo to Pictures/Datacenter Architect.
- **Timelapse**: every 7 game days at noon a camera high above takes a picture of the whole campus. Play them back as a film under Progress › Timelapse.

{% include shot.html src="photo" caption="Photo mode: no interface, just your campus and the photo bar." %}

## Progress

Everything you achieve is tracked under **Progress** (<kbd>F8</kbd>):

- **Statistics**: money, income and costs, contract value, power use, PUE, uptime, racks, customers, traffic, reputation, ESG and staff, in charts over 30 days, a year or everything.
- **Scenarios with medals**: pick one at New game. *Quick start* (racks in use within a year), *Rescue a bankrupt datacenter*, *10 MW in 5 years*, *Green giant* (ESG) and *Every watt counts* (PUE). Bronze, silver and gold; gold wins the scenario at once, and you keep playing after.
- **Weekly challenge**: every week a new challenge with the same start for everybody (the week number is the seed: same weather, customers, events and rivals). Four kinds take turns: *Storm season* (three storms take the grid down; racks that stay up count), *Lowest PUE on a budget*, *City plot: build up* (a plot you cannot extend, as many MW as you can) and *Two cities, one bank* (geo contracts within 18 months). Start it at New game or from Progress › Weekly challenge. Your best value counts, not the last one, and goes in the week's ranking with five AI players who play the same start. Earlier weeks stay in the list with your medal and place. The game is offline, so your results stay on your computer; an online ranking comes later with Steam.
- **Achievements**: close to forty, from racks and megawatts to N+1, PUE, certificates, uptime streaks and the fun ones (photographer, tourist). They are kept in a profile over all your savegames.
- **Datacenter of the year**: on New Year's Day a jury picks the best datacenter of the past year on reputation, uptime, PUE, ESG, growth and size, against your rivals. A top-three place puts a gold, silver or bronze statuette on the desk in the director's office.

{% include shot.html src="progress" caption="Progress › Statistics: two years of figures in charts." %}

{% include shot.html src="weekly" nl=true caption="Progress › Weekly challenge: this week's rules, the medals and the ranking with the AI players." %}

{% include shot.html src="award" caption="The trophy desk in the director's office with the statuettes you won." %}

## Your own brand

Under **Company › Brand** you rename the company and design a logo: six shapes, a main colour, a colour for letters and border, and up to three letters. The logo appears on facade signs, on the sides of the equipment trucks, on the vests of your own technicians and on every rack door. Contractors keep their own colours, so you can see who works for you.
