using System.Collections.Generic;
using System.Linq;
using BookDB.Desktop.Books;
using BookDB.Desktop.Localization;
using BookDB.Logic.Books;
using BookDB.Logic.Import;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BookDB.Desktop.Import;

/// <summary>One currency symbol from the backup, and the currency the user says it stands for.</summary>
public sealed partial class ImportCurrencyChoice : ObservableObject
{
    public ImportCurrencyChoice(ImportCurrencyRow row)
    {
        Symbol = row.Symbol;
        BookCount = row.BookCount;
        IEnumerable<string> candidates = row.Symbol.Length == 0 ? [] : CurrencyCatalogue.Using(row.Symbol).Select(entry => entry.Code);
        Currency = new CurrencyField(candidates) { AccessibleName = string.Format(Resources.CurrencyBox_For, SymbolText) };
        Currency.Text = row.Code ?? string.Empty;
        Currency.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(CurrencyField.Code) || args.PropertyName == nameof(CurrencyField.IsValid))
                OnPropertyChanged(nameof(Code));
        };
    }

    /// <summary>The symbol as Readerware wrote it; empty for priced books with none.</summary>
    public string Symbol { get; }

    public int BookCount { get; }

    public string SymbolText => Symbol.Length == 0 ? Resources.Import_Step3_CurrencyNoSymbol : Symbol;

    public string BookCountText
        => string.Format(CountedText.Pick(BookCount, Resources.Import_Step3_CurrencyBooks_One, Resources.Import_Step3_CurrencyBooks_Other), BookCount);

    /// <summary>The box, listing the codes that use this symbol first.</summary>
    public CurrencyField Currency { get; }

    /// <summary>The answer: null until the box holds a catalogue code.</summary>
    public string? Code => Currency.IsValid ? Currency.Code : null;
}
