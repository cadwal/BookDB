# Importleitfaden

BookDB kann Ihre bestehende Buchsammlung aus einer Readerware-Sicherung importieren — entweder aus der ZIP-Datei der Sicherung selbst oder aus dem entpackten Sicherungsordner. Ihre Bücher werden mit ihren Covern, Mitwirkenden, Kategorien, Ausleihen und Entleihern sowie ihren Bänden und Kapiteln übernommen.

## Ablauf des Importassistenten

1. **Sicherungsdatei auswählen** — Wählen Sie eine Sicherungs-ZIP oder einen entpackten Ordner und die Sammlung, in die importiert wird
2. **Import-Vorschau** — Sehen Sie, was die Sicherung enthält, bevor etwas geschrieben wird
3. **Bücher bereits in der Bibliothek** — Legen Sie fest, was mit Büchern geschieht, die Sie schon haben (nur angezeigt, wenn es solche gibt)
4. **Import bestätigen** — Prüfen Sie die Zusammenfassung und beantworten Sie die Währungsfragen
5. **Wird importiert** — Verfolgen Sie den Fortschritt des Imports
6. **Import abgeschlossen** — Prüfen Sie das Ergebnis

## Schritt-für-Schritt-Anleitung

## Schritt 1 — Datei auswählen

Öffnen Sie den Importassistenten über **Datei > Readerware-Sicherung importieren…**.

Klicken Sie auf **Sicherungs-ZIP auswählen…** oder **Sicherungsordner auswählen…** und wählen Sie eines der folgenden:
- Eine Readerware-**Sicherungs-ZIP** (.zip) — ein Sicherungsarchiv, das mit der *Backup*-Funktion von Readerware erstellt wurde
- Einen Readerware-**Sicherungsordner** — den entpackten Inhalt einer solchen ZIP

Wählen Sie die **Sammlung**, in die die neuen Bücher kommen, oder geben Sie einen Namen ein und klicken Sie auf **Erstellen**, um eine neue anzulegen.

Klicken Sie auf **Weiter**, um die Vorschau zu sehen.

## Schritt 2 — Vorschau

Bevor etwas geschrieben wird, liest BookDB die Sicherung und zeigt:
- **Datensätze gesamt** — wie viele Bücher gefunden wurden
- **Mit ISBN** und **Ohne ISBN**
- **Bereits in der Bibliothek** — Bücher, die Sie schon haben (siehe Schritt 3)
- **Mit Cover**
- **Ausleihen** und **Entleiher** — wie viele übernommen werden
- **Beispielzeilen** — Bücher aus der Sicherung mit Titel, Autor, ISBN und Cover

Alles in der Sicherung, was nicht so übernommen werden kann, wie es geschrieben wurde, wird in der Vorschau markiert: Klicken Sie auf die Zeile, um die Einzelheiten zu sehen. Siehe *Was der Import Ihnen mitteilt* weiter unten.

Es werden keine Daten importiert, bis Sie im Bestätigungsschritt auf **Importieren** klicken.

## Schritt 3 — Bücher bereits in der Bibliothek

Ein Buch aus der Sicherung ist bereits in Ihrer Bibliothek, wenn es dieselbe ISBN wie eines Ihrer Bücher hat. Ein Buch ohne ISBN oder eines, dessen ISBN Sie nach dem Import korrigiert oder ergänzt haben, wird an seinem Titel und dem Tag der Erfassung erkannt. Wenn Sie dieselbe Sicherung zweimal importieren, wird daher nichts doppelt hinzugefügt.

Dieser Schritt erscheint nur, wenn einige Bücher bereits vorhanden sind. Legen Sie fest, was mit ihnen geschieht:

