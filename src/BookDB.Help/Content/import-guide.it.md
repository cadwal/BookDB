# Guida all'importazione

BookDB può importare la tua raccolta di libri esistente da un backup di Readerware — il file zip del backup stesso oppure la cartella di backup estratta. I tuoi libri arrivano con le copertine, i contributori, le categorie, i prestiti e i prestatori, e con i loro volumi e capitoli.

## Flusso della procedura guidata di importazione

1. **Seleziona file di backup** — Scegli uno zip di backup o una cartella estratta, e la raccolta in cui importare
2. **Anteprima importazione** — Vedi cosa contiene il backup prima che venga scritto qualcosa
3. **Libri già nella libreria** — Scegli cosa succede ai libri che hai già (mostrato solo quando ce ne sono)
4. **Conferma importazione** — Controlla il riepilogo e rispondi alle domande sulle valute
5. **Importazione in corso** — Segui l'avanzamento mentre i record vengono importati
6. **Importazione completata** — Esamina il risultato

## Istruzioni passo per passo

## Passaggio 1 — Seleziona un file

Apri la procedura guidata di importazione da **File > Importa backup di Readerware…**.

Fai clic su **Sfoglia per il file zip di backup…** o **Seleziona cartella di backup…** e scegli uno dei seguenti:
- Uno **zip di backup** di Readerware (.zip) — un archivio di backup creato con la funzione *Backup* di Readerware
- Una **cartella di backup** di Readerware — il contenuto estratto di tale zip

Scegli la **raccolta** in cui vanno i nuovi libri, oppure scrivi un nome e fai clic su **Crea** per crearne una nuova.

Fai clic su **Avanti** per vedere l'anteprima.

## Passaggio 2 — Anteprima

Prima di scrivere qualsiasi cosa, BookDB legge il backup e mostra:
- **Record totali** — quanti libri sono stati trovati
- **Con ISBN** e **Senza ISBN**
- **Già nella libreria** — libri che hai già (vedi il passaggio 3)
- **Con copertine**
- **Prestiti** e **Prestatori** — quanti verranno importati
- **Righe di esempio** — libri del backup, con titolo, autore, ISBN e copertina

Tutto ciò che nel backup non può arrivare così com'è stato scritto viene segnalato nell'anteprima: fai clic sulla riga per vedere i dettagli. Vedi *Cosa ti dice l'importazione* più sotto.

Nessun dato viene importato finché non fai clic su **Importa** nel passaggio di conferma.

## Passaggio 3 — Libri già nella libreria

Un libro del backup è già nella tua libreria quando ha lo stesso ISBN di uno dei tuoi. Un libro senza ISBN, o di cui hai corretto o aggiunto l'ISBN dopo averlo importato, viene riconosciuto dal titolo e dal giorno in cui è stato inserito. Importare due volte lo stesso backup quindi non aggiunge nulla due volte.

Questo passaggio compare solo quando alcuni libri sono già presenti. Scegli cosa succede a quei libri:

