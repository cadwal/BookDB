# Import Guide

BookDB can import your existing book collection from a Readerware backup — either the backup zip file itself, or the extracted backup folder. Your books come across with their covers, contributors, categories, loans and borrowers, and their volumes and chapters.

## Import Wizard Flow

1. **Select Backup File** — Choose a backup .zip file or extracted backup folder, and the collection to import into
2. **Preview Import** — See what the backup holds before anything is written
3. **Books Already in Your Library** — Choose what happens to books you already have (shown only when there are some)
4. **Confirm Import** — Review the summary and answer the currency questions
5. **Importing** — Watch progress as records are imported
6. **Import Complete** — Review the results

## Step-by-Step Instructions

## Step 1 — Select a File

Open the import wizard from **File > Import Readerware backup…**.

Click **Browse for Backup Zip…** or **Select Backup Folder…** and select one of the following:
- A Readerware **backup zip** (.zip) — a Readerware backup archive created with Readerware's *Backup* function
- A Readerware **backup folder** — the extracted contents of such a zip

Choose the **collection** the new books go into, or type a name and click **Create** to make a new one.

Click **Next** to see the preview.

## Step 2 — Preview

Before any data is written, BookDB reads the backup and shows:
- **Total records** — how many books were found
- **With ISBN** and **Without ISBN**
- **Already in your library** — books you already have (see Step 3)
- **With covers**
- **Loans** and **Borrowers** — how many will come across
- **Sample rows** — books from the backup, with their title, author, ISBN and cover

Anything in the backup that cannot come across as it was written is flagged in the preview: click the line to see the details. See *What the import tells you* below.

No data is imported until you click **Import** on the confirm step.

## Step 3 — Books Already in Your Library

A book from the backup is already in your library when it has the same ISBN as one of yours. A book without an ISBN, or whose ISBN you corrected or added after importing it, is recognised by its title and the day it was entered. Importing the same backup twice therefore adds nothing twice.

This step appears only when some books are already there. Choose what happens to them:

- **Fill in what is missing** (the default) — each empty field is filled from the backup, and so is each list the book has none of: contributors, categories, images of a type it lacks, volumes and chapters, and loans. Nothing you have filled in or changed is overwritten. The step lists, book by book, every field that will be filled and its value, before anything is written.
- **Add new books only** — these books are left as they are. Their loans still come across.
- **Overwrite with the backup's values** — every value the backup holds replaces the library's.

Your choice is remembered for the next import. You can also set it in **Settings > Import**, under *Books already in your library*.

This is how a library imported with an earlier version of BookDB gets what this version brings across: import the same backup again and fill in what is missing.

## Step 4 — Confirm

The confirm step shows the summary and the books that will be added. Click **Import** to begin.

## Currencies

Readerware stores a currency symbol with each book, such as `$` or `kr`, not the currency itself, and one symbol stands for many currencies. Before the import starts, BookDB lists each symbol your priced books carry, with how many books carry it, and asks which currency it means. A symbol that is a currency code, or that is your library's default currency's own symbol, is answered for you. **Import** stays unavailable until every symbol has an answer.

A price Readerware wrote as 0.00 comes across as no price: Readerware writes 0.00 into prices nobody entered. The same goes for a zero item value, Amazon price or sales rank. A zero sale price beside a sale date, or a zero item value beside a valuation date, is kept, since someone entered it.

A library imported before BookDB 4.2 may show USD beside every price, and 0.00 where no price was entered. **Tools › Maintenance › Currencies** fixes both: it lists every currency your prices carry, changes one to another across the library (the amounts are not converted), and clears the zero prices. Each change takes a safety backup first.

## Step 5 — Import Progress

BookDB imports records in batches. The progress bar shows how many records have been processed.

You can click **Cancel Import** at any time. The books already imported are kept.

## Step 6 — Import Report

The final report shows:
- **Imported** — new books added
- **Updated** and **Filled in from the backup** — books you already had, and what they gained
- **Skipped**
- **Flagged (no ISBN)**
- **Borrowers added** and **Loans added**, and those already in the library
- **Errors** and **Notes** — see *What the import tells you*

Your book list refreshes when the wizard closes.

## Loans and Borrowers

Every loan comes across tied to its book and its borrower, with the date it was loaned, the due date and the return date. A loan with a return date comes across returned; one without is still out.

