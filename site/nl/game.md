---
title: Installeren, updates en savegames
kicker: Hulp
lead: Zo installeer je de game, houd je hem bijgewerkt, wissel je tussen de stabiele en de testversie, en vind je je savegames.
description: Datacenter Architect installeren, updates, stabiel en testkanaal, savegames, opties en besturing.
---

## Installeren op Windows

1. Ga naar de [nieuwste release]({{ site.repo }}/releases/latest) en download `DatacenterArchitect-<versie>-Setup.exe`.
2. Start het bestand. Het installeert alleen voor jouw Windows-gebruiker en vraagt dus geen beheerdersrechten.
3. Start **Datacenter Architect** vanuit het Startmenu.

Nodig: Windows 11 (64-bit) en een videokaart met Vulkan. De game werkt helemaal offline; alleen de updatecheck gebruikt internet.

## Installeren op macOS

1. Ga naar de [nieuwste release]({{ site.repo }}/releases/latest) en download `DatacenterArchitect-<versie>-macOS.dmg`.
2. Open de .dmg en sleep **Datacenter Architect** naar de map **Programma's**.
3. Open de game de eerste keer met de hand. Hij is nog niet ondertekend met een Apple-ontwikkelaarscertificaat, dus macOS houdt hem de eerste keer tegen:
   - **macOS 15 Sequoia en nieuwer**: dubbelklik op de game, klik in de waarschuwing op **Gereed**, open **Systeeminstellingen › Privacy en beveiliging**, scrol naar *"Datacenter Architect" is geblokkeerd* en klik op **Toch openen**. Bevestig met je wachtwoord of Touch ID.
   - **macOS 12 tot en met 14**: <kbd>Control</kbd>-klik (of klik met rechts) in de Finder op de game in Programma's, kies **Open** en klik nog een keer op **Open**.
4. Daarna start hij gewoon vanuit Launchpad of Programma's.

Nodig: macOS 12 Monterey of nieuwer, op een Mac met Apple Silicon (M1 of later) of Intel. Eén app draait op beide zonder omweg. Een muis werkt het makkelijkst; op een trackpad zoom je met twee vingers scrollen.

> **Updates op een Mac** komen ook via het Info-scherm. Laat de game in **Programma's** staan (niet in Downloads): de updater vervangt de app daar en opent de nieuwe versie. Lukt dat niet (bijvoorbeeld als jouw gebruiker Programma's niet mag wijzigen), dan opent hij de gedownloade zip en sleep je de nieuwe versie er zelf in.

## Installeren op Linux

1. Ga naar de [nieuwste release]({{ site.repo }}/releases/latest) en download `DatacenterArchitect-<versie>-Linux-x86_64.tar.gz`.
2. Pak hem uit ergens in je thuismap, bijvoorbeeld `~/Games`: `tar -xzf DatacenterArchitect-*-Linux-x86_64.tar.gz -C ~/Games`. Je krijgt één map, `DatacenterArchitect`.
3. Start `DatacenterArchitect.x86_64` in die map (dubbelklik, of `./DatacenterArchitect.x86_64` in een terminal).
4. Wil je hem in je programmamenu? Start dan `./install.sh` in dezelfde map. Met `./install.sh --remove` haal je hem er weer uit.

Nodig: een 64-bit (x86_64) Linux-desktop met X11 of Wayland en een Vulkan-driver (Mesa 22 of nieuwer voor AMD en Intel, of de NVIDIA-driver). Getest op Ubuntu 24.04; andere actuele distributies werken op dezelfde manier.

> **Updates op Linux** komen ook via het Info-scherm. Zet de gamemap op een plek waar jouw gebruiker mag schrijven (zoals `~/Games`): de updater vervangt de map en start de nieuwe versie. Lukt dat niet, dan opent hij het gedownloade archief en pak je het zelf uit over de oude map.

## Systeemeisen

Dit zijn schattingen voor 1920×1080; de game is nog niet op elke kaart gemeten.

| | Minimaal (Prestaties) | Aanbevolen (Kwaliteit) | Ultra |
|---|---|---|---|
| Videokaart | Vulkan 1.2, 2 GB: GTX 1050 Ti, RX 560, Intel Iris Xe | 6 GB: GTX 1660 Super, RTX 2060, RX 5600 XT | 8 GB of meer: RTX 3060, RX 6700 XT of beter (1440p: RTX 3070 / 4060 Ti) |
| Processor | 4 cores (i5-6500, Ryzen 3 1200) | 6 cores (i5-10400, Ryzen 5 3600) | 6–8 cores, recent |
| Geheugen | 8 GB | 16 GB | 16 GB |
| Mac | Apple M1 | M1 Pro / M2 of nieuwer | M2 Pro / M3 Pro of nieuwer |
| Schijf | 1 GB | 1 GB | 1 GB |

Heel grote campussen (duizenden racks) vragen meer van de processor dan van de videokaart. Op een 1440p- of 4K-scherm geeft **Opschalen (FSR 2)** in Opties › Graphics veel extra snelheid terwijl het beeld scherp blijft.

## Updates en kanalen

Open het **Info**-scherm (de ⓘ-knop onderaan de balk links, of Info in het hoofdmenu). Je ziet welke versie je speelt en je kunt:

- **Controleren op updates** – de game vraagt GitHub naar de nieuwste release op jouw kanaal.
- **Updaten** – downloadt de installer (Windows), de app (macOS) of de gamemap (Linux), controleert de grootte en de SHA-256-vingerafdruk, installeert op de achtergrond en start de game opnieuw.
- **Van kanaal wisselen**:
  - **Stabiel** krijgt de geteste releases (van de branch `main`).
  - **Test** krijgt ook de testbuilds (van de branch `test`): nieuwe dingen eerst, soms met een ruw randje.