- **Fehlendes ergänzen** (die Vorgabe) — jedes leere Feld wird aus der Sicherung gefüllt, ebenso jede Liste, von der das Buch keinen Eintrag hat: Mitwirkende, Kategorien, Bilder eines Typs, der ihm fehlt, Bände und Kapitel sowie Ausleihen. Nichts, was Sie ausgefüllt oder geändert haben, wird überschrieben. Der Schritt listet Buch für Buch jedes Feld, das gefüllt wird, mit seinem Wert auf, bevor etwas geschrieben wird.
- **Nur neue Bücher hinzufügen** — diese Bücher bleiben, wie sie sind. Ihre Ausleihen werden trotzdem übernommen.
- **Mit den Werten der Sicherung überschreiben** — jeder Wert, den die Sicherung enthält, ersetzt den der Bibliothek.

Ihre Wahl wird für den nächsten Import gespeichert. Sie können sie auch unter **Einstellungen > Import** bei *Bücher bereits in der Bibliothek* festlegen.

So erhält eine Bibliothek, die mit einer früheren Version von BookDB importiert wurde, was diese Version übernimmt: Importieren Sie dieselbe Sicherung erneut und ergänzen Sie das Fehlende.

## Schritt 4 — Bestätigen

Der Bestätigungsschritt zeigt die Zusammenfassung und die Bücher, die hinzugefügt werden. Klicken Sie auf **Importieren**, um zu beginnen.

## Währungen

Readerware speichert zu jedem Buch ein Währungssymbol wie `$` oder `kr`, nicht die Währung selbst, und ein Symbol steht für viele Währungen. Bevor der Import beginnt, listet BookDB jedes Symbol auf, das Ihre Bücher mit Preis tragen, mit der Anzahl der Bücher, und fragt, welche Währung es bedeutet. Ein Symbol, das ein Währungscode ist oder das eigene Symbol der Standardwährung Ihrer Bibliothek, wird für Sie beantwortet. **Importieren** bleibt nicht verfügbar, bis jedes Symbol eine Antwort hat.

Ein Preis, den Readerware als 0.00 geschrieben hat, wird als kein Preis übernommen: Readerware schreibt 0.00 in Preise, die niemand eingegeben hat. Dasselbe gilt für einen Artikelwert, Amazon-Preis oder Verkaufsrang von null. Ein Verkaufspreis von null neben einem Verkaufsdatum oder ein Artikelwert von null neben einem Bewertungsdatum bleibt erhalten, da ihn jemand eingegeben hat.

Eine vor BookDB 4.2 importierte Bibliothek zeigt möglicherweise USD neben jedem Preis und 0.00, wo kein Preis eingegeben wurde. **Extras › Wartung › Währungen** behebt beides: Dort werden alle Währungen Ihrer Preise aufgelistet, eine Währung kann in der ganzen Bibliothek durch eine andere ersetzt werden (die Beträge werden nicht umgerechnet), und die Nullpreise können geleert werden. Jede Änderung legt zuerst eine Sicherheitskopie an.

## Schritt 5 — Importfortschritt

BookDB importiert Datensätze stapelweise. Der Fortschrittsbalken zeigt, wie viele Datensätze verarbeitet wurden.

Sie können jederzeit auf **Import abbrechen** klicken. Die bereits importierten Bücher bleiben erhalten.

## Schritt 6 — Importbericht

Der abschließende Bericht zeigt:
- **Importiert** — neu hinzugefügte Bücher
- **Aktualisiert** und **Aus der Sicherung ergänzt** — Bücher, die Sie schon hatten, und was sie erhalten haben
- **Übersprungen**
- **Markiert (keine ISBN)**
- **Hinzugefügte Entleiher** und **Hinzugefügte Ausleihen** sowie die bereits in der Bibliothek vorhandenen
- **Fehler** und **Hinweise** — siehe *Was der Import Ihnen mitteilt*

Ihre Buchliste wird aktualisiert, wenn der Assistent geschlossen wird.

## Ausleihen und Entleiher

