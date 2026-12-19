# Fältlexikon

Beskrivningar av alla fält i BookDB. Fält markerade som *valfria* behöver inte fyllas i för att spara en bok.

## Titelinformation

| Fält | Beskrivning |
|------|-------------|
| Titel | Bokens primära titel. Obligatorisk. |
| Undertitel | En sekundär titelrad, visas vanligtvis under huvudtiteln på omslaget. *Valfri.* |
| Alt titel | En alternativ titel eller originaltitel (t.ex. den engelska titeln på ett översatt verk). *Valfri.* |

## Medverkande

| Fält | Beskrivning |
|------|-------------|
| Författare / Medverkande | Personerna som är involverade i att skapa boken — Författare, Redaktör, Illustratör, Designer och andra roller. Varje medverkande är en personpost kopplad till boken med en roll. |

## Publikationsuppgifter

| Fält | Beskrivning |
|------|-------------|
| Förlag | Förlagets namn. *Valfri.* |
| Utgivningsort | Utgivningsort eller utgivningsland. *Valfri.* |
| Utgivningsdatum | Utgivningsåret. Lagras som text för att stödja partiella eller ungefärliga datum som "ca. 1950". *Valfri.* |
| Copyright-datum | Upphovsrättsåret, som kan skilja sig från utgivningsdatumet i senare utgåvor. *Valfri.* |
| Format | Det fysiska formatet: Inbunden, Pocket, Storprint osv. *Valfri.* |
| Upplaga | Upplagan: Första, Andra, Reviderad osv. *Valfri.* |
| Sidor | Totalt sidantal. *Valfri.* |
| Språk | Textens språk i boken. *Valfri.* |

## Identifierare

| Fält | Beskrivning |
|------|-------------|
| ISBN | Internationellt standardboknummer (ISBN-10 eller ISBN-13). Används för metadatasökning och dubblettdetektering. *Valfri.* |
| ISSN | Internationellt standardserienummer för periodika. *Valfri.* |
| LCCN | Library of Congress kontrollnummer. *Valfri.* |
| Deweys decimalsystem | Dewey decimalkod. *Valfri.* |
| Hyllsignatur | Bibliotekssignum för hyllplacering. *Valfri.* |
| Streckkod | Ditt exemplars streckkod. *Valfri.* |
| Eget nummer | Ett eget nummer för detta exemplar, till exempel ett inventarie- eller accessionsnummer. *Valfri.* |

## Serie

| Fält | Beskrivning |
|------|-------------|
| Serie | Den serie boken tillhör, om någon. *Valfri.* |
| Serie # | Bokens position i serien (t.ex. "3" eller "3.5"). *Valfri.* |

## Ditt exemplar

| Fält | Beskrivning |
|------|-------------|
| Exemplar | Antal fysiska exemplar du äger. Standard är 1. |
| Skick | Det fysiska skicket på ditt exemplar: Fint, Mycket bra, Bra, Godtagbart, Dåligt osv. *Valfri.* |
| Omslagets skick | Skicket på omslaget eller skyddsomslaget, som kan skilja sig från bokens. *Valfri.* |
| Plats | Hyllan, rummet eller förvaringen där detta exemplar finns. *Valfri.* |
| Ägare | Vem som äger detta exemplar (användbart för delade samlingar). *Valfri.* |
| Signerad | Om detta är ett signerat exemplar. |
| Utgången | Om boken är markerad som utgången ur tryck. |

## Lässpårning

| Fält | Beskrivning |
|------|-------------|
| Status | Din lässtatus: Att läsa, Läser, Läst, Övergiven osv. *Valfri.* |
| Läst antal | Hur många gånger du har läst denna bok. |
| Senast läst | Datumet du senast läste klart denna bok. *Valfri.* |
| Betyg | Ditt personliga betyg. *Valfri.* |
| Favorit | Om den här boken är markerad som favorit. |
| Läsnivå | Avsedd läsnivå (ålder eller klass). *Valfri.* |
| Lexilenivå | Bokens Lexile-mått, sparat som det skrevs (till exempel "710L" eller "AD590L"). *Valfri.* |

## Inköp och värde

| Fält | Beskrivning |
|------|-------------|
| Inköpspris | Priset du betalade för detta exemplar. *Valfri.* |
| Inköpsvaluta | Valutan för inköpspriset (t.ex. SEK, USD, EUR). *Valfri.* |
| Inköpsplats | Var du köpte boken. *Valfri.* |
| Inköpsdatum | Datumet du köpte boken. *Valfri.* |
| Listpris | Förlagets rekommenderade cirkapris. *Valfri.* |
| Listprisvaluta | Valutan för cirkapriset. *Valfri.* |
| Artikelvärde | Ditt uppskattade penningvärde på detta exemplar (t.ex. för försäkringsändamål). *Valfri.* |
| Värderingsdatum | Datumet värderingen gjordes. *Valfri.* |
| Försäljningspris | Priset du sålde detta exemplar för, med sin valuta. *Valfri.* |
| Försäljningsdatum | Datumet du sålde detta exemplar. *Valfri.* |
| Köpare väntar | Om någon väntar på att köpa detta exemplar. |
| Amazon ny, begagnad, samlare | Amazons pris och antal erbjudanden för ett nytt, begagnat och samlarexemplar, så som en sökning eller importen senast hittade dem. *Valfri.* |
| Försäljningsranking | Amazons försäljningsranking för boken. *Valfri.* |

Ett pris visas med sin valutas eget antal decimaler: två för SEK, USD eller EUR, inga för JPY, tre för BHD, och två när det saknar valuta. Valutarutan bredvid varje pris tar en ISO 4217-kod, vald ur listan eller inskriven; ett nytt pris får bibliotekets standardvaluta, som ställs in under **Inställningar > Allmänt**.

## Beskrivning och anteckningar

| Fält | Beskrivning |
|------|-------------|
| Nyckelord | Fritext-taggar för eget bruk. *Valfri.* |
| Kommentarer | Dina personliga anteckningar om den här boken. *Valfri.* |
| Bokinfo | En utökad beskrivning eller synopsis. *Valfri.* |
| Mått | Bokens fysiska mått (t.ex. "24 × 16 × 3 cm"). *Valfri.* |
| Vikt | Bokens fysiska vikt, i den enhet som väljs bredvid (uns, pund, gram eller kilogram). *Valfri.* |

## System- och källfält

| Fält | Beskrivning |
|------|-------------|
| Källa | Varifrån katalogposten kom (t.ex. Importerad, Manuell, ISBN-sökning). *Valfri.* |
| Medielänk | En URL till relaterade medier eller förlagets sida för denna bok. *Valfri.* |
| Kategorier | De kategorier den här boken tillhör (t.ex. Skönlitteratur, Serier), som bockas för på fliken Detaljer. Själva listan hanteras i Hantera listor. |
| Tillagd | Datum och tid då posten skapades i BookDB. Sätts automatiskt. |
| Uppdaterad | Datum och tid då posten senast ändrades. Uppdateras automatiskt vid sparande. En importerad bok behåller datumet då Readerware senast uppdaterade den. |

## Innehåll

En boks volymer och kapitel, så som Readerware sparade dem, visas skrivskyddade på fliken **Innehåll** i bokens fönster **Fullständiga detaljer**: varje volyms titel, och varje kapitels titel, personer, betyg, favorit, antal läsningar, kommentarer och länk.
