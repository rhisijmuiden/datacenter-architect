---
title: Alles in de game
kicker: Start
lead: Een rondleiding langs alles wat je in Datacenter Architect kunt doen, van het eerste stuk gras tot een campus met duizenden racks. Elk onderdeel linkt naar de pagina die het uitlegt.
description: Het volledige overzicht van Datacenter Architect, met screenshots.
---

{% include shot.html src="hero-ultra" wide=true caption="Een datacentercampus aan het eind van een zomerdag op Ultra-graphics: koelmachines en dampwolken op het dak, generatoren, het kantoor en de parkeerplaats." %}

## Ontwerp het hele terrein

- Koop een **leeg terrein** of een **stadskavel**, en koop de grond ernaast als je meer ruimte nodig hebt.
- Teken **asfalt, parkeervakken, voetpaden, fietspaden** en **gebogen wegen**; wegen vanaf 6 m breed krijgen een middenstreep en het verkeer rijdt rechts.
- Een **hek** met **schuifpoort**, **slagboom**, **intercom** en **portiersloge**, **laadpalen**, **fietsenschuren**, bankjes, lantaarnpalen en bomen.
- **Vrachtwagens en auto's rijden als echte voertuigen**: ze houden hun rijbaan, nemen bochten in vloeiende bogen en steken een oplegger achteruit het laadperron op.
- **Planmodus** (<kbd>B</kbd>): teken gratis, zie het totaal en bouw alles in één keer. **Ongedaan maken en opnieuw** voor elke bouwactie.

<div class="shots">
{% include shot.html src="site" caption="Een werkende startcampus." %}
{% include shot.html src="trucks-dock" caption="Een vrachtwagen steekt achteruit het laadperron op." %}
</div>

Meer: [Terrein en gebouwen]({{ '/nl/buildings/' | relative_url }}).

## Gebouwen en ruimtes

- **Datacenters, kantoren en warehouses** in baksteen, beplating of beton, gebouwd door bouwvakkers, kranen en vrachtwagens die je kunt volgen.
- **Verdiepingen, trappen, personen- en goederenliften**, een **kelder** voor de stroomvoorziening, en **een verdieping erbij** op een afgebouwd pand.
- **Ruimtes met muren en verf**: zet muren en glazen wanden neer en verf de vloer met een ruimtesoort. Datahal, meet-me room, UPS- en accuruimtes, NOC, SOC, R&D-lab, kantoren, kantine, klantruimte en meer.
- **Kantoorzones** die zichzelf inrichten: sleep een ruimte van elke maat en hij zet zelf een deur aan de gang en vult zich met bureau-eilanden, vergadertafels, kantinetafels, videowalls of labtafels die passen.
- **Deuren** gaan open als er iemand aankomt; badgedeuren, dubbele badgedeuren, branddeuren, roldeuren en sluisdeuren.
- **Help in het spel** (**?**) voor elke ruimte: wat hij doet, wanneer je hem nodig hebt en wat erin moet.

<div class="shots">
{% include shot.html src="rooms-paint" caption="Een pand verdeeld in ruimtes met een muur en een glazen wand." %}
{% include shot.html src="help" caption="De helppagina van de datahal in het spel." %}
</div>

Meer: [Ruimtes]({{ '/nl/rooms/' | relative_url }}).

## Datahallen vol racks

- **Slim slepen**: één brede sleep vult een hal met paren rijen, koude gangen tussen de voorkanten en warme gangen tussen de paren.
- Racks komen met de vrachtwagen, monteurs rijden ze naar binnen en engineers sluiten ze aan en rollen oranje glasvezel en amberkleurige stroomkabels uit.
- Elke hal krijgt een **code** (DH-01), een naam, een kleurband en het **logo** van de klant die hem huurt.
- De **halkaart** zet stroom, netwerk en koeling tegenover wat de racks nodig hebben, met redundantie per systeem en de beste upgrades bovenaan.
- **Blauwdrukken**: bewaar een hal die je mooi vindt en plaats kopieën in elk spel, gedraaid (<kbd>R</kbd>) en gespiegeld (<kbd>M</kbd>).
- **Gebouwbeheer**: elke hal in één tabel, trek ze allemaal in één keer gelijk.
- **Servergeneraties**: klanten vervangen hun servers elke 4 tot 6 jaar, en elke generatie gebruikt meer stroom per rack (met een eigen ledkleur). Geen ruimte in de hal? Na 90 dagen vertrekt de klant naar een concurrent. Oude servers gaan door een **refurbish-ruimte** (doorverkopen, schenken aan scholen, recyclen of hergebruiken in je hosting) en een gele **e-wastecontainer**, met een maandelijks e-wasterapport.
- **Racks uit?** Een melding noemt de hal en de oorzaak, en een knop **Oplossen** brengt je meteen naar de oplossing.

