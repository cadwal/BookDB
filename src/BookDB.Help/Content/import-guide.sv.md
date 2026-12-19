# Importguide

BookDB kan importera din befintliga boksamling från en Readerware-säkerhetskopia — antingen som zip-fil eller som en uppackad säkerhetskopie-mapp. Böckerna förs över med omslag, medverkande, kategorier, lån och låntagare, och med sina volymer och kapitel.

## Importguidens flöde

1. **Välj säkerhetskopieringsfil** — Välj en säkerhetskopie-zip eller uppackad mapp, och samlingen som böckerna ska importeras till
2. **Förhandsgranska import** — Se vad säkerhetskopian innehåller innan något skrivs
3. **Böcker som redan finns i biblioteket** — Välj vad som händer med böcker du redan har (visas bara när det finns sådana)
4. **Bekräfta import** — Granska sammanfattningen och besvara valutafrågorna
5. **Importerar** — Se framstegen när poster importeras
6. **Import klar** — Granska resultatet

## Steg-för-steg-instruktioner

## Steg 1 — Välj en fil

Öppna importguiden från **Arkiv > Importera Readerware-säkerhetskopia…**.

Klicka på **Bläddra efter säkerhetskopia-zip…** eller **Välj säkerhetskopia-mapp…** och välj ett av följande:
- En Readerware **säkerhetskopie-zip** (.zip) — ett säkerhetskopieringsarkiv skapat med Readerwares *Backup*-funktion
- En Readerware **säkerhetskopie-mapp** — det uppackade innehållet från en sådan zip

Välj den **samling** som de nya böckerna ska hamna i, eller skriv ett namn och klicka på **Skapa** för att göra en ny.

Klicka på **Nästa** för att se förhandsgranskningen.

## Steg 2 — Förhandsgranskning

Innan något skrivs läser BookDB säkerhetskopian och visar:
- **Totalt antal poster** — hur många böcker som hittades
- **Med ISBN** och **Utan ISBN**
- **Finns redan i biblioteket** — böcker du redan har (se steg 3)
- **Med omslag**
- **Lån** och **Låntagare** — hur många som förs över
- **Exempelrader** — böcker ur säkerhetskopian, med titel, författare, ISBN och omslag

Allt i säkerhetskopian som inte kan föras över så som det skrevs flaggas i förhandsgranskningen: klicka på raden för att se detaljerna. Se *Vad importen berättar* nedan.

Ingen data importeras förrän du klickar på **Importera** i bekräftelsesteget.

## Steg 3 — Böcker som redan finns i biblioteket

En bok ur säkerhetskopian finns redan i biblioteket när den har samma ISBN som en av dina. En bok utan ISBN, eller vars ISBN du rättat eller lagt till efter att du importerade den, känns igen på titeln och dagen den lades in. Att importera samma säkerhetskopia två gånger lägger därför inte till något två gånger.

Steget visas bara när några böcker redan finns. Välj vad som händer med dem:

- **Fyll i det som saknas** (standard) — varje tomt fält fylls i från säkerhetskopian, och likaså varje lista som boken saknar helt: medverkande, kategorier, bilder av en typ den saknar, volymer och kapitel, och lån. Inget som du har fyllt i eller ändrat skrivs över. Steget listar, bok för bok, varje fält som kommer att fyllas i och dess värde, innan något skrivs.
- **Lägg bara till nya böcker** — de här böckerna lämnas som de är. Deras lån förs ändå över.
- **Skriv över med säkerhetskopians värden** — varje värde som säkerhetskopian har ersätter bibliotekets.

Ditt val sparas till nästa import. Du kan också ställa in det under **Inställningar > Importera**, vid *Böcker som redan finns i biblioteket*.

Så får ett bibliotek som importerades med en tidigare version av BookDB det som den här versionen för över: importera samma säkerhetskopia igen och fyll i det som saknas.

## Steg 4 — Bekräfta

Bekräftelsesteget visar sammanfattningen och böckerna som kommer att läggas till. Klicka på **Importera** för att börja.

## Valutor

