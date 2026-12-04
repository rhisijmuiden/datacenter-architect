---
title: Netwerk en glasvezel
kicker: Systemen
color: fiber
lead: Klanten betalen voor racks die online zijn. Haal glasvezel je terrein op, sluit carriers aan en bouw het pad van je kabelinvoer naar elke rij racks.
description: Netwerk en glasvezel in Datacenter Architect, carriers, de internet exchange, peering, kabelinvoeren, hoofdducts, core-routers en edge-switches.
---

## Het pad naar het internet

<ul class="chain fiber">
<li><b>Kabelinvoer</b>op de rand van je kavel</li>
<li><b>Hoofdduct</b>die trek je zelf naar het pand</li>
<li><b>ODF</b>patchframe in de MMR</li>
<li><b>Core-router</b>in de MMR</li>
<li><b>Distributieswitch</b>in de MMR</li>
<li><b>Edge-switch</b>in elke hal</li>
<li><b>Rack</b>online</li>
</ul>

Een rack is **online** als het een poort heeft op een **edge-switch** in zijn eigen hal, die switch een uplink heeft op een **distributieswitch** (of rechtstreeks op een **core-router**), en de core via de ODF's in de meet-me room een carrier, de internet exchange of een peer bereikt. Racks die draaien maar offline zijn, leveren geen huur op.

| Apparaat | Waar | Poorten | Capaciteit |
|---|---|---|---|
| Kabelinvoer | Binnen 2 m van de kavelrand | Hier sluiten carriers aan | € 25.000 |
| Hoofdduct | Van de invoer naar het pand met de MMR | 4, 7 of 12 subducts | € 90, € 130 of € 180 per meter |
| ODF (patchframe) | Meet-me room | 48 | Elke carrier en cross-connect neemt een poort |
| Core-router | Meet-me room | 32 | 400 Gbit/s |
| Distributieswitch | Meet-me room | 64 | 2 × 400G; geeft elke hal-switch een uplink |
| Edge-switch 24 / 48 | Datahal | 24 / 48 racks | 2 × 100G / 4 × 100G |
| Spine 400 | Datahal | 96 racks | 8 × 400G, voor grote hallen |

{% include shot.html src="duct" caption="Netwerkweergave (N) met het duct-gereedschap: twee kabelinvoeren met hun hoofdduct naar de meet-me room, en een derde 7-way duct die vanaf de westgrens wordt getrokken. De schets toont lengte, prijs, trekputten en of hij het pand met de MMR haalt." %}

## Kabelinvoeren en de hoofdduct

Er liggen geen putten in de stoep om op aan te haken: je haalt de glasvezel zelf je terrein op.

1. Zet een **kabelinvoer** (Netwerk in de bouwbalk) op de grens van je kavel, binnen 2 m van de rand. Daar sluiten carriers aan.
2. Trek de **hoofdduct** van de invoer naar het pand met de meet-me room, net als een weg: rechte stukken met hoeken van 90° (<kbd>R</kbd> zet de hoek aan de andere kant). Bij beide einden en elke hoek komt een **trekput**, met oranje markeerpaaltjes langs de route.
3. Kies een maat: **4-way**, **7-way** of **12-way**. Elke carrier, IX-poort en dark fiber neemt één subduct over de hele route, dus de smalste duct bepaalt hoeveel er door kan. Klik op een duct om hem op te hogen; je betaalt alleen het verschil per meter.

Ducts die elkaar raken vormen één net, dus één verzamelduct langs de weg met één stamduct naar het pand werkt prima. Een duct kan niet door een gebouw en je bouwt niet op een duct.

**Twee gescheiden routes**: twee kabelinvoeren in gebruik waarvan de ducts niets delen tellen als **N+1**. Trekt een graafmachine één kabel kapot, dan houdt de andere je online, zolang die subducts vrij heeft.

## De netwerkboom

**Infrastructuur › Netwerkboom** toont het hele pad als boom: binnenkomende fiberparen per carrier, IX en peer, de core-routers met hun poorten, de distributieswitches en per hal de edge-switches met hun gebruikte poorten en uplink. Klik op een regel voor details, een poortkaart en een tip.

