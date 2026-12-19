# Importgids

BookDB kan je bestaande boekencollectie importeren uit een Readerware-back-up — het zip-bestand van de back-up zelf of de uitgepakte back-upmap. Je boeken komen over met hun omslagen, bijdragers, categorieën, uitleningen en leners, en met hun delen en hoofdstukken.

## Verloop van de importwizard

1. **Back-upbestand selecteren** — Kies een back-up-zip of uitgepakte map, en de collectie waarin je importeert
2. **Import voorbeeld** — Zie wat de back-up bevat voordat er iets wordt geschreven
3. **Boeken die al in je bibliotheek staan** — Kies wat er gebeurt met boeken die je al hebt (alleen getoond als die er zijn)
4. **Import bevestigen** — Controleer de samenvatting en beantwoord de vragen over valuta's
5. **Importeren** — Volg de voortgang terwijl records worden geïmporteerd
6. **Import voltooid** — Bekijk het resultaat

## Stapsgewijze instructies

## Stap 1 — Een bestand selecteren

Open de importwizard via **Bestand > Readerware-back-up importeren…**.

Klik op **Bladeren naar back-up-zip…** of **Back-upmap selecteren…** en kies een van de volgende:
- Een Readerware-**back-up-zip** (.zip) — een back-uparchief gemaakt met de *Backup*-functie van Readerware
- Een Readerware-**back-upmap** — de uitgepakte inhoud van zo'n zip

Kies de **collectie** waarin de nieuwe boeken komen, of typ een naam en klik op **Aanmaken** om een nieuwe te maken.

Klik op **Volgende** om het voorbeeld te zien.

## Stap 2 — Voorbeeld

Voordat er iets wordt geschreven, leest BookDB de back-up en toont:
- **Totaal aantal records** — hoeveel boeken er zijn gevonden
- **Met ISBN** en **Zonder ISBN**
- **Al in je bibliotheek** — boeken die je al hebt (zie stap 3)
- **Met omslag**
- **Uitleningen** en **Leners** — hoeveel er overkomen
- **Voorbeeldrijen** — boeken uit de back-up, met hun titel, auteur, ISBN en omslag

Alles in de back-up wat niet kan overkomen zoals het is geschreven, wordt in het voorbeeld gemarkeerd: klik op de regel om de details te zien. Zie *Wat de import je vertelt* hieronder.

Er worden geen gegevens geïmporteerd totdat je in de bevestigingsstap op **Importeren** klikt.

## Stap 3 — Boeken die al in je bibliotheek staan

Een boek uit de back-up staat al in je bibliotheek als het hetzelfde ISBN heeft als een van jouw boeken. Een boek zonder ISBN, of waarvan je het ISBN na het importeren hebt verbeterd of toegevoegd, wordt herkend aan de titel en de dag waarop het is ingevoerd. Dezelfde back-up twee keer importeren voegt daarom niets twee keer toe.

Deze stap verschijnt alleen als sommige boeken er al zijn. Kies wat er met ze gebeurt:

- **Aanvullen wat ontbreekt** (de standaard) — elk leeg veld wordt aangevuld uit de back-up, en ook elke lijst waarvan het boek niets heeft: bijdragers, categorieën, afbeeldingen van een type dat het mist, delen en hoofdstukken, en uitleningen. Niets wat je hebt ingevuld of gewijzigd wordt overschreven. De stap toont, boek voor boek, elk veld dat wordt aangevuld en de waarde ervan, voordat er iets wordt geschreven.
- **Alleen nieuwe boeken toevoegen** — deze boeken blijven zoals ze zijn. Hun uitleningen komen wel over.
- **Overschrijven met de waarden uit de back-up** — elke waarde die de back-up bevat, vervangt die van de bibliotheek.

Je keuze wordt onthouden voor de volgende import. Je kunt hem ook instellen via **Instellingen > Importeren**, bij *Boeken die al in je bibliotheek staan*.

Zo krijgt een bibliotheek die met een eerdere versie van BookDB is geïmporteerd wat deze versie overbrengt: importeer dezelfde back-up opnieuw en vul aan wat ontbreekt.

## Stap 4 — Bevestigen

De bevestigingsstap toont de samenvatting en de boeken die worden toegevoegd. Klik op **Importeren** om te beginnen.

## Valuta's

