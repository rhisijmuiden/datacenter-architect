---
title: Wereld en voortgang
kicker: Runnen
lead: Dag en nacht, seizoenen en weer, zelf door je zalen lopen, een fotomodus, en een overzicht van alles wat je bereikt hebt.
description: Dag en nacht, weer, rondlopen, fotomodus, statistieken, scenario's, prestaties en prijzen in Datacenter Architect.
---

## Dag, nacht en seizoenen

De zon volgt de klok en de tijd van het jaar: lange dagen en een hoge zon in juni, kort en laag in december. 's Nachts gloeien de ramen van kantoren, gaan lantaarnpalen en gevellampen aan en rijden vrachtwagens met hun koplampen aan. De lente brengt bloesem, de zomer diep groen, de herfst oranje bladeren en de winter kale bomen en soms sneeuw die een paar dagen blijft liggen.

{% include shot.html src="night" caption="Avond op de campus: verlichte ramen, lantaarnpalen en gevellampen." %}

## Weer

Zon, bewolking, regen, onweer met bliksem, sneeuw en mist, wisselend per halve dag. Elke savegame heeft zijn eigen vaste weer, dus een spel laden geeft weer hetzelfde weer. Naast de klok zie je het weer, de temperatuur en het seizoen; de tooltip is het weerbericht.

Met **weer speelt mee** aan bij het begin van een spel telt het weer ook mee: koude dagen geven free cooling, een hittegolf haalt 20% van je warmteafvoer af, storm geeft vaker stroomuitval, sneeuw en mist vertragen vrachtwagens en wolken dimmen je zonnepanelen. Uit is het alleen voor de sfeer.

De knoppen met de **zon** en de **wolk** rechtsboven zetten dag/nacht en weer op elk moment aan of uit (ook onder Opties › Graphics). Uit betekent een zonnige zomermiddag.

{% include shot.html src="snow" nl=true caption="Een heldere winterdag in december: een lage zon, lange schaduwen, kale bomen en rijp op het gras." %}

{% include shot.html src="rain-night" caption="Een regenachtige nacht: natte bestrating, straatlantaarns langs de weg en verlichte kantoorramen." %}

{% include shot.html src="snow-hd" caption="Sneeuw op de daken, de bestrating en de bomen." %}

## Zelf rondlopen

Druk op <kbd>F</kbd> (of de wandelaarknop rechtsboven) om zelf door je datacenter te lopen. <kbd>W</kbd><kbd>A</kbd><kbd>S</kbd><kbd>D</kbd> lopen, <kbd>Shift</kbd> rent, de muis kijkt rond, <kbd>Page Up</kbd>/<kbd>Page Down</kbd> nemen de trap of een lift en <kbd>Esc</kbd> of <kbd>F</kbd> brengt je terug. Deuren gaan open als je erop afloopt. Deuren met een badgelezer (datahallen, MMR, sluisdeuren) blijven dicht tot je op <kbd>E</kbd> drukt om je pasje bij de lezer te houden: hij piept, het lampje wordt groen en de deur gaat open. Je pasje werkt altijd. Door muren, hekken of racks loop je niet, en de servers klinken harder naarmate je dichterbij komt. Kom je uit het daglicht, dan moeten je ogen even wennen aan de hal (Opties › Graphics › Oogaanpassing).

### In een rack kijken

Loop naar een rack en druk op <kbd>E</kbd>: de geperforeerde voordeur zwaait open (bij een rack in een kooi op slot piept eerst je pasje). Richt het kruisje op een server en een klein kaartje laat zien wat het is: de unit, het model en de servergeneratie, de klant, stroom op de A- en B-voeding, lucht in en uit, de poorten en naar welke hal-switch ze gaan, en de status. Alle getallen komen uit de simulatie. Een defecte schijf knippert amber: druk op <kbd>R</kbd> om hem te melden en een engineer komt hem repareren; een versleten schijf met een waarschuwing kun je wisselen voor hij stukgaat. <kbd>T</kbd> zet een **warmtecamera** aan: de koude gang is blauw, de warme gang rood, en een rack dat te warm draait springt eruit. Nog een keer <kbd>E</kbd> of weglopen sluit het rack.

{% include shot.html src="rack-card" nl=true caption="Een open rack in first person: het kruisje op een server toont het kaartje." %}

