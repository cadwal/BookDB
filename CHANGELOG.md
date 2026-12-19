# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/semver-spec/semver-spec.html).

## [Unreleased]

## [4.2.1] - 2026-12-19

**BookDB is on the Microsoft Store.** On Windows you can now install it from the [Microsoft Store](https://apps.microsoft.com/detail/9MZHP1JPZT8H), with a Start menu entry, a desktop shortcut and updates from the Store, and no terminal or runtime to install first. The Store version needs Windows 11; on Windows 10, use winget or a zip file. A Store install opens the same library and settings as a winget or zip install, so you can switch between them. Its desktop shortcut has the name the winget and zip builds use, `BookDB.lnk`, so installing from the Store replaces a shortcut made earlier from **Settings → Application access**, and uninstalling the Store app removes it. To get it back for a winget or zip install, use that button again. winget, the zip files, the AppImages and the DMGs are unchanged.

**Readerware's *Full* display, tested at last.** I never used Readerware's *Full* display myself, so the fields that only it shows (subtitle, translator, illustrator, editor, dimensions, reading level and Lexile level) had never been tested against a real Readerware library before this release. 4.2 checks every column of a Readerware backup against a recorded test library, and brings across what earlier versions left behind or lost without a word: barcodes, user numbers, cover condition, sale details, signed copies, weights with their units, Lexile levels such as `710L`, the titles and contents of volumes and chapters, and your borrowers and loans. A value that still cannot be read is now named in the import report instead of disappearing.

**What became of 4.1.** 4.0's notes promised the companion on Google Play in 4.1. 4.1 became an internal engineering release, never published on its own, and its work ships here: the companion is built for Google Play, its listing is approved, and from this release on every version goes to Play's closed test.

**There is no 4.2.0.** It was built but never released: a fault in a release check kept the Linux packages out. 4.2.1 is the same BookDB with every package in place.

**Still wanted: twelve testers, to get the companion onto Google Play.** Google lists an app from a personal developer account only after twelve people have been in its closed test for fourteen days in a row, and nobody has volunteered yet. If you have an Android phone and already run BookDB on a computer, helping is about ten minutes of work and then two weeks of forgetting about it. What it involves, and how to volunteer: [https://github.com/cadwal/BookDB/issues/1](https://github.com/cadwal/BookDB/issues/1)

**The companion from Play or from this page.** The APK on this release and the companion from Play are the same app, signed with the same key. But Play may refuse to update a copy it did not install: if you installed the APK by hand and then join the test, Play may ask you to uninstall it first, which means pairing the phone again. Nothing is wrong if it does.

### Added
- **The Microsoft Store**, as above. A Store install knows where it came from: it makes no update check of its own, since it is updated through the Microsoft Store, and the companion uses the Store package's port, 7443, which the package opens in the Windows firewall.
- **Borrowers and loans come across from a Readerware backup**, and the import preview and report count them.
- **More of a Readerware book comes across:** barcode, user number, cover condition, sale price, sale date and *buyer waiting*, signed copies, the date Readerware last changed the book, weight with its unit, and the Lexile level exactly as Readerware wrote it. The editor has fields for the barcode and user number (*Additional Info*), cover condition (*Details*) and sale (*Acquisition*), and a weight unit beside the weight.
- **Volumes and chapters keep what Readerware kept for them:** a volume's title, and a chapter's title, people, rating, favourite, read count, comments and link. **Full Details** has a read-only **Contents** tab that shows them.
- **Every Readerware column is accounted for.** The import knows each column of each Readerware file as brought across or deliberately left out, and names any value it cannot place: an unreadable date, price, number or yes/no; a malformed record in any file; a volume, chapter, image or person row that names no book; a person, publisher, category or other list entry that does not exist in the backup; a column it has never seen.
- **Re-importing a Readerware backup can fill in what is missing** in books already in your library: empty fields, and the people, categories, images, volumes, chapters and loans a book has none of. Nothing you have filled in or changed is overwritten, and the preview lists what will be filled before anything is written. **This is how the import fixes above reach a library you imported with an earlier version.** A book without an ISBN is recognised by its title and the day it was added, so it is not added twice.
- **Quick search finds books by their people, series and publisher**, not only by the book's own text: searching for an author's surname finds their books, chapters included, on every database BookDB supports.
- **Add a copy.** When you add an ISBN that is already in your library, *Add a copy* adds another copy of the book, in place of the old *Add as new*, which could not work.
- **Tools → Maintenance → Normalize text** brings every text in the library to one Unicode form, so two spellings that look identical are no longer two authors, publishers or titles. It takes a safety backup first and names anything it could not merge.
- **The person cleanup offers people with exactly the same name** as suspected duplicates.
- **A batch from the phone names the books no source could identify.** When a batch sent from the phone ends with books it could not identify, the desktop lists them, without taking focus from what you are doing.
- **A companion log at both ends, off by default.** **Tools → Maintenance → Diagnostics** on the desktop, and **Settings → Diagnostics** on the phone, record how the two find and reach each other, to help when pairing or connecting fails. The phone can share its log. Neither log records your books, a certificate, a key or the pairing code.
- **On the phone, tap an author** on a book's page to list that person's books.
- **On the phone, an ABC/123 button** switches the ISBN field between the number pad and the full keyboard, so an ISBN-10 ending in X can be typed.
- **The phone shows its licence and the open-source notices** under **Settings → Open source licenses**. Every desktop package carries `LICENSE` and the third-party notices too, each licence text once.
- **The update check can be turned off**, in **Settings → General**.
- **Prices carry a currency code.** Each price's currency is an ISO 4217 code (SEK, USD, AUD …), typed or picked from a list, and **Settings → General** sets the library's default currency, which a new price takes. **Tools → Maintenance → Currencies** lists every currency your prices carry, changes one to another across the library without converting the amounts, and clears the zero prices, item values and sales ranks an earlier import kept. Each change takes a safety backup first. A price is shown with its currency's own decimals: 12,50 kronor, 1200 yen.
- **A new icon** on the desktop.

### Changed
- **An upgrade copies your library first.** Before BookDB upgrades a SQLite library to a new version's format, it copies the library to the `maintenance-backups` folder beside its settings. If an upgrade fails, BookDB says so, names the copy and stops, instead of opening a half-upgraded library. The five latest copies are kept.
- **The safety backup taken before a repair is kept where it is safe.** **Tools → Maintenance → Optimize & repair** always copies your library first, but that copy used to go into the system's temporary folder, which disk cleaners are entitled to empty, and every repair added another. The copies now go to the same `maintenance-backups` folder, and the five most recent are kept. Copies made by earlier versions stay where they were, in a `bookdb-maintenance` folder in your temporary folder, and can be deleted by hand once you no longer want them.
- **Manual and automatic backups keep separate folders**, so choosing a folder for one no longer moves the other.
- **Text is stored in one Unicode form**, whatever produced it, so a search for a name finds it however it was typed or imported. A restored or moved library keeps its text as it was; **Normalize text** brings it to the same form.
- **Readerware's empty default volumes are gone.** Readerware gave every book a volume whether it had one or not. An upgraded library drops each volume with no title and no chapter that holds anything, and the import no longer creates them. A volume or chapter with anything in it stays.
- **A book has one main cover**, and duplicating a book copies every field, and its volumes and chapters, except what makes the original itself (its identifiers, its history and the stored lookup record).
- **Messages read naturally in every language.** Counts take the language's plural form (*1 book*, *2 books*, and each language's own rules), the import's warnings and errors are translated, and the desktop's screen-reader names are translated too.
- **Lookups name BookDB.** Requests to Google Books, Open Library, LIBRIS and isbnsearch.org, and the update check, identify themselves as BookDB with a link to its home page. They send nothing about you or your library.
- **The phone tells its four answers apart:** *not checked*, *not found*, *no answer in time* and *computer unreachable*, and the lookup's answer stays on the book's page while you photograph it.
- **The phone works on your home network, or through a VPN into it**, and its help and messages now say so.
- **Every photo the phone sends is fitted to one frame first**, so a large photo no longer stops its book from being sent.

### Fixed
- A crash on the desktop's user-interface thread no longer leaves the app running without a log. BookDB keeps running if it can, says where the log is, and the crash note is in your language; a crash during startup ends the process instead of leaving a window-less BookDB behind.
- A failed startup or upgrade no longer leaves a BookDB process running that stops the next start.
- A restart from Settings now closes the library in order, as quitting does. Like quitting, it asks about unsaved edits and a running batch, which it used to drop without a word; so do a restore and a library move, before they begin.
- **Overwrite** works when a backup of the same name exists: it always failed. And a backup that fails or is cut short no longer leaves a broken file that looks like a backup.
- The safety copy BookDB takes before a repair, a restore or a library move no longer counts as your backup: the automatic backup when you quit could be skipped after one.
- A failed save no longer closes **Full Details**, and no longer lets the detail panel go on to the next book: your edits stay, with a message saying what happened.
- When a book cannot be saved because another book has its ISBN, or because two of its images were given one type, the message says so. *Discard* after a failed save goes back to the book as it is in the library, and not to the edits that were never saved.
- Editing a book in the detail panel shows its format, language, condition, status, owner and every other choice from a list. When the book shared a value with the last one you edited there, that box was blank, though **Full Details** showed it and saving kept it. A purchase place no longer goes blank when **Manage Lookups** changes a list during an edit.
- The book editor no longer opens when the lists it needs cannot be read from the database. It opened without them, and saving then removed the book's categories.
- Saving a book no longer rewrites its series number: `01` became 1 and `(2)` became -2, and a book with a very large number could not be opened in **Full Details**.
- On a PostgreSQL or MySQL library, books that share the value the list is sorted by, such as one title or one author, no longer show up twice in the book list while others are left out.
- In the book list, a book with several authors sorts by the first of them and lists them in their order.
- Merging a category into one that holds very many books no longer fails.
- Clicking quickly from book to book, or from field to field in the bulk edit, always shows the last one chosen. On a slow connection an earlier one could arrive late and take its place. A bulk edit that fails now says so.
- In the book editor, a date that cannot be read no longer erases the stored date, and a number that cannot be read is no longer dropped without a word: the box says so, and the book is saved once it is corrected. Dates are written year first, as they are shown (`2024-05-31`), and `12,5` typed in English is no longer taken for 125.
- Replacing a book's cover replaces the cover you see. With several images on a book, it could delete another picture, or fail to save; and the old cover is no longer lost when you give it another type and add a new cover in the same edit.
- Saving a book no longer moves its credit to another person with exactly the same name.
- On SQLite, a new book by someone whose name has a capital such as Å, Ö or É is credited to the person already in your library. Every such book used to add the person again, and **Data Cleanup** offers the people it doubled as suspected duplicates. The borrower search finds these names too.
- In the person cleanup, a name that holds several people is split as a whole or not at all. Unchecking one of them used to delete that person's credit from every book.
- Merging two people keeps more: the biography, dates, places and website the kept person lacks are filled in from the other, where they used to be deleted, and the panel shows each differing value that will go. The person cleanup says when a split deletes such details.
- A person merge or cleanup that fails says so in its panel, where nothing was shown, and the list shows what was changed before it failed.
- On MySQL and MariaDB, a price or weight keeps all its decimals, where a price was rounded to two and a weight to three.
- **Tools → Maintenance** runs one action at a time, whichever tab it is on, and stays open until it ends.
- A book left open for editing no longer undoes a merge, a person cleanup, **Normalize text** or a currency change when it is saved. BookDB asks about unsaved edits and closes the book editors first; if you choose to keep editing, the change is not made.
- Moving a library back to this computer says so when the local library cannot be read. It used to be taken for empty, and replaced without a question or a backup of its own.
- Deleting books works in a library on PostgreSQL, MySQL or MariaDB, where it failed every time.
- Adding a book by its ISBN no longer opens the batch review on the same book beside its own dialog.
- One book that cannot be reviewed or looked up no longer stops the rest of the batch.
- **Re-catalog All** re-catalogs every book in the view, not only the ones scrolled into sight.
- Merging or deleting a person, publisher, series or other list entry no longer leaves the filter on a name that is gone: after a merge the filter moves to the name you kept. The book list shows the books and names as they are after a merge, a rename or a cleanup.
- A collection created while importing from Readerware is listed and selected in the main window, so the imported books show at once. A new library used to say that it was empty after such an import, until the next start.
- Changing the language from Swedish no longer hides the books that are in no collection.
- **Move to Collection** lists the collections as they are after a change in **Manage Lookups**, where one merged or deleted stayed until the next start. It no longer shows a check mark on a collection the books were not moved to.
- A book's number in the list no longer turns to 0 when the book is changed.
- When BookDB asks two things in a row, such as about unsaved edits in the detail panel and in **Full Details**, the second question stays in front. It could end up behind another window, and BookDB seemed to have stopped.
- The loans list sorts by *Loaned to*, and lists a book with two copies out on loan instead of failing.
- The Readerware import preview counts what the import will match, and lists what it will add.
- The Readerware import brings each book across whole or not at all. A book that failed partway could stay in the library without its categories or covers, while the report said it had failed.
- A Readerware backup with the same ISBN on two books names the second in the preview and the report. A library holds one book for each ISBN, and the second used to disappear without a word.
- On MySQL and MariaDB, the Readerware import no longer fails books whose publisher, series or other list name differs from another only in its accents.
- On a computer set to Portuguese, BookDB starts in Portuguese the first time, Brazilian or European, where it started in English. And when BookDB has taken its language from the computer, saving the settings no longer turns it to English at the next start.
- Each database engine keeps its own stored password, so a PostgreSQL and a MySQL server with the same user and host no longer overwrite each other's.
- On MySQL and MariaDB, maintenance checks and repairs one table at a time, and tells a check cut off by its time limit apart from a damaged table.
- LIBRIS records whose publisher, date or authors arrive as a list are read instead of failing, with every author.
- The Readerware import no longer marks every price as US dollars ([#2](https://github.com/cadwal/BookDB/issues/2)). Readerware stores a symbol such as `$`, which stands for many currencies, so the import asks what each symbol in your backup means, and answers on its own only when the symbol is a code or your default currency's own symbol. A price Readerware wrote as 0.00 comes across as no price, and so does a zero item value, Amazon price or sales rank. A library imported before 4.2 is fixed in **Tools → Maintenance → Currencies**: change `USD` to the currency you used, and clear the zero prices.
- On the phone: a product barcode (UPC, or an EAN that is not an ISBN) is refused instead of taken for an ISBN, and a typed number that cannot be one is told what an ISBN looks like; the keyboard follows the ISBN field's ABC/123 switch and comes up on the pairing page; a pairing attempt to a computer that never answers ends within seconds; a working connection no longer flickers to *Reconnecting* every 20 seconds; and the phone waits long enough for the computer's lookup.
- The phone's barcode scanner, Google's ML Kit, can no longer send its usage statistics to Google: the phone has nowhere to send them, so they stay on the phone. The scanner that photographs covers is part of Google Play services, where BookDB cannot do the same; the privacy policy now says what it may report. Your photos are not part of it.
- **Opening the phone app from its icon while it was already running could crash it**, losing a book you were still adding. It now returns to the screen you left.

### Behind the scenes
- **The code was reorganised by what it does.** Four major versions had grown on a layout drawn for the first, so every project was regrouped into folders by feature (library, cataloguing, import, loans, lookups, settings, the companion and the rest), large files holding many types were split, and the tests now mirror the code they test. Tests guard the new shape: each file's place matches its name, and a file holds what its name says. Code that nothing used any more was removed along the way. Nothing about how BookDB works changed; it is easier to find one's way around, for the next fix and for anyone who wants to contribute.
- **Old notes mined for bugs.** Every earlier version's working notes and debugging records were re-read, item by item, for anything noticed and never fixed. Several of the fixes above were found that way.
- **A recorded Readerware library.** The import is tested against a Readerware backup with borrowers, loans, volumes, chapters and images, and against a list of every column of every Readerware file, so a column the import does not handle fails a test.
- **Every release goes to the Microsoft Store** from the same build that makes the other packages, as the companion already goes to Google Play.
- **The database tests run against real PostgreSQL, MySQL and MariaDB servers**, faster than before, so a change that works on SQLite and breaks on a server is caught before release.

## [4.0.1] - 2026-09-06

**Twelve testers wanted — to get the BookDB companion app onto Google Play.** Google will not let a personal developer account list an app until twelve people have been opted into a closed test for fourteen straight days. If you have an Android phone and already run BookDB on a computer, helping is about ten minutes of work and then two weeks of forgetting about it. The app is already released and installable as an APK, and will stay that way — this is a distribution formality, not a beta of something unfinished. What it involves, and how to volunteer: [https://github.com/cadwal/BookDB/issues/1](https://github.com/cadwal/BookDB/issues/1)

### Fixed
- **Installing on Windows now brings the whole runtime BookDB needs.** 4.0 added the companion service, which needs the ASP.NET Core runtime alongside the base .NET runtime, but the winget package asked for only the base one — so a machine without the rest was left to be prompted for it on first launch. Nothing about the app itself has changed: if BookDB already starts for you, there is nothing here you need.

## [4.0.0] - 2026-08-30

### Added
- **BookDB Companion — an Android app that catalogues with your phone's camera.** Scan a book's barcode, photograph its cover, and build up a batch of books on the phone; send the batch to your computer and BookDB puts each one through the same lookup and review you get when adding by hand. Works on phones and tablets running Android 8.0 or newer.
- **Pairing by QR code, over your own network.** Turn the companion on in **Settings → Companion**, then show the phone a pairing code from **Maintenance → Devices**. The phone finds your computer on the network by itself. The link between them is encrypted and each end checks the other's certificate, so another device on the network cannot pose as your phone or your computer. Paired phones are listed, and any of them can be revoked.
- **Nothing leaves your network.** The phone talks to your computer directly. There is no BookDB account, no cloud service, and no telemetry. The companion is **off until you turn it on**, so no port is opened and no firewall prompt appears until you ask for it.
- **Browse your library from the phone.** A read-only view of the whole library with covers, details and search, while the phone is on the same network as your computer — at home, or through a VPN into it.
- **Cover grid view on the desktop.** See the library as a wall of covers instead of a grid of rows, and switch back whenever you like.
- **ISBN checksum indicator.** While you type an ISBN, BookDB tells you whether it can be a real one — a mistyped digit shows up immediately instead of becoming a failed lookup.
- **A Companion help topic**, in all nine languages, covering pairing, the firewall, and what to do when the phone cannot find the computer.
- **The Android companion installs by hand.** Download the APK from this release and allow your browser or file manager to install it once. This release is for you if you are comfortable installing an app that way, or if your device has no Play Store at all — hand-installing stays possible either way. A Play Store listing, for everyone who would rather just tap Install, is coming in 4.1.

### Changed
- **Nothing changes on the desktop unless you want the phone.** The 4.0 number marks the new companion app, not a change to how BookDB works on your computer: the companion stays off until you turn it on, and everything else is where you left it.

## [3.1.0] - 2026-07-22

### Added
- **Guided book adding.** Adding a book now starts with the ISBN: BookDB looks it up across your enabled sources and walks you through a short confirm step — pick the best value for each field, tidy up the authors, choose the collection — instead of dropping you straight into the full multi-tab editor. Manual entry is still one click away, and picks up the ISBN you already typed.
- **Author type-ahead everywhere.** When you type an author — adding a book, in the lookup review, or on the Contributors tab — BookDB suggests people already in your library and reuses them, matching either "First Last" or "Last, First" and ignoring case, so you stop accidentally creating duplicate authors.
- **Getting started help.** A new **Help → Getting started** topic introduces the basics for new users, in all nine languages.
- **Guided empty state.** An empty library now opens to a guided start screen (add your first book, import an existing catalog, or connect to a shared database) instead of a bare grid.
- **Uncategorized filter.** The collection sidebar has an **Uncategorized** entry that shows books not in any collection, so orphaned books are always findable — select it on its own to isolate them and bulk **Move to collection**.
- **Richer statistics.** The Statistics window is now charts backed by a tables view, adding **library growth over time** and **top authors** alongside the existing breakdowns.
- **Weekly update check.** BookDB quietly checks about once a week whether a newer version is available and shows a small indicator in the status bar; clicking it explains how to update for the way you installed it. It only reads the public release list — no telemetry, no account.
- **Persistent cleanup dismissals.** In the person data-cleanup panel, dismissing a suggested rename, split, or duplicate now sticks — it won't reappear on the next scan unless the underlying names change.
- **Optional Google Books API key.** You can add your own Google Books API key in Settings to move lookups onto your own quota. It's optional; BookDB works without one.

### Changed
- **Every book belongs to a collection.** New books are always filed into a collection — the one you're viewing, or a sensible default — and the old "No collection" option is gone, so nothing silently ends up uncategorized. Any existing uncategorized books stay visible through the new Uncategorized filter.
- **Live theme switching.** Changing the colour theme in Settings now takes effect immediately, with no restart.
- **Faster, clearer cataloguing.** The lookup review opens right away instead of waiting on every source's cover to download: covers already fetched during the lookup appear at once, and the rest stream in with a loading indicator while the dialog is open. The status bar shows how many books are queued for review or have failed, and a failed lookup now says why — no results, rate-limited, offline, or all sources disabled — instead of a bare "failed". When a source is rate-limited or has no record, the review tells you, so you know some data may be worth a retry.

### Fixed
- Deleting a book that had ever been loaned no longer fails; its loan history is removed with it, with a clear warning when the book is currently on loan.
- Checking a book in or out from the list now refreshes an open detail or edit view instead of leaving it showing stale loan status.
- A book action that fails (delete, import, move, and the like) now shows an error instead of silently doing nothing.

## [3.0.0] - 2026-07-17

### Changed
- **New UI framework generation.** BookDB now runs on Avalonia 12, the latest major version of its cross-platform UI toolkit, with an updated graphics stack (SkiaSharp 3). This platform upgrade is what the 3.0 version number marks; the app is meant to look and behave the same as before, on all platforms.
- **Statistics chart.** The books-per-year chart is now drawn with ScottPlot, replacing the previous charting library, and follows the active theme's colours.
- **Cover previews load when you need them.** Hovering a cover in the book list now fetches the full-size preview on demand instead of loading every cover up front, and the preview appears beside the thumbnail. With a library on a remote server, the first hover on a book may take a moment; after that it is instant.

### Fixed
- BookDB no longer consumes CPU while sitting idle — a hidden progress indicator kept the renderer busy even when nothing was happening.
- Memory use with a large library is dramatically lower: the book list no longer keeps a decoded full-size cover image in memory for every book (a ~1000-book library with covers previously held on the order of a gigabyte; now it doesn't).
- Importing from Readerware (backup file or live database) and restoring a CSV archive no longer hold every cover image in memory at once — covers are now processed and released one batch at a time, so large libraries import and restore in steady memory.
- Restoring a backup into the same folder a second time no longer fails with "file already exists": the safety backup taken before a restore now gets a dated, auto-suffixed name, the same scheme manual backups use.
- Restoring a SQLite file backup on macOS failed with a "file in use" error. The restore now closes the database's open connections — and clears leftover write-ahead-log files — before replacing the library, on every platform.

## [2.3.0] - 2026-07-14

### Added
- **What's new on update.** After installing a new version, BookDB offers to show what changed in a scrollable release-notes window — you can open it, skip it, or dismiss it, and the offer appears only once per version.
- **Library location indicator.** The status bar now shows at a glance whether your library is a local file or on a database server; hovering it reveals the backend, the file path or host, database, user, and connection state — never your password.

### Changed
- **Consistent keyboard behaviour across dialogs.** Enter confirms the default action and Esc cancels, uniformly in every dialog, and the Catalog by ISBN prompt now looks up the ISBN when you press Enter. Tab order was corrected throughout: radio-button groups are a single Tab stop, read-only log boxes no longer trap Tab, and Tab no longer gets stuck oscillating between two controls in the tabbed windows (Settings, Maintenance, Manage lookups).
- **Re-cataloging a book without an ISBN.** BookDB now prompts you for the ISBN and offers to save it on the book, and bulk Re-catalog (selected or all) no longer silently skips books that have no ISBN — it prompts for each one.

### Fixed
- Closing the main window, or choosing File → Exit, with unsaved book edits — in the detail pane or in a book's own window — now prompts you to save them instead of discarding them silently.
- A few progress messages shown during CSV export and printing appeared in English ("Querying books…") regardless of the chosen language; they are now translated everywhere.
- Dutch texts now use the informal "je" form consistently; some strings and help topics had still used the formal "u".
- On Linux, BookDB no longer crashes or floods the log with errors from the desktop secret-store (D-Bus) connection when you quit.
- On Linux, when the credential helper reports no usable secret store, BookDB now falls back to the SecretService keyring, so passwords for a server database can still be saved.

## [2.2.0] - 2026-07-07

### Added
- In-app help for remote databases: a new **Remote Databases** topic in the Help window (Help → Remote Databases) covering how to choose a database backend and why an OS keyring is required, the server version requirements, moving your library between backends, using the same library from several computers, and how backups behave on a server library — translated into all supported languages.
- "Help: remote databases" links in Settings → Database and Tools → Maintenance → Move library jump straight to that topic. The Move library link keeps working while a move is running.

### Changed
- The book list's right-click menu now shows icons, and several menu icons were replaced with clearer ones: Backup (archive box), Import (import arrow), Catalog by ISBN (barcode scanner — menu and toolbar now match), Re-catalog (book with a refresh arrow), and Full details / Open in window (opening panel). Every icon follows the active theme's colours.

### Fixed
- Opening a book in its own window (Full details / Open in window) no longer asks to save changes when nothing was edited — the window used to count its own start-up as an edit for any book with a publisher, format, or series set.
- Portuguese help topics now load their Brazilian and European translations; previously every Help tab fell back to English for Portuguese users.
- The Help menu items and Help window tab titles are now translated in German, Spanish, French, Italian, Dutch, and Portuguese — they previously appeared in English in those languages.
- European Portuguese texts modernised to post-reform (Acordo Ortográfico de 1990) spelling, and assorted translation fixes in Swedish, Dutch, German, and Spanish (register and compound-word corrections).

## [2.1.0] - 2026-06-30

### Added
- MySQL and MariaDB database support: BookDB can now keep your library on a MySQL or MariaDB server, alongside the existing PostgreSQL server and local SQLite options. **MySQL 8.0 or later** / **MariaDB 10.6 or later** are required (the schema relies on InnoDB full-text search, `utf8mb4`, and microsecond `datetime`); Test connection reports a clear message and refuses to proceed against an older server.
- Maintenance (Tools → Maintenance) now reports how many tables — and which — each integrity check and optimize pass covered, on every backend.
- Settings → Database now offers MySQL / MariaDB as a third backend, using the same connection editor (host, port, database, user, password, TLS mode) and Test connection that reports the server version and book count. As with PostgreSQL, the password is kept in your operating system's secret store; on a system without one, the server backends are disabled and SQLite remains available.
- Move library (Tools → Maintenance): copy your entire catalog to or from a MySQL/MariaDB server in any direction, choosing the target backend explicitly. It takes the same safety backups (source and, if it already holds data, target), checks the target before writing, shows per-table progress, verifies every row count matches, and can switch the active database to the target when it finishes.
- Restore from a CSV archive can restore directly into a MySQL/MariaDB server named by the backup, and the restore-confirmation dialog correctly recognises and names a MySQL/MariaDB archive and detects when its connection differs from the live one.
- The Maintenance tools and multi-client detection work against MySQL/MariaDB the same way they do against PostgreSQL — a server-side sanity check and statistics refresh, and the "another client is connected" warning — since both ride engine-neutral seams.

### Changed
- The note shown when no OS credential store is available now refers to a server database generally, rather than PostgreSQL specifically, because every server backend requires it.

### Fixed
- Clear filter (above the facets) no longer hides every book. It had started an empty advanced search — matching nothing — instead of clearing the filters; it now clears them and shows the full list again.
- Importing from a Readerware backup now untangles messy author fields: a single field holding several authors — a bracketed or comma/"och"-separated list — is split into separate authors, and stray brackets, "by"/"av" prefixes, and "role:" labels are cleaned off.

## [2.0.0] - 2026-06-26

### Added
- PostgreSQL database support: BookDB can now keep your library on a PostgreSQL server instead of the local file, so the same catalog is reachable from more than one machine. SQLite stays the default and needs no setup — remote databases are entirely opt-in. PostgreSQL **12 or later** is required (the full-text search column uses a stored generated column added in PostgreSQL 12); Test connection reports a clear message and refuses to proceed against an older server.
- Settings → Database tab to choose the backend and enter the server details (host, port, database, user, password, TLS mode), with a Test connection button that reports the server version and book count before you commit. Switching the active database restarts the app to load it.
- Passwords for remote databases are stored in your operating system's secret store (Windows Credential Manager, macOS Keychain, or Linux Secret Service) — never in plain text. On a system with no secret store available, the PostgreSQL option is disabled with an explanation and SQLite remains available.
- Move library (Tools → Maintenance): copy your entire catalog between SQLite and PostgreSQL in either direction. It takes a safety backup first, checks the target isn't about to be overwritten unknowingly, shows per-table progress, verifies every row count matches, and can switch the active database to the target when it finishes.
- Restore from a CSV archive backup: it replaces the current library, always taking a safety backup of the live database first, and runs the whole restore as one transaction so a failure leaves your data untouched. When the backup names a different PostgreSQL server, you can restore directly into that server so the data and its connection settings land together.
- Multi-client warning: when using a remote database, BookDB notices if another client appears to be connected and offers to quit rather than risk two clients writing at once (with a "connect anyway" override). A crashed client ages out automatically and never locks you out.
- Connection-loss handling for remote databases: a clear dialog if the server can't be reached at startup (with Retry / open Settings / Quit), automatic reconnection if the connection drops mid-session, and a Retry / Discard prompt if a save can't reach the server — so your edits are never silently lost.
- The Maintenance tools (Tools → Maintenance) now adapt to the active database: on PostgreSQL they run a server-side connectivity and sanity check, VACUUM (ANALYZE), and report the database size, in place of the SQLite-only integrity check and file repair.

### Changed
- Auto-backup on close now uses the engine-neutral CSV archive when the active database is remote (the file-copy backup remains for local SQLite).

## [1.2.1] - 2026-06-22

### Security
- Updated the bundled SQLite native library to a patched version, resolving a known high-severity advisory (GHSA-2m69-gcr7-jv3q) in the version pulled in transitively by the database layer

## [1.2.0] - 2026-06-15

### Fixed
- Launching BookDB while it is already running no longer opens a second copy — the window that's already open comes to the front instead (Windows and Linux, including Raspberry Pi)
- Start Menu and desktop shortcuts created from Settings → Application access now show the BookDB icon instead of a blank one (Windows)

## [1.1.0] - 2026-06-12

### Added
- Colour themes: a new Appearance tab in Settings to choose Default, Vibrant, High contrast, or Dark — applied on the next launch, with WCAG AA contrast across every theme and translated theme names in all supported languages
- Colourful toolbar and menu icons that follow the theme — semantic colours (add = green, edit/open = blue, delete = red), with tinted "chips" behind the coloured actions in the Vibrant theme
- Windows ARM64 and Linux ARM64 (Raspberry Pi, 64-bit) release builds — self-contained archives, a Windows ARM64 winget installer, and a Linux ARM64 AppImage
- Settings → Application access tab: create Start Menu and desktop shortcuts (Windows) or an applications-menu entry (Linux), since the portable/winget install doesn't add one
- Database maintenance: a new Tools → Maintenance dialog that checks your library database for problems (integrity and foreign-key checks) and can optimize and repair it — rebuilding indexes and compacting the file, with an automatic safety backup taken first

### Changed
- Refreshed the default colour palette with deeper contrast across text, borders, and status badges
- Auto-backup on close now runs only when it's worthwhile — when library data changed during the session, or it's been more than 7 days since the last backup — instead of backing up on every exit

### Fixed
- Collection filter button no longer clips the descenders of collection names (e.g. the tail of a "g")
- CSV archive backups now include every table — previously loans, borrowers, saved searches, settings, volumes/chapters, all lookup lists, and the image metadata (which book each image belongs to, and its type) were missing from the archive

## [1.0.0] - 2026-06-02

### Added
- Initial public release of BookDB — a personal book catalog desktop app (Windows, with Linux and macOS builds available)
- Import from Readerware: CSV, XML, and zip backup files, plus direct import from a live Readerware database
- Three-pane browse layout (filter / list / detail) with user-defined collections
- Full-text search across all fields (FTS5) and advanced multi-criteria search
- Cover and image management: multiple image types per book, thumbnail gallery, reordering, and a hover preview
- Lending: check books out to borrowers, track due dates, and view loan history
- Statistics: totals and breakdowns by format, collection, language, and published year, with a books-added-per-year chart
- Bulk edit, plus duplicate detection and merge
- CSV export and PDF list printing
- Backup and restore (SQLite or CSV archive), with optional auto-backup on close
- Multi-language UI: EN, SV, DE, ES, FR, NL, IT, PT-BR, PT-PT
- Help system with per-screen contextual help

[Unreleased]: https://github.com/cadwal/BookDB/compare/v4.2.1...HEAD
[2.1.0]: https://github.com/cadwal/BookDB/releases/tag/v2.1.0
[1.1.0]: https://github.com/cadwal/BookDB/releases/tag/v1.1.0
[1.0.0]: https://github.com/cadwal/BookDB/releases/tag/v1.0.0
[1.2.0]: https://github.com/cadwal/BookDB/releases/tag/v1.2.0
[1.2.1]: https://github.com/cadwal/BookDB/releases/tag/v1.2.1
[2.0.0]: https://github.com/cadwal/BookDB/releases/tag/v2.0.0
[2.2.0]: https://github.com/cadwal/BookDB/releases/tag/v2.2.0
[2.3.0]: https://github.com/cadwal/BookDB/releases/tag/v2.3.0
[3.0.0]: https://github.com/cadwal/BookDB/releases/tag/v3.0.0
[3.1.0]: https://github.com/cadwal/BookDB/releases/tag/v3.1.0
[4.0.0]: https://github.com/cadwal/BookDB/releases/tag/v4.0.0
[4.0.1]: https://github.com/cadwal/BookDB/releases/tag/v4.0.1
[4.2.1]: https://github.com/cadwal/BookDB/releases/tag/v4.2.1