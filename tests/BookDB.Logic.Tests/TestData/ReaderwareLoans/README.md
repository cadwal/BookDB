# Readerware loans fixture

Cut from a real Readerware 4 backup (a comics database, 2026-10-08), in Readerware's own encoding:
UTF-16BE, no byte-order mark, each file with the line endings Readerware gave it.

- **Observed:** books 109 and 113 (both lent, with Readerware's loan state in their `FILLER1` and
  `FILLER2`) and 118 (every field a Readerware view shows, a titled volume and three chapters), their
  volumes and chapters, the two open loans, and every list file whole. The version stamp `DBCATALOG40`.
  Book 118's row is the one of 2026-10-25, with the book view filled in; its two pictures were rows 105 and 106
  of `THUMB_IMAGES`, indexes 0 and 1, PNG as lower-case hex, with no row in `FULL_IMAGES`.
- **Made up:** every person's name and every borrower's details. No real person's name or address is here.
  Book 118's third author and its editor (people 57 and 55) are named here, as is its two pictures' content
  (two small PNGs of one colour each); the row's own values are as Readerware wrote them. Its
  `FULL_IMAGE_COUNT` is 0, as the pictures were thumbnails only when the row was observed; a later backup of
  the same book also holds full images, which are not here.
- **Modelled, not observed:** book 900, its volume 901, chapter 902, people 901–904 and the returned
  loan 3. They fill the columns no Readerware view showed: barcode, user number, cover condition, sale
  price and date, buyer waiting, `USER1`, `USERL1`, `INVENTORY`, `FILLER3`, and the chapter's
  illustrator, translator, editor, comments, link and `CHP_USER1`. Their values are what the import must
  carry or report, not what Readerware was seen to write. Book 900's weight, "2.8 pounds", takes the form
  the owner's real libraries hold their weights in. Book 900 also carries the alternate title, ISSN, LCCN,
  Dewey class, call number, dimensions and Lexile level ("710L"), and one picture each in `FULL_IMAGES` and
  `THUMB_IMAGES` (a PNG and a GIF of one pixel, made here), with both image counts set to 1.
- The observed books 109 and 113 have no image rows: the covers are not ours to publish.