{% include shot.html src="thermal" nl=true caption="De warmtecamera: blauwe koude gang, rode warme gang." %}

{% include shot.html src="walk-hall" caption="In first person door een datahal lopen op Ultra-graphics: verlichte plafonds, kabelgoten, de verhoogde vloer en rijen racks." %}

{% include shot.html src="badge" caption="First person bij een badgedeur: laat met E je pasje zien, de lezer springt op groen en de deur gaat open." %}

{% include shot.html src="walk-outside" caption="In first person buiten lopen, langs de ingang van de datahal." %}

## Fotomodus en timelapse

- **Fotomodus** (<kbd>F9</kbd> of de cameraknop): de interface verdwijnt en de klok staat stil. Kies het tijdstip voor de foto, een van zeven filters, scherptediepte, en een **filmcamera** die langzaam rond de campus zweeft. <kbd>F12</kbd> of <kbd>Enter</kbd> bewaart een foto in Afbeeldingen/Datacenter Architect.
- **Timelapse**: elke 7 speldagen om 12 uur maakt een camera hoog boven het terrein een foto van de hele campus. Speel ze af als film onder Voortgang › Timelapse.

{% include shot.html src="photo" caption="Fotomodus: geen interface, alleen je campus en de fotobalk." %}

## Voortgang

Alles wat je bereikt wordt bijgehouden onder **Voortgang** (<kbd>F8</kbd>):

- **Statistieken**: geld, inkomsten en kosten, contractwaarde, stroomverbruik, PUE, uptime, racks, klanten, verkeer, reputatie, ESG en personeel, in grafieken over 30 dagen, een jaar of alles.
- **Scenario's met medailles**: kies er een bij Nieuw spel. *Snelle start* (racks in gebruik binnen een jaar), *Red een failliet datacenter*, *10 MW in 5 jaar*, *Groene reus* (ESG) en *Elke watt telt* (PUE). Brons, zilver en goud; goud wint het scenario meteen, en daarna speel je gewoon door.
- **Weekuitdaging**: elke week een nieuwe uitdaging met voor iedereen dezelfde start (het weeknummer is de seed: hetzelfde weer, dezelfde klanten, gebeurtenissen en concurrenten). Vier soorten wisselen elkaar af: *Stormseizoen* (drie stormen halen het net onderuit; racks die blijven draaien tellen), *Laagste PUE met een klein budget*, *Stadskavel: de hoogte in* (een kavel dat je niet kunt uitbreiden, zoveel mogelijk MW) en *Twee steden, één bank* (geo-contracten binnen 18 maanden). Start hem bij Nieuw spel of vanuit Voortgang › Weekuitdaging. Je beste waarde telt, niet de laatste, en komt in de ranglijst van de week met vijf AI-spelers die dezelfde start spelen. Eerdere weken blijven in de lijst met je medaille en plaats. De game is offline, dus je resultaten blijven op je computer; een online ranglijst komt later met Steam.
- **Prestaties**: bijna veertig, van racks en megawatts tot N+1, PUE, certificaten, uptime-reeksen en de leuke (fotograaf, toerist). Ze blijven bewaard in een profiel over al je savegames.
- **Datacenter van het jaar**: op nieuwjaarsdag kiest een jury het beste datacenter van het afgelopen jaar op reputatie, uptime, PUE, ESG, groei en omvang, tegen je concurrenten. Een top-drieplek zet een gouden, zilveren of bronzen beeldje op het bureau in de directiekamer.

{% include shot.html src="progress" caption="Voortgang › Statistieken: twee jaar aan cijfers in grafieken." %}

{% include shot.html src="weekly" nl=true caption="Voortgang › Weekuitdaging: de regels van deze week, de medailles en de ranglijst met de AI-spelers." %}

{% include shot.html src="award" caption="Het prijzenbureau in de directiekamer met de gewonnen beeldjes." %}

## Je eigen huisstijl

Onder **Bedrijf › Huisstijl** geef je het bedrijf een andere naam en ontwerp je een logo: zes vormen, een hoofdkleur, een kleur voor letters en rand, en tot drie letters. Het logo komt op gevelborden, op de zijkanten van de vrachtwagens met apparatuur, op de hesjes van je eigen technici en op elke rackdeur. Aannemers houden hun eigen kleuren, zodat je ziet wie voor jou werkt.
