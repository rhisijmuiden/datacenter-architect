---
title: Ruimtes
kicker: Bouwen
lead: In een afgebouwd pand teken je je eigen ruimtes. Elk ruimtetype heeft een taak, en de meeste hebben eerst bepaalde apparatuur nodig voordat ze die taak doen.
description: Elke ruimte in Datacenter Architect, wat hij doet, wat erin moet en wat hij nodig heeft.
---

## Zo werken ruimtes

Je maakt een ruimte zoals in een echt gebouw: **eerst muren, dan de vloerverf die de ruimte zijn functie geeft.**

1. **Muren.** Kies **Binnenmuur** of **Glazen wand** onder **Ruimtes** en sleep langs de rasterlijnen in een afgebouwd pand. Bouwvakkers zetten ze neer. Sluit een ruimte af met muren en een deur. Sleep van hoek naar hoek voor een blok: alle ontbrekende kanten komen er in één keer. Zodra je muren een ruimte dichtmaken, komt de **deur er vanzelf in** aan de gangkant (een dubbele deur in een datacenter of warehouse); zet je zelf een deur in die ruimte, dan verhuist de automatische deur daarheen. Een muur die tot twee meter voor een andere muur of de gevel stopt, wordt er vanzelf op aangesloten, wijs je de bovenkant van een muur aan dan pakt het gereedschap die muur, en zolang het muurgereedschap open is tonen **oranje paaltjes** losse muureinden, zodat je een gat meteen ziet.
2. **Verven.** Kies een ruimtesoort en verf de vloertegels. De tegels die je verft zijn de ruimte: waar hij een ruimte van een andere soort raakt en er een stuk muur ontbreekt, komt die muur er vanzelf, dus de verf loopt nooit door in de ruimte ernaast. Een dichte ruimte zonder deur krijgt er een. Verf over een andere ruimte om de soort te wijzigen. Liever de oude manier? Vink **ruimte met muren** aan en sleep in één keer een rechthoekige ruimte met muren.
3. **Deuren.** Zet een **deur** in een muur (Gebouwen › Deuren); in de buurt van een muur schuift de deur zelf naar de dichtstbijzijnde plek waar hij past. Mensen en racks komen alleen binnen via een deur. Elke deur behalve de sluisdeur is breed genoeg voor racks; een **roldeur** is voor het laadperron en het warehouse. Klik op een deur om hem ter plekke te wisselen, bijvoorbeeld voor een badgedeur.
4. **Richt de ruimte in** (Inrichting, Stroom, Koeling, Netwerk). Apparatuur die bij een bepaalde ruimte hoort, kan alleen daar staan: een UPS alleen in een UPS-ruimte, een core-router alleen in de meet-me room.
5. Klik op de ruimte voor het **infopaneel**: wat de ruimte doet, wat erin staat en een **checklist** van wat er nog mist.
6. De **bulldozer** vraagt wat er weg moet: alles, alleen de ruimtesoort, muren, deuren of de inrichting. Alles wat zou verdwijnen **licht rood op** voordat je loslaat, met een telling boven de sleep. **Ruimtesoort wissen** haalt de verf weg maar laat muren, deuren en apparatuur staan.
7. Weet je niet waar een ruimte voor is? De knop **?** onderaan de linkerbalk opent de **help** in het spel: elke ruimte met wat hij doet, wanneer je hem nodig hebt en wat erin moet, plus uitleg over redundantie, stroom, koeling en netwerk. De tooltip van elke ruimte in de bouwbalk en de knop **Meer in de help** in het infopaneel brengen je er ook.

{% include shot.html src="rooms-paint" caption="Ruimtes met muren en verf: een datacenter dat met een dichte muur en een glazen wand is verdeeld in een datahal, een UPS-ruimte en een meet-me room. In een hoek van de UPS-ruimte wordt een accuruimte geverfd." %}

Ruimtes zijn verbonden via **gangen**. Houd een gang van het laadperron naar elke hal en technische ruimte, zodat monteurs er apparatuur naartoe kunnen rijden.