Every borrower comes across with what Readerware lets you fill in: first and last name, ID, status, email, both phones, fax, organisation, both address lines, city, state and postal code. A borrower already in the library is not added twice.

## Volumes and Chapters

A book's volumes and chapters come across with everything Readerware keeps for them: each volume's title, and each chapter's title, author, illustrator, translator, editor, rating, favourite, read count, comments and link. You can see them on the **Contents** tab of the book's **Full Details** window.

Readerware gives every book a default volume with empty chapters. Those are left behind: a chapter comes across only if it has a title, a person, a rating, favourite, a read count, comments or a link, and a volume only if it has a title or such a chapter.

A book already in your library that has volumes keeps its own, and the report says so.

## Fields

Besides the book's usual fields, the import brings the barcode, user number, cover condition, sale price and sale date, *buyer waiting*, the weight with its unit (for example 7.8 ounces), and the Lexile level as Readerware wrote it ("710L", "AD590L"). A book's **Updated** date is the date Readerware last updated it, not the time of the import.

## What the Import Tells You

The import never drops anything in silence. In the preview and the report, it names:
- A value it cannot read, such as a date, price or number that does not make sense, with the book and the field.
- A value in a Readerware column BookDB has no place for, and a column it does not know.
- A list entry, such as a publisher or a location, that a book refers to but the backup does not hold.
- A loan whose book or borrower did not come across.

Readerware's own bookkeeping (its record layout, last-run dates, a person's default roles and the backup's format stamp) is left out on purpose and not named.

## Supported File Formats

| Format | Created by | Notes |
|--------|-----------|-------|
| Zip | Readerware > Backup | Backup archive containing book data and cover images |
| Folder | Extract the zip | The extracted contents of a Readerware backup zip |
| Live database | Readerware (the `.rw4` folder) | Converted on the fly — see *Importing from a Live Readerware Database* below |

## Cover Images

Cover images embedded in the backup archive are imported automatically and associated with each book. **JPEG, PNG, GIF, and BMP** covers are supported.

## Multiple Images of the Same Type

A book can end up with more than one image of the same type — Readerware often stores several cover or thumbnail images per book, and they may all import as the same type (for example, two *Front cover* images). BookDB keeps every image, but each type shows only one in the preview: the one with the lowest order.

Books like this are flagged in the book list with a **!** badge on the thumbnail ("Duplicate image types — check the Images tab").

To sort them out, open the book for editing and go to the **Images** tab. Whenever a type holds two or more images, a **Manage all images** section appears, listing every image. For each one you can:

- **Reassign it to a different image type** — for example, retype a second *Front cover* as *Back cover* or *Spine*.
- **Move it up or down within the type** — the top (lowest-order) image becomes that type's preview.
- **Remove the image** entirely.

Save the book to keep your changes. Once each type has at most one image, the **!** badge disappears.

## Importing from a Live Readerware Database

If you don't have a backup but still have your working Readerware database (the `.rw4` folder, e.g. `MyBooks.rw4`), BookDB can read it directly:

1. Open **File > Import Readerware database…**.
2. Click **Browse** and select your `.rw4` database folder.
3. Click **Convert**. BookDB copies the database first — your original is never opened or modified — and converts it into a backup folder.
4. When conversion finishes, click **Open import wizard** to continue through the same steps described above. Loans and borrowers come across as they do from a backup.

This requires a one-time setup: set the HSQLDB + Java tool folder in **Settings > Import**. That folder must contain `jre\bin\java.exe` and `lib\hsqldb.jar`.

### Supported Readerware Version

This feature supports **Readerware 4** databases — the `DBCATALOG40` format, stored as an HSQLDB 1.8.x database. Cover and thumbnail images in **JPEG, PNG, GIF, or BMP** format are imported.

## Troubleshooting

**"This is not a Readerware backup"** — The file or folder has no Readerware book file. Choose the backup's zip file, or the folder it was unpacked to, created with Readerware's Backup function, not an export.

**Garbled characters in the preview** — BookDB handles Readerware's character encoding itself. If titles still look wrong, the backup file may be damaged — try creating a fresh backup from Readerware.

**Many books already in your library** — If you have already imported this backup, or added some of its books by ISBN lookup, they are found and not added again. Choose **Fill in what is missing** to keep everything you have edited, or **Add new books only** to leave those books untouched.
