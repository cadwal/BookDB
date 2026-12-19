using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using BookDB.Desktop.Localization;
using BookDB.Logic.Books;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BookDB.Desktop.Books;

/// <summary>One ISO 4217 code as the currency box lists it, with the symbols written for it.</summary>
public sealed record CurrencyOption(string Code, string SymbolsText)
{
    public override string ToString() => Code;
}

/// <summary>
/// What one currency box holds: a code typed or picked from the catalogue. Text is upper-cased as it is typed. A
/// value that is not a catalogue code is an error, unless it is the value the field was loaded with, which is kept as
/// written and flagged, so a book imported before codes were enforced still saves. The error is shown once the text
/// is three characters long (every code is) or the user has left the box.
/// </summary>
public sealed partial class CurrencyField : ObservableObject, INotifyDataErrorInfo
{
    private static readonly IReadOnlyList<CurrencyOption> Catalogue =
        [.. CurrencyCatalogue.All.Select(entry => new CurrencyOption(entry.Code, string.Join(" ", entry.Symbols)))];

    private string? _loaded;
    private bool _left;

    public CurrencyField(IEnumerable<string>? listedFirst = null)
    {
        _options = Order(listedFirst);
    }

    /// <summary>What a screen reader calls the box.</summary>
    public string? AccessibleName { get; init; }

    /// <summary>The code that stands in while the box is empty, shown in it in grey; null for none. It is not the value.</summary>
    [ObservableProperty]
    private string? _suggestion;

    /// <summary>Every code, those given to <see cref="ListFirst"/> or the constructor ahead of the rest.</summary>
    [ObservableProperty]
    private IReadOnlyList<CurrencyOption> _options;

    private string _text = string.Empty;

    public string Text
    {
        get => _text;
        set
        {
            value ??= string.Empty;
            // Kept as loaded: upper-casing a stored non-ISO value would change it on save, unasked
            if (value != _loaded) value = value.Trim().ToUpperInvariant();
            if (!SetProperty(ref _text, value)) return;
            _left = false;
            RaiseTextDependents();
        }
    }

    /// <summary>The value to store: null when the box is empty.</summary>
    public string? Code => Text.Length == 0 ? null : Text;

    /// <summary>False while the text is neither empty, a catalogue code, nor the value the field was loaded with.</summary>
    public bool IsValid => Text.Length == 0 || CurrencyCatalogue.IsCode(Text) || Text == _loaded;

    /// <summary>The loaded value is kept although it is not an ISO 4217 code.</summary>
    public bool IsFlagged => Text.Length > 0 && Text == _loaded && !CurrencyCatalogue.IsCode(Text);

    public bool HasErrors => !IsValid && (_left || Text.Length >= 3);

    /// <summary>What the warning beside the box says: the error, else why a loaded value is flagged; null for neither.</summary>
    public string? Notice => HasErrors ? Resources.CurrencyBox_NotACode
        : IsFlagged ? Resources.CurrencyBox_StoredNotACode
        : null;

    public bool HasNotice => Notice is not null;

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    /// <summary>Shows the value stored, as it is written, without counting it as typed.</summary>
    public void Load(string? stored)
    {
        _loaded = string.IsNullOrEmpty(stored) ? null : stored;
        _left = false;
        SetProperty(ref _text, stored ?? string.Empty, nameof(Text));
        RaiseTextDependents();
    }

    public void ListFirst(IEnumerable<string> codes) => Options = Order(codes);

    /// <summary>Focus left the box: an incomplete code is now an error too.</summary>
    public void Leave()
    {
        if (_left) return;
        _left = true;
        RaiseErrorsChanged();
    }

    public IEnumerable GetErrors(string? propertyName)
        => propertyName == nameof(Text) && HasErrors ? [Resources.CurrencyBox_NotACode] : Array.Empty<string>();

    private void RaiseTextDependents()
    {
        OnPropertyChanged(nameof(Code));
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(IsFlagged));
        RaiseErrorsChanged();
    }

    private void RaiseErrorsChanged()
    {
        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(nameof(Text)));
        OnPropertyChanged(nameof(HasErrors));
        OnPropertyChanged(nameof(Notice));
        OnPropertyChanged(nameof(HasNotice));
    }

    private static IReadOnlyList<CurrencyOption> Order(IEnumerable<string>? listedFirst)
    {
        var first = (listedFirst ?? []).Where(CurrencyCatalogue.IsCode).Distinct(StringComparer.Ordinal).ToList();
        return
        [
            .. first.Select(code => Catalogue.First(option => option.Code == code)),
            .. Catalogue.Where(option => !first.Contains(option.Code)),
        ];
    }
}