## Ruimtes in het datacenter

### Datahal
**Wat hij doet:** hier staan de racks die je verhuurt. Hier wordt het geld verdiend.<br>
**Zet erin:** racks in rijen, **CRAH-units** voor koeling, **PDU's** (of een busbar-upgrade) voor stroom, **edge-switches** voor het netwerk. Optioneel: crashkarren, cameradomes.<br>
**Nodig:** een dubbele deur, een vrije gang voor en achter elk rack, stroom uit de keten, genoeg koeling en een netwerkpad.<br>
**In het infopaneel:** de **halkaart** (zie hieronder), containment-upgrade (warme/koude gangen, cold corridor), busbar en **Opslaan als blauwdruk**. De zone (volle racks, colocatie per U, kooien, eigen hal of eigen cloud) en welke klanttypes een hal neemt stel je in onder **Bedrijf › Contracten**.

{% include shot.html src="hall" caption="Een datahal met rijen racks onder oranje fibergoten, CRAH-units langs de muur en het laadperron ernaast. Het infopaneel rechts toont een rack dat live is, draait, online is en te koop staat." %}

#### Halnamen, codes en de halkaart

Elke datahal krijgt een vaste code (**DH-01**, **DH-02**, ...) op de vloer en op een bord bij de deur, en je kunt hem een naam en een kleurband geven. Een hal die in zijn geheel aan één klant is verhuurd, toont hun logo op de muur.

Klik op een hal voor de **halkaart**. **Capaciteit** zet wat alle racks in de hal nodig hebben tegenover wat de hal krijgt: stroom per A- en B-kant, netwerkpoorten en koeling, elk met zijn redundantieniveau. **Upgrades** toont wat het meest helpt, op volgorde van prioriteit, met een knop die de upgrade start of het juiste gereedschap in je hand legt.

{% include shot.html src="hall-card" caption="De halkaart: stroom per kant, netwerkpoorten en koeling tegenover wat de racks nodig hebben, met de redundantie per systeem." %}

#### Blauwdrukken: één keer ontwerpen, daarna kopiëren

Tevreden over een hal? Klik erop en kies **Opslaan als blauwdruk**. Een blauwdruk bewaart de vloer, de muren (ook glas), de deuren, elk rack met zijn richting, PDU's met hun A/B-kant, switches, CRAH-units, de insluiting en de busbar. Blauwdrukken staan bij je profiel, dus ze werken in elk spel.

De lade **Datazalen** begint met je blauwdrukken. Met een blauwdruk in de hand toont een doorzichtige kopie waar de hal komt, wat hij kost en wat erin zit; <kbd>R</kbd> draait hem, <kbd>M</kbd> spiegelt hem. Eén klik zet de hele hal op de bouwlijst (één stap voor <kbd>Ctrl</kbd>+<kbd>Z</kbd>), en je personeel bouwt hem.

{% include shot.html src="blueprint-placed" caption="Een blauwdruk plaatsen: een doorzichtige kopie van een afgebouwde hal, met zijn racks, prijs en maat, gedraaid zodat hij in het nieuwe pand past." %}

### Meet-me room (MMR)
**Wat hij doet:** het netwerkhart van het pand. Carriers, de internet exchange en peers komen hier binnen; klanten bestellen cross-connects naar hen.<br>
**Zet erin:** **ODF's** (patchframes, 48 poorten elk), **core-routers** (32 poorten, 400 Gbit/s) en een **distributieswitch**.<br>
**Nodig:** een kabelinvoer buiten met een hoofdduct naar dit pand. Tip: een badgedeur, want certificaten en klanten die op beveiliging letten kijken daarnaar.

### Transformatorruimte
**Wat hij doet:** zet middenspanning van het net om. Nodig zodra je de netaansluiting zwaarder maakt dan het compacte station van 2 MVA.<br>
**Zet erin:** **transformatoren** (2,5 MVA per stuk).