Readerware slaat bij elk boek een valutasymbool op, zoals `$` of `kr`, niet de valuta zelf, en één symbool staat voor veel valuta's. Voordat de import begint, toont BookDB elk symbool dat je geprijsde boeken hebben, met hoeveel boeken het hebben, en vraagt welke valuta het betekent. Een symbool dat een valutacode is, of dat het eigen symbool van de standaardvaluta van je bibliotheek is, wordt voor je beantwoord. **Importeren** blijft onbeschikbaar totdat elk symbool een antwoord heeft.

Een prijs die Readerware als 0.00 schreef, komt over als geen prijs: Readerware schrijft 0.00 in prijzen die niemand heeft ingevoerd. Hetzelfde geldt voor een artikelwaarde, Amazon-prijs of verkoopranglijst van nul. Een verkoopprijs van nul naast een verkoopdatum, of een artikelwaarde van nul naast een waarderingsdatum, blijft bewaard, omdat iemand die heeft ingevoerd.

Een bibliotheek die vóór BookDB 4.2 is geïmporteerd, kan USD naast elke prijs tonen, en 0.00 waar geen prijs is ingevoerd. **Extra › Onderhoud › Valuta's** verhelpt beide: daar staat elke valuta die je prijzen hebben, kun je een valuta in de hele bibliotheek door een andere vervangen (de bedragen worden niet omgerekend) en kun je de nulprijzen wissen. Elke wijziging maakt eerst een veiligheidsback-up.

## Stap 5 — Importvoortgang

BookDB importeert records in batches. De voortgangsbalk toont hoeveel records zijn verwerkt.

Je kunt op elk moment op **Import annuleren** klikken. De boeken die al zijn geïmporteerd, blijven bewaard.

## Stap 6 — Importrapport

Het eindrapport toont:
- **Geïmporteerd** — nieuw toegevoegde boeken
- **Bijgewerkt** en **Aangevuld uit de back-up** — boeken die je al had, en wat ze erbij kregen
- **Overgeslagen**
- **Gemarkeerd (geen ISBN)**
- **Toegevoegde leners** en **Toegevoegde uitleningen**, en die al in de bibliotheek stonden
- **Fouten** en **Opmerkingen** — zie *Wat de import je vertelt*

Je boekenlijst wordt vernieuwd als de wizard sluit.

## Uitleningen en leners

Elke uitlening komt over gekoppeld aan het boek en de lener, met de uitleendatum, de vervaldatum en de terugbrengdatum. Een uitlening met een terugbrengdatum komt over als teruggebracht; een zonder is nog uitgeleend.

Elke lener komt over met wat Readerware je laat invullen: voor- en achternaam, ID, status, e-mail, beide telefoonnummers, fax, organisatie, beide adresregels, plaats, provincie of staat en postcode. Een lener die al in de bibliotheek staat, wordt niet dubbel toegevoegd.

## Delen en hoofdstukken

De delen en hoofdstukken van een boek komen over met alles wat Readerware ervan bewaart: de titel van elk deel, en de titel, auteur, illustrator, vertaler, redacteur, beoordeling, favoriet, aantal keer gelezen, opmerkingen en link van elk hoofdstuk. Je ziet ze op het tabblad **Inhoud** in het venster **Volledige details** van het boek.

Readerware geeft elk boek een standaarddeel met lege hoofdstukken. Die blijven achter: een hoofdstuk komt alleen over als het een titel, een persoon, een beoordeling, favoriet, een aantal keer gelezen, opmerkingen of een link heeft, en een deel alleen als het een titel of zo'n hoofdstuk heeft.

Een boek dat al in je bibliotheek staat en delen heeft, houdt zijn eigen delen, en het rapport meldt dat.

## Velden

Naast de gewone velden van een boek brengt de import de streepjescode, het eigen nummer, de staat van het omslag, de verkoopprijs en verkoopdatum, *koper wacht*, het gewicht met zijn eenheid (bijvoorbeeld 7,8 ounces) en het Lexile-niveau zoals Readerware het schreef ("710L", "AD590L") over. De datum **Bijgewerkt** van een boek is de datum waarop Readerware het voor het laatst bijwerkte, niet het tijdstip van de import.

## Wat de import je vertelt

De import laat nooit iets stilletjes vallen. In het voorbeeld en het rapport noemt hij:
- Een waarde die hij niet kan lezen, zoals een datum, prijs of getal dat niet klopt, met het boek en het veld.
- Een waarde in een Readerware-kolom waarvoor BookDB geen plek heeft, en een kolom die hij niet kent.
- Een lijstitem, zoals een uitgever of een locatie, waarnaar een boek verwijst maar dat de back-up niet bevat.
- Een uitlening waarvan het boek of de lener niet is overgekomen.