Readerware sparar en valutasymbol för varje bok, till exempel `$` eller `kr`, inte själva valutan, och en symbol står för många valutor. Innan importen börjar visar BookDB varje symbol som dina prissatta böcker har, med hur många böcker som har den, och frågar vilken valuta den betyder. En symbol som är en valutakod, eller som är bibliotekets standardvalutas egen symbol, besvaras åt dig. **Importera** går inte att välja förrän varje symbol har ett svar.

Ett pris som Readerware skrev som 0.00 förs över som inget pris: Readerware skriver 0.00 i priser som ingen fyllt i. Detsamma gäller ett nollvärde för artikelvärde, Amazonpris eller försäljningsranking. Ett försäljningspris på noll bredvid ett försäljningsdatum, eller ett artikelvärde på noll bredvid ett värderingsdatum, behålls, eftersom någon har fyllt i det.

Ett bibliotek som importerades före BookDB 4.2 kan visa USD vid varje pris, och 0.00 där inget pris fylldes i. **Verktyg › Underhåll › Valutor** rättar båda: där listas varje valuta som dina priser har, en valuta kan bytas mot en annan i hela biblioteket (beloppen räknas inte om), och nollpriserna kan tömmas. Varje ändring tar en säkerhetskopia först.

## Steg 5 — Importframsteg

BookDB importerar poster i omgångar. Förloppsraden visar hur många poster som har bearbetats.

Du kan klicka på **Avbryt import** när som helst. De böcker som redan importerats behålls.

## Steg 6 — Importrapport

Den sista rapporten visar:
- **Importerade** — nya böcker som lagts till
- **Uppdaterade** och **Ifyllt från säkerhetskopian** — böcker du redan hade, och vad de fick
- **Hoppades över**
- **Flaggade (inget ISBN)**
- **Tillagda låntagare** och **Tillagda lån**, och de som redan fanns i biblioteket
- **Fel** och **Noteringar** — se *Vad importen berättar*

Boklistan uppdateras när guiden stängs.

## Lån och låntagare

Varje lån förs över kopplat till sin bok och sin låntagare, med utlåningsdatum, förfallodatum och återlämningsdatum. Ett lån med återlämningsdatum förs över som återlämnat; ett utan är fortfarande utlånat.

Varje låntagare förs över med det Readerware låter dig fylla i: för- och efternamn, ID, status, e-post, båda telefonnumren, fax, organisation, båda adressraderna, ort, delstat och postnummer. En låntagare som redan finns i biblioteket läggs inte till två gånger.

## Volymer och kapitel

En boks volymer och kapitel förs över med allt Readerware sparar om dem: varje volyms titel, och varje kapitels titel, författare, illustratör, översättare, redaktör, betyg, favorit, antal läsningar, kommentarer och länk. Du ser dem på fliken **Innehåll** i bokens fönster **Fullständiga detaljer**.

Readerware ger varje bok en standardvolym med tomma kapitel. De lämnas kvar: ett kapitel förs bara över om det har en titel, en person, ett betyg, favorit, ett antal läsningar, kommentarer eller en länk, och en volym bara om den har en titel eller ett sådant kapitel.

En bok som redan finns i biblioteket och har volymer behåller sina egna, och rapporten säger det.

## Fält

Förutom bokens vanliga fält för importen över streckkod, eget nummer, omslagets skick, försäljningspris och försäljningsdatum, *köpare väntar*, vikten med sin enhet (till exempel 7,8 uns) och Lexilenivån så som Readerware skrev den ("710L", "AD590L"). En boks **Uppdaterad**-datum är det datum då Readerware senast uppdaterade den, inte tiden för importen.

## Vad importen berättar

Importen tappar aldrig något i tysthet. I förhandsgranskningen och rapporten nämner den:
- Ett värde den inte kan läsa, till exempel ett datum, pris eller tal som inte går ihop, med boken och fältet.
- Ett värde i en Readerware-kolumn som BookDB inte har plats för, och en kolumn den inte känner till.
- En listpost, till exempel ett förlag eller en plats, som en bok hänvisar till men som säkerhetskopian inte har.
- Ett lån vars bok eller låntagare inte fördes över.