### Schakelruimte
**Wat hij doet:** de hoofdverdeling. De schakelkast heeft de **ATS** die naar de generatoren schakelt als het net uitvalt. Geen schakelkast = generatoren kunnen het niet overnemen.<br>
**Zet erin:** **hoofdschakelkasten** (4 MW per stuk).

### UPS-ruimte
**Wat hij doet:** overbrugt een stroomstoring tot de generatoren draaien.<br>
**Zet erin:** **UPS'en** (500 kW per stuk) en eventueel **accukasten**.

### Accuruimte
**Wat hij doet:** ruimte voor de UPS-accu's.<br>
**Zet erin:** **accukasten** (40 kWh per stuk). Accu's kunnen ook in de UPS-ruimte staan.

### Laadperron
**Wat hij doet:** vrachtwagens leveren hier racks, apparatuur en servers van klanten af.<br>
**Nodig:** een buitenmuur met een **roldeur** aan het asfalt. Elke roldeur krijgt een eigen genummerd laadvak; meer deuren betekent meer vrachtwagens tegelijk. Kan niet in een kelder.

### Opslag
**Wat hij doet:** voorraad reserveonderdelen, servers en pallets.<br>
**Zet erin:** palletstellingen, werkbanken, palletwagens, een schijvenvernietiger.

### Gang
**Wat hij doet:** verbindt ruimtes. Mensen, karren en racks gaan door gangen. Cameradomes kunnen hier hangen.

## Ruimtes in het kantoor

| Ruimte | Wat hij doet | Zet erin | Nodig wanneer |
|---|---|---|---|
| Directiekamer | De eigen kamer van de CEO; een tweede is de gedeelde directiekamer | Bureau en stoel (een plant staat leuk) | Eén voor de CEO, daarna één met een bureau per ander directielid |
| Kantoor | Werkplekken voor sales, support en helpdesk | Een bureau per persoon | Als je verkopers en supportmensen aanneemt |
| Vergaderruimte | Overleg | Vergadertafel, stoelen | Vanaf 6 mensen in het bedrijf |
| Personeelskantine | Tevredenheid van personeel | Koffieautomaat, frisdrankautomaat, magnetron, tafels | Vanaf 10 mensen; een kantinemedewerker maakt hem beter |
| Klantruimte | Klanten op bezoek wachten en werken hier | Banken, terminals, frisdrankautomaat, koffie | Vanaf 25 mensen; klanten waarderen het |
| Lobby | Ontvangt klanten en bezoekers bij een hoofdingang; zij melden zich aan voordat ze naar hun rack lopen | Een hoofdingang (buitendeur) op de begane grond; op open vloer gesleept krijgt hij eigen muren en een deur naar binnen, en richt zichzelf in met balie, logowand, toegangspoortjes, beveiligerspost, inchecktablet en zitjes | Eén per ingang; kan in het kantoor en in het datacentergebouw. Poortjes geven toegangsbeveiliging, logowand en tablet geven reputatie |
| Beveiligingsruimte | Beveiligers bewaken het terrein | Videowall beveiliging, glazen loge | Voor beveiligers (of een portiersloge bij de poort) en een hoger beveiligingsniveau |
| NOC | Network operations centre: bewaakt stroom, koeling en netwerk 24/7 | NOC-videowall, bureaus | Voor NOC-operators; meer verkeer via de IX en peering, goedkopere burst |
| SOC | Security operations centre tegen cyberaanvallen | SOC-bureaus | Voor SOC-analisten en de 24/7 SOC |
| R&D-lab | Research | Labtafels, één onderzoeker per tafel | Voor de researchboom |
| Supportvloer | Het supportteam van het hostingbedrijf: beantwoordt tot 25% meer tickets | Twee bureaus en een hostingwand; richt zichzelf in met rijen bureaus, de wand en een gong | Voor je eigen hostingbedrijf. De gong wordt geslagen bij een groot contract en bij elke 1.000 klanten |
| Burn-in ruimte | Nieuwe hostingservers draaien 48 uur proef voordat ze naar een klant gaan | Een burn-in rack (12 servers per 48 uur); richt zichzelf in met rijen racks en een werkbank | Voor je eigen hostingbedrijf: vangt de ongeveer 3% servers die dood aankomen. Burn-in racks werken ook in een magazijn |
| Refurbish-ruimte | Oude servers van klantvervangingen worden getest, gewist en doorgegeven | Refurbish-werkbanken (8 servers per dag elk); richt zichzelf in met werkbanken, palletstellingen en een shredder | Als klanten hun servers vervangen. Het beleid (doorverkopen, schenken aan scholen, recyclen, eigen hosting) staat onder Infrastructuur › Levenscyclus servers; zonder ruimte neemt een afvoerbedrijf alles mee tegen betaling |
| Magazijn | Servers voor je eigen hostingbedrijf, reserveonderdelen | Palletstellingen (24 servers elk), werkbanken, palletwagens, vernietiger | In een warehouse |