- **Hal-switches** (Edge 24, Edge 48, Spine 400) staan in een datahal en bedienen alleen die hal. Eén poort is één rack.
- **A/B**: met twee of meer switches in een hal krijgt een rack een A- en een B-poort op verschillende switches zolang er poorten over zijn. Alle racks A/B is **2N**; één switch is een enkel punt van falen.
- De **distributieswitch** neemt één corepoort en geeft elke hal-switch een uplink. Zonder vrije distributiepoort hangt een hal-switch rechtstreeks op een corepoort; zijn die ook op, dan blijven zijn racks offline.

{% include shot.html src="nettree" caption="Infrastructuur › Netwerkboom: carriers en de IX die binnenkomen, de core-routers, de distributieswitch en per hal de edge-switches met hun poorten en A/B-redundantie." %}

## Carriers, de IX en peering

Onder **Infrastructuur › Netwerk** (<kbd>F4</kbd>) sluit je contracten. Een poort wordt in 20 dagen geleverd (een upgrade in 10).

| Carrier | Prijs per Mbit | Karakter |
|---|---|---|
| Lowlands Transit | € 0,32 | Tier 1 |
| Kanaal Net | € 0,29 | Regionaal |
| NordFiber | € 0,26 | Budget |
| Eurolink | € 0,38 | Premium |
| Polder-IX | alleen de poort | Internet exchange |

- Je bestelt een **poort** (1G, 10G, 100G of 400G) met een **commit**: elke maand betaal je de poort en de commit. Vanaf 10G commit krijg je 15% korting, vanaf 100G 30%.
- **Burst**: verkeer boven de commit wordt afgerekend op het 95e percentiel, tegen 1,5 × de prijs (1,2 × met een NOC). De drukste 5% van de uren telt niet mee.
- De **internet exchange** kost alleen de poort en neemt ongeveer een kwart van je verkeer gratis over, tot de poort vol is.
- **Peering**: met AI-concurrenten aan vragen concurrerende datacenters of ze met je mogen peeren via dark fiber. Sommigen huren een rack in jouw MMR en betalen jou, grotere vragen een maandbedrag. Een peer neemt 7 tot 10% van je verkeer over.

Verkeer gaat eerst naar de IX en de peers, de rest over transit. Elk online rack doet gemiddeld 0,25 Gbit/s, rustig in de ochtend en het drukst rond 20:00. Past het verkeer niet, dan betalen klanten minder huur voor het deel dat ze missen.

{% include shot.html src="network-panel" caption="Infrastructuur › Netwerk: carriers, poorten en commits, de IX, peeringverzoeken en waarschuwingen voor enkele punten van falen." %}

{% include shot.html src="mmr" caption="De meet-me room: frames vol patchkabels onder de gele glasvezelgoot." %}

## Netwerkredundantie

Het netwerkscherm toont per schakel N, N+1 of 2N en waarschuwt voor **enkele punten van falen**:

- maar **één carrier** – sluit een tweede (klanten vragen vaak om twee of meer carriers);
- maar **één route** – een tweede kabelinvoer met een eigen duct die niets deelt met de eerste;
- maar **één meet-me room** – een tweede MMR aan de andere kant van het pand;
- maar **één core-router** – zet er een tweede bij;
- een **hal met één switch** – zet een tweede edge-switch in die hal, zodat elk rack een A- en een B-poort krijgt.

## Cross-connects en de NOC

- **Cross-connects**: hoe meer netwerken in je MMR, hoe meer klanten een cross-connect van hun rack naar een carrier bestellen. Een engineer patcht die bij een ODF (er moet een poort vrij zijn). Elke cross-connect levert € 250 eenmalig en € 60 per maand op.
- **NOC**: een NOC-ruimte met een **videowall** bewaakt het netwerk. Er gaat meer verkeer via de IX en peering, burst wordt goedkoper en je krijgt een waarschuwing als transit in de piek boven 85% komt. Met het serviceplan 24/7 NOC wordt elke storing meteen gezien.

## Checklist netwerk

1. Een kabelinvoer op de kavelrand en een hoofdduct naar het pand, een meet-me room met ODF's, een core-router en een distributieswitch.
2. Edge-switches in elke hal (één poort per rack, twee switches voor A/B).
3. Twee carriers op twee routes, plus de IX.
4. Commit iets boven je gemiddelde verkeer; burst vangt de pieken op.
5. Upgrade poorten voordat de NOC je bij 85% waarschuwt.