Readerwares egen bokföring (postlayouten, datum för senaste körning, en persons standardroller och säkerhetskopians formatstämpel) lämnas medvetet utanför och nämns inte.

## Filformat som stöds

| Format | Skapas av | Noteringar |
|--------|-----------|------------|
| Zip | Readerware > Backup | Säkerhetskopieringsarkiv med bokdata och omslagsbilder |
| Mapp | Packa upp zipen | Det uppackade innehållet från en Readerware-säkerhetskopia |
| Aktiv databas | Readerware (`.rw4`-mappen) | Konverteras direkt — se *Importera från en aktiv Readerware-databas* nedan |

## Omslagsbilder

Omslagsbilder inbäddade i säkerhetskopieringsarkivet importeras automatiskt och kopplas till varje bok. Omslag i **JPEG, PNG, GIF och BMP** stöds.

## Flera bilder av samma typ

En bok kan få fler än en bild av samma typ — Readerware lagrar ofta flera omslags- eller miniatyrbilder per bok, och de kan alla importeras som samma typ (till exempel två *Framsida*-bilder). BookDB behåller alla bilder, men varje typ visar bara en i förhandsvisningen: den med lägst ordning.

Sådana böcker markeras i boklistan med en **!**-bricka på miniatyren ("Duplicerade bildtyper — kontrollera fliken Bilder").

För att reda ut detta öppnar du boken för redigering och går till fliken **Bilder**. När en typ har två eller fler bilder visas avsnittet **Hantera alla bilder** med alla bilder listade. För varje bild kan du:

- **Tilldela en annan bildtyp** — t.ex. ändra en andra *Framsida* till *Baksida* eller *Rygg*.
- **Flytta upp eller ned inom typen** — den översta bilden (med lägst ordning) blir typens förhandsvisning.
- **Ta bort bilden** helt.

Spara boken för att behålla ändringarna. När varje typ har högst en bild försvinner **!**-brickan.

## Importera från en aktiv Readerware-databas

Om du inte har en säkerhetskopia men fortfarande har din aktiva Readerware-databas (`.rw4`-mappen, t.ex. `MyBooks.rw4`) kan BookDB läsa den direkt:

1. Öppna **Arkiv > Importera Readerware-databas…**.
2. Klicka på **Bläddra** och välj din `.rw4`-databasmapp.
3. Klicka på **Konvertera**. BookDB kopierar först databasen — ditt original öppnas eller ändras aldrig — och konverterar den till en säkerhetskopie-mapp.
4. När konverteringen är klar klickar du på **Öppna importguiden** för att fortsätta genom samma steg som beskrivs ovan. Lån och låntagare förs över precis som från en säkerhetskopia.

Detta kräver en engångsinställning: ange mappen med HSQLDB- och Java-verktyg under **Inställningar > Importera**. Mappen måste innehålla `jre\bin\java.exe` och `lib\hsqldb.jar`.

### Readerware-version som stöds

Den här funktionen stöder **Readerware 4**-databaser — `DBCATALOG40`-formatet, lagrat som en HSQLDB 1.8.x-databas. Omslags- och miniatyrbilder i formaten **JPEG, PNG, GIF eller BMP** importeras.

## Felsökning

**"Det här är ingen säkerhetskopia från Readerware"** — Filen eller mappen har ingen bokfil från Readerware. Välj säkerhetskopians zip-fil, eller mappen den packades upp i, skapad med Readerwares Backup-funktion, inte en export.

**Trasiga tecken i förhandsgranskningen** — BookDB hanterar Readerwares teckenkodning själv. Om titlarna ändå ser fel ut kan säkerhetskopian vara skadad — försök skapa en ny säkerhetskopia från Readerware.

**Många böcker finns redan i biblioteket** — Om du redan har importerat den här säkerhetskopian, eller lagt till några av dess böcker via ISBN-sökning, hittas de och läggs inte till igen. Välj **Fyll i det som saknas** för att behålla allt du har redigerat, eller **Lägg bara till nya böcker** för att lämna de böckerna orörda.