Jede Ausleihe wird mit ihrem Buch und ihrem Entleiher verknüpft übernommen, mit Ausleihdatum, Fälligkeitsdatum und Rückgabedatum. Eine Ausleihe mit Rückgabedatum wird als zurückgegeben übernommen; eine ohne ist noch ausgeliehen.

Jeder Entleiher wird mit dem übernommen, was Readerware Sie ausfüllen lässt: Vor- und Nachname, ID, Status, E-Mail, beide Telefonnummern, Fax, Organisation, beide Adresszeilen, Ort, Bundesland und Postleitzahl. Ein Entleiher, der bereits in der Bibliothek ist, wird nicht doppelt angelegt.

## Bände und Kapitel

Die Bände und Kapitel eines Buches werden mit allem übernommen, was Readerware für sie speichert: dem Titel jedes Bandes sowie Titel, Autor, Illustrator, Übersetzer, Herausgeber, Bewertung, Favorit, Leseanzahl, Kommentaren und Link jedes Kapitels. Sie sehen sie auf dem Reiter **Inhalt** im Fenster **Vollständige Details** des Buches.

Readerware gibt jedem Buch einen Standardband mit leeren Kapiteln. Diese bleiben zurück: Ein Kapitel wird nur übernommen, wenn es einen Titel, eine Person, eine Bewertung, Favorit, eine Leseanzahl, Kommentare oder einen Link hat, und ein Band nur, wenn er einen Titel oder ein solches Kapitel hat.

Ein Buch, das bereits in Ihrer Bibliothek ist und Bände hat, behält seine eigenen, und der Bericht sagt es.

## Felder

Neben den üblichen Feldern eines Buches übernimmt der Import den Strichcode, die eigene Nummer, den Zustand des Umschlags, Verkaufspreis und Verkaufsdatum, *Käufer wartet*, das Gewicht mit seiner Einheit (zum Beispiel 7,8 Unzen) und das Lexile-Niveau so, wie Readerware es geschrieben hat („710L", „AD590L"). Das Datum **Aktualisiert** eines Buches ist das Datum, an dem Readerware es zuletzt aktualisiert hat, nicht der Zeitpunkt des Imports.

## Was der Import Ihnen mitteilt

Der Import lässt nie etwas stillschweigend weg. In der Vorschau und im Bericht nennt er:
- Einen Wert, den er nicht lesen kann, etwa ein Datum, einen Preis oder eine Zahl, die keinen Sinn ergibt, mit dem Buch und dem Feld.
- Einen Wert in einer Readerware-Spalte, für die BookDB keinen Platz hat, und eine Spalte, die er nicht kennt.
- Einen Listeneintrag, etwa einen Verlag oder einen Standort, auf den ein Buch verweist, den die Sicherung aber nicht enthält.
- Eine Ausleihe, deren Buch oder Entleiher nicht übernommen wurde.

Die eigene Buchführung von Readerware (das Datensatzlayout, die Daten des letzten Laufs, die Standardrollen einer Person und der Formatstempel der Sicherung) wird absichtlich weggelassen und nicht genannt.

## Unterstützte Dateiformate

| Format | Erstellt von | Hinweise |
|--------|-------------|---------|
| ZIP | Readerware > Backup | Sicherungsarchiv mit Buchdaten und Coverbildern |
| Ordner | ZIP entpacken | Der entpackte Inhalt einer Readerware-Sicherungs-ZIP |
| Aktive Datenbank | Readerware (der `.rw4`-Ordner) | Wird direkt konvertiert — siehe *Aus einer aktiven Readerware-Datenbank importieren* weiter unten |

## Coverbilder

In das Sicherungsarchiv eingebettete Coverbilder werden automatisch importiert und dem jeweiligen Buch zugeordnet. Cover im Format **JPEG, PNG, GIF und BMP** werden unterstützt.

## Mehrere Bilder desselben Typs

