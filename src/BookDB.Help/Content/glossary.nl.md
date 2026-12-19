# Veldverklaringen

Beschrijvingen van alle velden in BookDB. Velden gemarkeerd als *optioneel* hoeven niet ingevuld te worden om een boek op te slaan.

## Titelinformatie

| Veld | Beschrijving |
|------|--------------|
| Titel | De primaire titel van het boek. Verplicht. |
| Ondertitel | Een secundaire titelregel, doorgaans weergegeven onder de hoofdtitel op het omslag. *Optioneel.* |
| Alternatieve titel | Een alternatieve of anderstalige titel (bijv. de Engelse titel van een vertaald werk). *Optioneel.* |

## Bijdragers

| Veld | Beschrijving |
|------|--------------|
| Auteurs / Bijdragers | De personen die betrokken zijn bij het maken van het boek — Auteur, Redacteur, Illustrator, Ontwerper en andere rollen. Elke bijdrager is een persoonsrecord gekoppeld aan het boek met een rol. |

## Publicatiegegevens

| Veld | Beschrijving |
|------|--------------|
| Uitgever | De uitgeverij die het boek heeft uitgebracht. *Optioneel.* |
| Plaats van uitgave | De stad of het land van publicatie. *Optioneel.* |
| Jaar van uitgave | Het jaar van publicatie. Opgeslagen als tekst ter ondersteuning van gedeeltelijke of geschatte datums zoals "ca. 1950". *Optioneel.* |
| Copyrightdatum | Het copyrightiaar, dat kan afwijken van de publicatiedatum bij latere edities. *Optioneel.* |
| Formaat | Het fysieke formaat: Hardcover, Paperback, Grootdruk, enz. *Optioneel.* |
| Editie | De editie van het boek: Eerste, Tweede, Herziene, enz. *Optioneel.* |
| Pagina's | Het totale aantal pagina's. *Optioneel.* |
| Taal | De taal van de tekst in het boek. *Optioneel.* |

## Identificatoren

| Veld | Beschrijving |
|------|--------------|
| ISBN | Het Internationaal Standaard Boeknummer (ISBN-10 of ISBN-13). Gebruikt voor het opzoeken van metadata en het detecteren van duplicaten. *Optioneel.* |
| ISSN | Het Internationaal Standaard Serienummer, voor periodieke publicaties. *Optioneel.* |
| LCCN | Library of Congress-controlenummer. *Optioneel.* |
| Dewey Decimaalclassificatie | Dewey Decimaalclassificatiecode. *Optioneel.* |
| Signatuur | Een bibliotheeksignatuur voor plaatsaanduiding. *Optioneel.* |
| Streepjescode | De streepjescode van je exemplaar. *Optioneel.* |
| Eigen nummer | Een eigen nummer voor dit exemplaar, zoals een inventaris- of aanwinstnummer. *Optioneel.* |

## Reeks

| Veld | Beschrijving |
|------|--------------|
| Reeks | De reeks waartoe het boek behoort, indien van toepassing. *Optioneel.* |
| Reeksnummer | De positie van dit boek binnen de reeks (bijv. "3" of "3.5"). *Optioneel.* |

## Je exemplaar

| Veld | Beschrijving |
|------|--------------|
| Exemplaren | Het aantal fysieke exemplaren dat je bezit. Standaard 1. |
| Staat | De fysieke staat van je exemplaar: Prima, Zeer goed, Goed, Redelijk, Slecht, enz. *Optioneel.* |
| Staat van het omslag | De staat van het omslag of de stofomslag, die kan afwijken van die van het boek. *Optioneel.* |
| Locatie | De plank, kamer of opslaglocatie waar dit exemplaar wordt bewaard. *Optioneel.* |
| Eigenaar | Wie dit exemplaar bezit (nuttig bij gedeelde collecties). *Optioneel.* |
| Gesigneerd | Of dit een gesigneerd exemplaar is. |
| Niet meer leverbaar | Of het boek als uitverkocht/vergrijsd is gemarkeerd. |

## Leesvoortgang