- **Completa ciò che manca** (l'impostazione predefinita) — ogni campo vuoto viene riempito dal backup, e così ogni elenco di cui il libro non ha nessun elemento: contributori, categorie, immagini di un tipo che gli manca, volumi e capitoli, e prestiti. Nulla di ciò che hai compilato o modificato viene sovrascritto. Il passaggio elenca, libro per libro, ogni campo che verrà riempito e il suo valore, prima che venga scritto qualcosa.
- **Aggiungi solo i libri nuovi** — questi libri restano come sono. I loro prestiti vengono comunque importati.
- **Sovrascrivi con i valori del backup** — ogni valore contenuto nel backup sostituisce quello della libreria.

La tua scelta viene ricordata per la prossima importazione. Puoi impostarla anche in **Impostazioni > Importa**, alla voce *Libri già nella libreria*.

È così che una libreria importata con una versione precedente di BookDB riceve ciò che questa versione importa: importa di nuovo lo stesso backup e completa ciò che manca.

## Passaggio 4 — Conferma

Il passaggio di conferma mostra il riepilogo e i libri che verranno aggiunti. Fai clic su **Importa** per iniziare.

## Valute

Readerware salva con ogni libro un simbolo di valuta, come `$` o `kr`, non la valuta stessa, e un simbolo indica molte valute. Prima che l'importazione inizi, BookDB elenca ogni simbolo che i tuoi libri con prezzo riportano, con quanti libri lo riportano, e chiede quale valuta significa. Un simbolo che è un codice di valuta, o che è il simbolo della valuta predefinita della tua libreria, riceve la risposta automaticamente. **Importa** resta non disponibile finché ogni simbolo non ha una risposta.

Un prezzo che Readerware ha scritto come 0.00 arriva come nessun prezzo: Readerware scrive 0.00 nei prezzi che nessuno ha inserito. Lo stesso vale per un valore dell'esemplare, un prezzo Amazon o una classifica vendite pari a zero. Un prezzo di vendita pari a zero accanto a una data di vendita, o un valore dell'esemplare pari a zero accanto a una data di valutazione, viene mantenuto, perché qualcuno lo ha inserito.

Una libreria importata prima di BookDB 4.2 può mostrare USD accanto a ogni prezzo, e 0.00 dove non è stato inserito alcun prezzo. **Strumenti › Manutenzione › Valute** risolve entrambe le cose: elenca ogni valuta dei tuoi prezzi, cambia una valuta con un'altra in tutta la libreria (gli importi non vengono convertiti) e cancella i prezzi a zero. Ogni modifica crea prima una copia di sicurezza.

## Passaggio 5 — Avanzamento dell'importazione

BookDB importa i record a blocchi. La barra di avanzamento mostra quanti record sono stati elaborati.

Puoi fare clic su **Annulla importazione** in qualsiasi momento. I libri già importati vengono conservati.

## Passaggio 6 — Rapporto di importazione

Il rapporto finale mostra:
- **Importati** — i nuovi libri aggiunti
- **Aggiornati** e **Completato dal backup** — i libri che avevi già, e cosa hanno ricevuto
- **Ignorati**
- **Segnalati (nessun ISBN)**
- **Prestatori aggiunti** e **Prestiti aggiunti**, e quelli già presenti nella libreria
- **Errori** e **Note** — vedi *Cosa ti dice l'importazione*

L'elenco dei libri si aggiorna alla chiusura della procedura guidata.

## Prestiti e prestatori

Ogni prestito arriva collegato al suo libro e al suo prestatore, con la data del prestito, la data di scadenza e la data di restituzione. Un prestito con una data di restituzione arriva come restituito; uno senza è ancora in prestito.

Ogni prestatore arriva con ciò che Readerware ti permette di compilare: nome e cognome, ID, stato, e-mail, entrambi i telefoni, fax, organizzazione, entrambe le righe dell'indirizzo, città, provincia o stato e codice postale. Un prestatore già presente nella libreria non viene aggiunto due volte.

## Volumi e capitoli

I volumi e i capitoli di un libro arrivano con tutto ciò che Readerware conserva di loro: il titolo di ogni volume, e il titolo, l'autore, l'illustratore, il traduttore, il curatore, la valutazione, il preferito, il numero di letture, i commenti e il link di ogni capitolo. Li vedi nella scheda **Contenuto** della finestra **Dettagli completi** del libro.

Readerware dà a ogni libro un volume predefinito con capitoli vuoti. Questi vengono lasciati indietro: un capitolo arriva solo se ha un titolo, una persona, una valutazione, il preferito, un numero di letture, commenti o un link, e un volume solo se ha un titolo o un capitolo del genere.

Un libro già nella tua libreria che ha dei volumi mantiene i propri, e il rapporto lo indica.

## Campi

Oltre ai campi abituali del libro, l'importazione porta il codice a barre, il numero personale, la condizione della copertina, il prezzo e la data di vendita, *acquirente in attesa*, il peso con la sua unità (ad esempio 7,8 once) e il livello Lexile così come Readerware lo ha scritto ("710L", "AD590L"). La data **Aggiornato** di un libro è la data in cui Readerware lo ha aggiornato l'ultima volta, non l'ora dell'importazione.

## Cosa ti dice l'importazione

L'importazione non scarta mai nulla in silenzio. Nell'anteprima e nel rapporto segnala:
- Un valore che non riesce a leggere, come una data, un prezzo o un numero senza senso, con il libro e il campo.
- Un valore in una colonna di Readerware per cui BookDB non ha posto, e una colonna che non conosce.
- Una voce di elenco, come un editore o una posizione, a cui un libro fa riferimento ma che il backup non contiene.
- Un prestito il cui libro o prestatore non è stato importato.

La contabilità interna di Readerware (la struttura dei record, le date dell'ultima esecuzione, i ruoli predefiniti di una persona e il marcatore di formato del backup) viene lasciata fuori di proposito e non è segnalata.

## Formati di file supportati

| Formato | Creato da | Note |
|---------|-----------|------|
| Zip | Readerware > Backup | Archivio di backup con i dati dei libri e le immagini di copertina |
| Cartella | Estrarre lo zip | Il contenuto estratto di uno zip di backup di Readerware |
| Database attivo | Readerware (la cartella `.rw4`) | Convertito al volo — vedi *Importare da un database Readerware attivo* più sotto |

## Immagini di copertina

Le immagini di copertina incluse nell'archivio di backup vengono importate automaticamente e associate a ciascun libro. Sono supportate le copertine **JPEG, PNG, GIF e BMP**.

## Più immagini dello stesso tipo

Un libro può ritrovarsi con più di un'immagine dello stesso tipo — Readerware spesso memorizza diverse immagini di copertina o miniatura per libro, e potrebbero essere importate tutte come lo stesso tipo (ad esempio, due immagini *Prima di copertina*). BookDB conserva ogni immagine, ma ogni tipo ne mostra solo una nell'anteprima: quella con l'ordine più basso.

Questi libri sono contrassegnati nell'elenco con un indicatore **!** sulla miniatura ("Tipi di immagine duplicati — controlla la scheda Immagini").

Per sistemarli, apri il libro in modifica e vai alla scheda **Immagini**. Quando un tipo contiene due o più immagini, compare la sezione **Gestisci tutte le immagini**, che elenca ogni immagine. Per ciascuna puoi:

- **Riassegnarla a un tipo di immagine diverso** — ad esempio, cambiare una seconda *Prima di copertina* in *Quarta di copertina* o *Dorso*.
- **Spostarla su o giù all'interno del tipo** — l'immagine in alto (con l'ordine più basso) diventa l'anteprima di quel tipo.
- **Rimuovere l'immagine**.

Salva il libro per mantenere le modifiche. Quando ogni tipo contiene al massimo un'immagine, l'indicatore **!** scompare.

## Importare da un database Readerware attivo

Se non hai un backup ma disponi ancora del tuo database Readerware attivo (la cartella `.rw4`, ad es. `MyBooks.rw4`), BookDB può leggerlo direttamente:

1. Apri **File > Importa database di Readerware…**.
2. Fai clic su **Sfoglia** e seleziona la cartella del database `.rw4`.
3. Fai clic su **Converti**. BookDB copia prima il database — l'originale non viene mai aperto né modificato — e lo converte in una cartella di backup.
4. Al termine della conversione, fai clic su **Apri la procedura guidata di importazione** per proseguire con gli stessi passaggi descritti sopra. Prestiti e prestatori arrivano come da un backup.

Ciò richiede una configurazione una tantum: imposta la cartella degli strumenti HSQLDB + Java in **Impostazioni > Importa**. Tale cartella deve contenere `jre\bin\java.exe` e `lib\hsqldb.jar`.

### Versione di Readerware supportata

Questa funzione supporta i database di **Readerware 4** — il formato `DBCATALOG40`, archiviato come database HSQLDB 1.8.x. Vengono importate le immagini di copertina e miniatura in formato **JPEG, PNG, GIF o BMP**.

## Risoluzione dei problemi

**"Questo non è un backup di Readerware"** — Il file o la cartella non contiene il file dei libri di Readerware. Scegli il file zip del backup, o la cartella in cui è stato estratto, creato con la funzione di backup di Readerware e non con un'esportazione.

**Caratteri illeggibili nell'anteprima** — BookDB gestisce da sé la codifica dei caratteri di Readerware. Se i titoli appaiono ancora errati, il backup potrebbe essere danneggiato — prova a creare un nuovo backup da Readerware.

**Molti libri già nella libreria** — Se hai già importato questo backup, o aggiunto alcuni dei suoi libri tramite ricerca ISBN, vengono trovati e non aggiunti di nuovo. Scegli **Completa ciò che manca** per mantenere tutto ciò che hai modificato, oppure **Aggiungi solo i libri nuovi** per lasciare intatti quei libri.