Ein Buch kann mehr als ein Bild desselben Typs erhalten — Readerware speichert oft mehrere Umschlag- oder Miniaturbilder pro Buch, und diese werden möglicherweise alle als derselbe Typ importiert (zum Beispiel zwei *Vorderdeckel*-Bilder). BookDB behält jedes Bild, aber jeder Typ zeigt in der Vorschau nur eines an: das mit der niedrigsten Reihenfolge.

Solche Bücher werden in der Buchliste mit einem **!**-Abzeichen auf dem Miniaturbild gekennzeichnet ("Doppelte Bildtypen — prüfe den Reiter Bilder").

Um das zu bereinigen, öffnen Sie das Buch zur Bearbeitung und wechseln Sie zum Reiter **Bilder**. Sobald ein Typ zwei oder mehr Bilder enthält, erscheint der Abschnitt **Alle Bilder verwalten**, der jedes Bild auflistet. Für jedes Bild können Sie:

- **Einem anderen Bildtyp zuweisen** — zum Beispiel einen zweiten *Vorderdeckel* in *Rückseite* oder *Buchrücken* umwandeln.
- **Innerhalb des Typs nach oben oder unten verschieben** — das oberste Bild (mit der niedrigsten Reihenfolge) wird zur Vorschau dieses Typs.
- **Das Bild entfernen**.

Speichern Sie das Buch, um Ihre Änderungen zu übernehmen. Sobald jeder Typ höchstens ein Bild enthält, verschwindet das **!**-Abzeichen.

## Aus einer aktiven Readerware-Datenbank importieren

Wenn Sie keine Sicherung haben, aber noch Ihre aktive Readerware-Datenbank (den `.rw4`-Ordner, z. B. `MyBooks.rw4`), kann BookDB sie direkt lesen:

1. Öffnen Sie **Datei > Readerware-Datenbank importieren…**.
2. Klicken Sie auf **Durchsuchen** und wählen Sie Ihren `.rw4`-Datenbankordner.
3. Klicken Sie auf **Konvertieren**. BookDB kopiert die Datenbank zuerst — Ihr Original wird nie geöffnet oder verändert — und konvertiert sie in einen Sicherungsordner.
4. Klicken Sie nach Abschluss der Konvertierung auf **Importassistent öffnen**, um mit denselben oben beschriebenen Schritten fortzufahren. Ausleihen und Entleiher werden wie aus einer Sicherung übernommen.

Dies erfordert eine einmalige Einrichtung: Legen Sie den HSQLDB- und Java-Tool-Ordner unter **Einstellungen > Import** fest. Dieser Ordner muss `jre\bin\java.exe` und `lib\hsqldb.jar` enthalten.

### Unterstützte Readerware-Version

Diese Funktion unterstützt **Readerware 4**-Datenbanken — das `DBCATALOG40`-Format, gespeichert als HSQLDB-1.8.x-Datenbank. Titel- und Miniaturbilder im Format **JPEG, PNG, GIF oder BMP** werden importiert.

## Fehlerbehebung

**„Das ist keine Readerware-Sicherung"** — Die Datei oder der Ordner enthält keine Readerware-Buchdatei. Wählen Sie die ZIP-Datei der Sicherung oder den Ordner, in den sie entpackt wurde, erstellt mit der Sicherungsfunktion von Readerware und nicht mit einem Export.

**Unleserliche Zeichen in der Vorschau** — BookDB verarbeitet die Zeichenkodierung von Readerware selbst. Wenn Titel trotzdem falsch aussehen, ist die Sicherung möglicherweise beschädigt — versuchen Sie, eine neue Sicherung in Readerware zu erstellen.

**Viele Bücher bereits in der Bibliothek** — Wenn Sie diese Sicherung bereits importiert oder einige ihrer Bücher über die ISBN-Suche hinzugefügt haben, werden sie gefunden und nicht erneut hinzugefügt. Wählen Sie **Fehlendes ergänzen**, um alles zu behalten, was Sie bearbeitet haben, oder **Nur neue Bücher hinzufügen**, um diese Bücher unverändert zu lassen.