<div class="shots">
{% include shot.html src="hall-card" caption="De halkaart." %}
{% include shot.html src="blueprint-placed" caption="Een kopie van een hal plaatsen vanuit een blauwdruk." %}
{% include shot.html src="bms" caption="Gebouwbeheer." %}
{% include shot.html src="outage" caption="Racks uit, met de oplossing één klik verderop." %}
</div>

Meer: [Racks online krijgen]({{ '/nl/racks/' | relative_url }}).

## Stroom, koeling en netwerk

- **Stroom**: netaansluitingen van 2 tot 50 MVA (met levertijden en een wachtrij op het net), transformatoren, schakelkasten met ATS, UPS met accu's, PDU's van 75, 150 en 300 kW of een busbar, **A/B-voeding**, generatoren **N+1** met dieseltanks. De **stroomboom** toont elke schakel van hoofdverdeler tot rack en de route naar **N+1 en 2N**.
- **Eigen energie**: zonnevelden, windturbines en batterijen, een energiebalans per uur, een batterijbeleid en het keurmerk **groen datacenter**.
- **Koeling**: CRAH-units in de hallen, koelmachines, koeltorens en droge koelers buiten of op het dak, warme/koude gangen en een cold corridor voor een lagere **PUE**. Het weer telt mee. Een **warmtewisselaar** verkoopt restwarmte aan de buren naast het kavel (kassen, stadsverwarming of een zwembad), betaald per MWh en het meest in de winter.
- **Netwerk**: je eigen **kabelinvoeren** en **hoofdducts**, carriers, een **internet exchange**, **peering** met concurrenten, core-routers, distributieswitches en edge-switches per hal, allemaal in de **netwerkboom**.
- Weergaven voor stroom (<kbd>P</kbd>), koeling (<kbd>H</kbd>) en netwerk (<kbd>N</kbd>) met bewegende bolletjes.

<div class="shots">
{% include shot.html src="power-tree" caption="De stroomboom met een PDU geselecteerd." %}
{% include shot.html src="energy" caption="Eigen energie: zon, wind en de batterij per uur." %}
{% include shot.html src="nettree" caption="De netwerkboom." %}
{% include shot.html src="duct" caption="Een hoofdduct trekken vanaf een kabelinvoer." %}
</div>

Meer: [Stroom]({{ '/nl/power/' | relative_url }}), [Koeling]({{ '/nl/cooling/' | relative_url }}), [Netwerk]({{ '/nl/network/' | relative_url }}).

## Run een bedrijf

- Neem een **CEO** en een directie aan; managers, salesmensen en **kantoorteams** vullen de kantoren vanzelf.
- **Klanten** van allerlei soorten (banken, overheid, AI-bedrijven, streaming, duurzame cloud, ...) met hun eigen eisen. Teken aanvragen, **aanbestedingen** en grote contracten, en kies de hallen waar ze in komen.
- **Geld**: huur, stroom- en netwerkkosten, salarissen, leningen en later een **beursgang**.
- **Reputatie, beveiliging en certificaten** (ISO 27001, Tier III, **Tier IV**, PCI DSS, overheidskeurmerk, groen keurmerk), met een **inspecteur die over het terrein loopt** met je compliance officer en rode vlaggen achterlaat bij wat hij vindt (Tonen en Repareren per bevinding), **rondleidingen** voor schoolklassen, journalisten, VIP-klanten en carriers door een **kijkgang** met glas op de hal, en een **onderzoeksboom** met een lab.
- **Groei**: AI-concurrenten, nieuws, overnames, **eigen campussen in echte steden die je zelf bouwt (maximaal 8, wisselen met tabs of Ctrl+1..8, de andere draaien op de achtergrond door)**, een **regiokaart** met kavels te koop, elk met een eigen netcapaciteit, wachtrij, carriers in de buurt en afstand tot de internetknoop, een **glasvezelbackbone** tussen je campussen (golflengte huren, dark fiber met DWDM of een eigen tracé graven; afstand is latency) met **geo-contracten** erop (geo-backup, active-passive DR onder 10 ms, active-active onder 3 ms, een edge-pakket), **rampen die je ziet gebeuren** (bliksem, overstroming, brand in een hal) met bliksemafleiders, waterkeringen, wadi's en gasblussing, failover naar de partnercampus en een **DR-test** per kwartaal met incidentrapporten, **beheerde locaties in andere landen** en je eigen **hostingbedrijf** met een eigen menu: dashboards voor omzet, bandbreedte (95e percentiel), klanten en churn, een serverheatmap en supporttickets, plus beleid (overboeking, supportniveau, abuse, voorraad, pieken, back-up, marketing), een klantenladder en rivaliserende hosters, een eigen hostinghal met racksoorten, burn-in ruimte, DDoS-scrubber en een supportvloer met gong, hostinglocaties vanaf een sjabloon, en reviews op Hostkeurder, een statuspagina met post-mortems en gebeurtenissen zoals een klant die viraal gaat of de stagiair en de DNS, en een **GPU/AI-cloud** met GPU-racks van 40 tot 100 kW, vloeistofkoeling met CDU's, GPU-uren op aanvraag en AI-startups die 512 GPU's voor gisteren willen.