**Kantoorzones richten zichzelf in.** Sleep een kantoorruimte van elke maat naast een gang (of open vloer): de muren gaan omhoog, de ruimte zet zelf een deur aan de gangkant (een badgedeur bij NOC, SOC, beveiligingsruimte en lab, dubbele deuren bij kantine en klantruimte) en richt zich in naar zijn grootte. Een teamkantoor van 6 x 6 krijgt één eiland van vier bureaus, 11 x 11 zestien; een grote kantine tafels voor 36. Grote zones (60 m² of 12 m lang) krijgen er een branddeur bij. Het infopaneel toont hoeveel bureaus of plaatsen de zone heeft. Zet een teamkantoor op de stijl Tech en het wordt een helpdesk met bureaus in rijen; na het vergroten of verkleinen van een geschilderde zone, of met **Opnieuw inrichten**, wordt hij opnieuw ingericht. Teamkantoren, de gedeelde directiekamer, vergaderruimtes, de NOC en het lab hebben een glazen pui aan de gangkant, en de zones zetten zelf de kleine dingen neer die een kantoor nodig heeft: een printer, een verrijdbaar whiteboard, fauteuils in de klantruimte en lockers in de beveiligingsruimte. Verf je een zone in een ruimte die je al met muren hebt afgesloten, dan krijgt die alleen het type. Een zone die in een ouder spel open op de vloer is geverfd, toont in het infopaneel **Muren en deur bouwen**.

{% include shot.html src="office" caption="Kantoorruimtes richten zichzelf in een stijl in. Het infopaneel toont wat het kantoor nog nodig heeft, bijvoorbeeld een vergaderruimte zodra je zes mensen hebt." %}

> **Welke ruimtes heb ik eerst nodig?** Datahal, laadperron, schakelruimte, UPS-ruimte, meet-me room en een gang in het datacenter, plus een directiekamer en een kantoor voor sales. De rest komt als de game erom vraagt: het Overzicht geeft een advies als er een ruimte ontbreekt.
{: .tip}

## Deuren

| Deur | Breedte | Gebruik |
|---|---|---|
| Enkele deur | 1 | Kantoren, personeel |
| Dubbele deur | 2 | Zalen; racks passen erdoor |
| Branddeur | 1 | Tussen hal en UPS- of accuruimte |
| Badgedeur | 1 | Zalen, MMR, klantruimtes; telt mee voor het beveiligingsniveau |
| Dubbele badgedeur | 2 | Beveiligde zalen waar racks nog doorheen moeten |
| Roldeur | 3 | Laadperron en warehouse; racks en vrachtwagens |
| Sluisdeur (mantrap) | 1 | Ingang naar het beveiligde deel, na research |

Deuren zijn dicht en gaan vanzelf open als er iemand aan komt lopen. Loop je zelf rond in first person, dan blijft een badgedeur dicht tot je met <kbd>E</kbd> je pasje laat zien: de lezer piept en het lampje springt van rood naar groen.