| Veld | Beschrijving |
|------|--------------|
| Status | Je leesstatus: Te lezen, Aan het lezen, Gelezen, Opgegeven, enz. *Optioneel.* |
| Aantal keer gelezen | Hoe vaak je dit boek hebt gelezen. |
| Laatst gelezen | De datum waarop je dit boek voor het laatst hebt uitgelezen. *Optioneel.* |
| Beoordeling | Je persoonlijke beoordeling. *Optioneel.* |
| Favoriet | Of dit boek als favoriet is gemarkeerd. |
| Leesniveau | Het beoogde leesniveau (leeftijd of klas). *Optioneel.* |
| Lexile-niveau | De Lexile-maat van het boek, bewaard zoals die is geschreven (bijvoorbeeld "710L" of "AD590L"). *Optioneel.* |

## Aankoop en waarde

| Veld | Beschrijving |
|------|--------------|
| Aankoopprijs | De prijs die je voor dit exemplaar hebt betaald. *Optioneel.* |
| Aankoopvaluta | De valuta van de aankoopprijs (bijv. EUR, USD, SEK). *Optioneel.* |
| Aankooplocatie | Waar je het boek hebt gekocht. *Optioneel.* |
| Aankoopdatum | De datum waarop je het boek hebt gekocht. *Optioneel.* |
| Lijstprijs | De aanbevolen verkoopprijs van de uitgever. *Optioneel.* |
| Lijstprijsvaluta | De valuta van de lijstprijs. *Optioneel.* |
| Artikelwaarde | Je geschatte geldwaarde van dit exemplaar (bijv. voor verzekeringsdoeleinden). *Optioneel.* |
| Waarderingsdatum | De datum waarop de waarde is vastgesteld. *Optioneel.* |
| Verkoopprijs | De prijs waarvoor je dit exemplaar hebt verkocht, met de valuta. *Optioneel.* |
| Verkoopdatum | De datum waarop je dit exemplaar hebt verkocht. *Optioneel.* |
| Koper wacht | Of iemand wacht om dit exemplaar te kopen. |
| Amazon nieuw, gebruikt, verzamelaar | De prijs en het aantal aanbiedingen van Amazon voor een nieuw, gebruikt en verzamelaarsexemplaar, zoals een zoekopdracht of de import ze het laatst vond. *Optioneel.* |
| Verkoopranglijst | De positie van het boek op de verkoopranglijst van Amazon. *Optioneel.* |

Een prijs wordt getoond met het eigen aantal decimalen van de valuta: twee voor SEK, USD of EUR, geen voor JPY, drie voor BHD, en twee als er geen valuta is. Het valutavak naast elke prijs neemt een ISO 4217-code aan, gekozen uit de lijst of getypt; een nieuwe prijs krijgt de standaardvaluta van je bibliotheek, die je instelt via **Instellingen > Algemeen**.

## Beschrijving en notities

| Veld | Beschrijving |
|------|--------------|
| Trefwoorden | Vrije-tekstlabels voor eigen gebruik. *Optioneel.* |
| Opmerkingen | Je persoonlijke notities over dit boek. *Optioneel.* |
| Boekinfo | Een uitgebreide beschrijving of samenvatting. *Optioneel.* |
| Afmetingen | Fysieke afmetingen van het boek (bijv. "24 × 16 × 3 cm"). *Optioneel.* |
| Gewicht | Het fysieke gewicht van het boek, in de eenheid die ernaast is gekozen (ounces, pounds, gram of kilogram). *Optioneel.* |

## Systeem- en bronvelden

| Veld | Beschrijving |
|------|--------------|
| Bron | Waar de catalogusrecord vandaan komt (bijv. Geïmporteerd, Handmatig, ISBN-opzoeken). *Optioneel.* |
| Medialink | Een URL naar gerelateerde media of de uitgeversspagina voor dit boek. *Optioneel.* |
| Categorieën | De categorieën waartoe dit boek behoort (bijv. Fictie, Comics), aangevinkt op het tabblad Details. De lijst zelf wordt bijgehouden in Lijsten beheren. |
| Toegevoegd | De datum en tijd waarop dit record in BookDB is aangemaakt. Automatisch ingesteld. |
| Bijgewerkt | De datum en tijd waarop dit record voor het laatst is gewijzigd. Automatisch bijgewerkt bij opslaan. Een geïmporteerd boek houdt de datum waarop Readerware het voor het laatst bijwerkte. |

## Inhoud

De delen en hoofdstukken van een boek, zoals Readerware ze bewaarde, worden alleen-lezen getoond op het tabblad **Inhoud** in het venster **Volledige details** van het boek: de titel van elk deel, en de titel, personen, beoordeling, favoriet, aantal keer gelezen, opmerkingen en link van elk hoofdstuk.