<div class="shots">
{% include shot.html src="customers" caption="Binnenkomende klantaanvragen." %}
{% include shot.html src="office-life" caption="Een kantoor vol mensen op een werkdag." %}
</div>

Meer: [Bedrijf en klanten]({{ '/nl/company/' | relative_url }}), [Beveiliging, research, groei]({{ '/nl/growth/' | relative_url }}).

## Een levend terrein, zonder micromanagement

- Managers **nemen aan, roosteren en trainen** zelf; jij stelt **beleid** en **serviceplannen** in.
- Apparatuur **slijt, gaat stuk en wordt gerepareerd** terwijl je kijkt; stroomuitval in de stad, hittegolven, kabelbreuken en andere gebeurtenissen houden je scherp.
- Personeel komt met de auto of fiets, parkeert, werkt aan het bureau, haalt koffie en luncht in de kantine.
- **Meldingen** zijn gekleurd naar hoe ernstig ze zijn, worden samengevoegd en vliegen de camera naar de plek waar ze over gaan.

<div class="shots">
{% include shot.html src="staff-site" caption="Een kapotte CRAH-unit met een technicus onderweg." %}
{% include shot.html src="toasts" caption="Samengevoegde, klikbare meldingen." %}
</div>

Meer: [Personeel en storingen]({{ '/nl/staff/' | relative_url }}).

## Een wereld om naar te kijken

- **Dag en nacht, vier seizoenen en weer**: regen, sneeuw, mist, storm en onweer.
- **HD-graphics** tot en met **Ultra**: 2K-fototexturen, FSR 2-upscaling, volumetrische nevel, reflecties, verweerde gevels en dampwolken boven de koeltorens.
- **Loop zelf rond in first person** (<kbd>F</kbd>) door je hallen en kantoren; houd je pasje bij de lezer (<kbd>E</kbd>) om beveiligde deuren te openen. De servers klinken harder naarmate je dichterbij komt.
- **Kijk in een rack** (<kbd>E</kbd>): wijs een server aan voor zijn kaartje (klant, generatie, stroom A/B, lucht in en uit, poorten en switch), meld een knipperende defecte schijf (<kbd>R</kbd>), en een **warmtecamera** (<kbd>T</kbd>) met blauwe koude gangen en rode warme gangen.
- **Fotomodus** (<kbd>F9</kbd>), een automatische **timelapse** van je campus, generatieve muziek en omgevingsgeluid.
- Je eigen **bedrijfslogo** op de gevel, de vrachtwagens, het personeel en de rackdeuren.

<div class="shots">
{% include shot.html src="walk-hall" caption="First person in een datahal." %}
{% include shot.html src="snow" caption="Een heldere winterdag met rijp op het gras." %}
{% include shot.html src="badge" caption="Een badgelezer in first person." %}
{% include shot.html src="night" caption="De campus 's avonds." %}
</div>

Meer: [Wereld en voortgang]({{ '/nl/world/' | relative_url }}).

## Voortgang en speelstijlen

- Een **carrière** met doelen, een **tutorial**-coach, **scenario's** met medailles, een **weekuitdaging** met voor iedereen dezelfde start en een ranglijst met AI-spelers, en een **creatieve modus** met onbeperkt geld en direct bouwen.
- **Statistieken** over de jaren, **prestaties** over al je saves en de jaarlijkse prijs **Datacenter van het jaar** met beeldjes op je bureau.
- **Windows 11, macOS en Linux**, Engels en Nederlands, lokale saves met drie wisselende autosaves, en updates vanuit het Info-scherm in het spel met een stabiel en een testkanaal.

<div class="shots">
{% include shot.html src="progress" caption="Twee jaar statistieken." %}
{% include shot.html src="award" caption="Beeldjes op het prijzenbureau." %}
</div>

Meer: [Installeren, updates, saves]({{ '/nl/game/' | relative_url }}).
