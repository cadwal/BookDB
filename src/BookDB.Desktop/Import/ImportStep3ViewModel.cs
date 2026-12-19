using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using BookDB.Logic.Import;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BookDB.Desktop.Import;

public sealed partial class ImportStep3ViewModel : ObservableObject
{
    [ObservableProperty] private string _summary = string.Empty;

    /// <summary>The books the import will add, read before anything is written.</summary>
    public ObservableCollection<ImportBookRow> NewBooks { get; } = [];

    public string NewBooksHeading => string.Format(Localization.Resources.Import_Step3_NewBooksHeading, NewBooks.Count);

    public bool HasNewBooks => NewBooks.Count > 0;

    /// <summary>Each currency symbol the backup's priced books carry, and the currency it stands for.</summary>
    public ObservableCollection<ImportCurrencyChoice> Currencies { get; } = [];

    public bool HasCurrencies => Currencies.Count > 0;

    /// <summary>True when every symbol has a currency; the import waits for it.</summary>
    public bool CurrenciesAnswered => Currencies.All(choice => choice.Code is not null);

    /// <summary>The answers, as the import takes them.</summary>
    public IReadOnlyDictionary<string, string> CurrencyAnswers
        => Currencies.Where(choice => choice.Code is not null).ToDictionary(choice => choice.Symbol, choice => choice.Code!);

    public ImportStep3ViewModel()
    {
        NewBooks.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(NewBooksHeading));
            OnPropertyChanged(nameof(HasNewBooks));
        };
        Currencies.CollectionChanged += (_, args) =>
        {
            foreach (ImportCurrencyChoice choice in args.NewItems ?? System.Array.Empty<ImportCurrencyChoice>())
                choice.PropertyChanged += OnChoiceChanged;
            foreach (ImportCurrencyChoice choice in args.OldItems ?? System.Array.Empty<ImportCurrencyChoice>())
                choice.PropertyChanged -= OnChoiceChanged;
            OnPropertyChanged(nameof(HasCurrencies));
            OnPropertyChanged(nameof(CurrenciesAnswered));
        };
    }

    private void OnChoiceChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ImportCurrencyChoice.Code))
            OnPropertyChanged(nameof(CurrenciesAnswered));
    }
}
