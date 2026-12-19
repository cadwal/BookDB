using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Desktop.Books;
using BookDB.Desktop.Localization;
using BookDB.Logic.Books;
using BookDB.Models.Results;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BookDB.Desktop.Library;

/// <summary>One currency value on the Maintenance ▸ Currencies tab, with the box for what it is changed to.</summary>
public sealed partial class CurrencyRelabelRow : ObservableObject
{
    private readonly Func<bool> _isRunning;

    public CurrencyRelabelRow(LibraryCurrency currency, string? defaultCode, Func<CurrencyRelabelRow, Task> change, Func<bool> isRunning)
    {
        Value = currency.Value;
        BookCount = currency.BookCount;
        IsCode = currency.IsCode;
        _isRunning = isRunning;
        // A symbol lists the currencies that write it, after the library's default
        IEnumerable<string> listedFirst = defaultCode is null ? [] : [defaultCode];
        if (!IsCode)
            listedFirst = listedFirst.Concat(CurrencyCatalogue.Using(Value).Select(entry => entry.Code));
        ChangeTo = new CurrencyField(listedFirst) { AccessibleName = string.Format(Resources.CurrencyBox_For, Value) };
        ChangeCommand = new AsyncRelayCommand(() => change(this), () => CanChange);
        ChangeTo.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(CurrencyField.Code))
                ChangeCommand.NotifyCanExecuteChanged();
        };
    }

    /// <summary>The value as stored: an ISO 4217 code, or whatever an older import wrote.</summary>
    public string Value { get; }

    public int BookCount { get; }

    /// <summary>False for a value that is not an ISO 4217 code.</summary>
    public bool IsCode { get; }

    public string BookCountText
        => string.Format(CountedText.Pick(BookCount, Resources.Import_Step3_CurrencyBooks_One, Resources.Import_Step3_CurrencyBooks_Other), BookCount);

    public CurrencyField ChangeTo { get; }

    public IAsyncRelayCommand ChangeCommand { get; }

    /// <summary>The box holds a catalogue code other than this value, and nothing else is running.</summary>
    public bool CanChange => !_isRunning() && ChangeTo.Code is { } code && CurrencyCatalogue.IsCode(code) && code != Value;
}
