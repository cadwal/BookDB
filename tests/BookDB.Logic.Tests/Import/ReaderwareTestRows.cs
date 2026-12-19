using System;
using System.Linq;
using BookDB.Logic.Import;

namespace BookDB.Logic.Tests.Import;

/// <summary>A READERWARE row built from the catalogue's own column list: every cell empty but the few a test sets.</summary>
internal static class ReaderwareTestRows
{
    private static readonly string[] Columns =
        ReaderwareColumnCatalogue.Files[ReaderwareColumnCatalogue.BookFile].Select(column => column.Name).ToArray();

    public static string Header => string.Join(",", Columns);

    public static int Index(string column) => Array.IndexOf(Columns, column);

    public static string[] Cells(int rowKey, string title)
    {
        var cells = new string[Columns.Length];
        Array.Fill(cells, string.Empty);
        cells[Index("ROWKEY")] = rowKey.ToString(System.Globalization.CultureInfo.InvariantCulture);
        cells[Index("TITLE")] = title;
        cells[Index("CURRENCY_SYMBOL")] = "$";
        cells[Index("SALE_PRICE")] = "0.00";
        return cells;
    }
}