Je kunt altijd van test terug naar stabiel; de volgende update brengt je naar de nieuwste stabiele versie.

{% include shot.html src="info" nl=true caption="Het Info-scherm: versie, controleren op updates, update installeren en de keuze tussen het stabiele en het testkanaal." %}

## Savegames

- Savegames staan op Windows in `%APPDATA%\Datacenter Architect\saves` , op macOS in `~/Library/Application Support/Datacenter Architect/saves` en op Linux in `~/.local/share/Datacenter Architect/saves`. Geef ze elke naam die je wilt met **Opslaan** in het spelmenu (<kbd>Esc</kbd> of ☰ onderaan de balk links).
- <kbd>Ctrl</kbd>+<kbd>S</kbd> slaat snel op (op een Mac werkt <kbd>Cmd</kbd> net zo goed als <kbd>Ctrl</kbd> voor opslaan, ongedaan maken en opnieuw).
- **Autosave**: drie autosaves die elkaar afwisselen, standaard elke 5 minuten en bij afsluiten. Hoe vaak stel je in onder Opties › Spel.
- **Verder spelen** in het hoofdmenu laadt je laatste savegame.
- Een savegame is een map met één bestand voor het bedrijf en één per campus (`site-1.json` is het hoofdkantoor). Savegames van voor meerdere campussen laden als campus 1 en worden de volgende keer als map opgeslagen.
- Oudere savegames blijven werken na een update; nieuwe dingen die een oud spel zouden veranderen (zoals weereffecten) blijven daarin uit.

Prestaties, je beste scenariomedailles en je resultaten in de weekuitdaging worden bewaard in een profiel over alle savegames. Timelapsefoto's worden per spel bewaard.

## Opties

Opties open je vanuit het hoofdmenu, het pauzemenu en het tandwiel onderaan de balk links. Alles wordt meteen toegepast.

| Tabblad | Wat je instelt |
|---|---|
| Beeld | Venster, randloos of volledig scherm, resolutie (4:3 tot 32:9 en 4K), beeldscherm, grootte van de interface (75–150%), V-Sync, maximale framerate. <kbd>Alt</kbd>+<kbd>Enter</kbd> of <kbd>F11</kbd> wisselt volledig scherm |
| Graphics | Snelkeuze Prestaties / Gebalanceerd / Kwaliteit / Ultra, schaduwen, schaduwkwaliteit, ambient occlusion, nevel, anti-aliasing, extra gladstrijken (FXAA, TAA, FSR 2), opschalen (FSR 2) en scherpte, lichtkwaliteit, reflecties, volumetrische nevel, detail, oogaanpassing, gras, knipperende lampjes, bewegende onderdelen, vloeiende camera, dag/nacht, weer, seizoenen |
| Geluid | Hoofdvolume, muziek, serverruimte, interface; geluidseffecten aan of uit; dempen op de achtergrond |
| Spel | Taal (Engels of Nederlands), hoe vaak automatisch opslaan, muisgevoeligheid en omgekeerd kijken bij rondlopen |

## Besturing

| Toets | Actie |
|---|---|
| Rechts slepen | Camera draaien |
| Scrollwiel | Zoomen |
| <kbd>W</kbd> <kbd>A</kbd> <kbd>S</kbd> <kbd>D</kbd> of middelste knop slepen | Schuiven |
| <kbd>Q</kbd> / <kbd>E</kbd> | 90° draaien |
| <kbd>R</kbd> | Draai wat je plaatst |
| <kbd>T</kbd> | Daken aan of uit |
| <kbd>Page Up</kbd> / <kbd>Page Down</kbd> | Verdieping omhoog of omlaag |
| <kbd>P</kbd> / <kbd>H</kbd> / <kbd>N</kbd> | Weergave stroom, koeling en netwerk |
| <kbd>B</kbd> | Planmodus |
| <kbd>M</kbd> | Regiokaart |
| <kbd>F</kbd> | Zelf rondlopen |
| <kbd>E</kbd> / <kbd>T</kbd> / <kbd>R</kbd> (rondlopen) | Pasje of rack openen / warmtecamera / defecte schijf melden |
| <kbd>F9</kbd> | Fotomodus |
| <kbd>F1</kbd> – <kbd>F8</kbd> | Overzicht, Bedrijf, Klanten, Infrastructuur, Personeel, Reputatie en onderzoek, Groei, Voortgang |
| <kbd>Spatie</kbd> | Pauze / spelen |
| <kbd>1</kbd> <kbd>2</kbd> <kbd>3</kbd> <kbd>4</kbd> | Spelsnelheid (4 = snelst, een speljaar in ongeveer 15 minuten) |
| <kbd>Ctrl</kbd>+<kbd>Z</kbd> / <kbd>Ctrl</kbd>+<kbd>Y</kbd> | Ongedaan maken / opnieuw |
| <kbd>Ctrl</kbd>+<kbd>S</kbd> | Snel opslaan |
| <kbd>Ctrl</kbd>+<kbd>1</kbd> … <kbd>Ctrl</kbd>+<kbd>8</kbd> | Toon campus 1 t/m 8 (1 = HQ) |
| <kbd>[</kbd> / <kbd>]</kbd> | Gebogen weg smaller of breder |
| <kbd>Esc</kbd> | Scherm sluiten, annuleren of het spelmenu openen |

## Problemen?

Een bug gevonden of een idee? Open een [issue op GitHub]({{ site.repo }}/issues). Logbestanden staan in `%APPDATA%\Datacenter Architect\logs` (Windows) , `~/Library/Application Support/Datacenter Architect/logs` (macOS) of `~/.local/share/Datacenter Architect/logs` (Linux).