De eigen boekhouding van Readerware (de recordindeling, de data van de laatste uitvoering, de standaardrollen van een persoon en het formaatstempel van de back-up) wordt bewust weggelaten en niet genoemd.

## Ondersteunde bestandsindelingen

| Indeling | Gemaakt door | Opmerkingen |
|----------|-------------|-------------|
| Zip | Readerware > Backup | Back-uparchief met boekgegevens en omslagafbeeldingen |
| Map | De zip uitpakken | De uitgepakte inhoud van een Readerware-back-up-zip |
| Actieve database | Readerware (de `.rw4`-map) | Direct geconverteerd — zie *Importeren uit een actieve Readerware-database* hieronder |

## Omslagafbeeldingen

Omslagafbeeldingen in het back-uparchief worden automatisch geïmporteerd en aan elk boek gekoppeld. Omslagen in **JPEG, PNG, GIF en BMP** worden ondersteund.

## Meerdere afbeeldingen van hetzelfde type

Een boek kan meer dan één afbeelding van hetzelfde type krijgen — Readerware bewaart vaak meerdere omslag- of miniatuurafbeeldingen per boek, en die worden mogelijk allemaal als hetzelfde type geïmporteerd (bijvoorbeeld twee *Voorkant*-afbeeldingen). BookDB bewaart elke afbeelding, maar elk type toont er maar één in de voorvertoning: die met de laagste volgorde.

Zulke boeken worden in de boekenlijst gemarkeerd met een **!**-label op de miniatuur ("Dubbele afbeeldingstypen — controleer het tabblad Afbeeldingen").

Om dit op te lossen open je het boek om te bewerken en ga je naar het tabblad **Afbeeldingen**. Zodra een type twee of meer afbeeldingen bevat, verschijnt het gedeelte **Alle afbeeldingen beheren** met alle afbeeldingen. Voor elke afbeelding kun je:

- **Aan een ander afbeeldingstype toewijzen** — bijvoorbeeld een tweede *Voorkant* omzetten naar *Achterkant* of *Rug*.
- **Omhoog of omlaag verplaatsen binnen het type** — de bovenste afbeelding (met de laagste volgorde) wordt de voorvertoning van dat type.
- **De afbeelding verwijderen**.

Sla het boek op om je wijzigingen te bewaren. Zodra elk type hooguit één afbeelding heeft, verdwijnt het **!**-label.

## Importeren uit een actieve Readerware-database

Als je geen back-up hebt maar nog wel je actieve Readerware-database (de `.rw4`-map, bijv. `MyBooks.rw4`), kan BookDB die rechtstreeks lezen:

1. Open **Bestand > Readerware-database importeren…**.
2. Klik op **Bladeren** en selecteer je `.rw4`-databasemap.
3. Klik op **Converteren**. BookDB kopieert eerst de database — je origineel wordt nooit geopend of gewijzigd — en converteert die naar een back-upmap.
4. Klik na het voltooien van de conversie op **Importwizard openen** om verder te gaan met dezelfde stappen die hierboven zijn beschreven. Uitleningen en leners komen over zoals uit een back-up.

Dit vereist een eenmalige instelling: stel de map met HSQLDB- en Java-hulpprogramma's in via **Instellingen > Importeren**. Die map moet `jre\bin\java.exe` en `lib\hsqldb.jar` bevatten.

### Ondersteunde Readerware-versie

Deze functie ondersteunt **Readerware 4**-databases — de `DBCATALOG40`-indeling, opgeslagen als een HSQLDB 1.8.x-database. Omslag- en miniatuurafbeeldingen in de indeling **JPEG, PNG, GIF of BMP** worden geïmporteerd.

## Probleemoplossing

**"Dit is geen Readerware-back-up"** — Het bestand of de map heeft geen boekenbestand van Readerware. Kies het zipbestand van de back-up, of de map waarin het is uitgepakt, gemaakt met de back-upfunctie van Readerware en niet met een export.

**Onleesbare tekens in het voorbeeld** — BookDB verwerkt de tekencodering van Readerware zelf. Als titels er nog steeds verkeerd uitzien, is de back-up mogelijk beschadigd — probeer een nieuwe back-up te maken in Readerware.

**Veel boeken staan al in je bibliotheek** — Als je deze back-up al hebt geïmporteerd, of sommige boeken eruit via ISBN-zoeken hebt toegevoegd, worden ze gevonden en niet opnieuw toegevoegd. Kies **Aanvullen wat ontbreekt** om alles te houden wat je hebt bewerkt, of **Alleen nieuwe boeken toevoegen** om die boeken ongemoeid te laten.
