using System.Collections.ObjectModel;
using BookDB.Logic.Import;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BookDB.Desktop.Import;

public sealed partial class ImportStep5ViewModel : ObservableObject
{
    [ObservableProperty] private ImportResult? _result;
    [ObservableProperty] private int _imported;
    [ObservableProperty] private int _updated;
    [ObservableProperty] private int _skipped;
    [ObservableProperty] private int _flaggedNoIsbn;
    [ObservableProperty] private int _borrowersAdded;
    [ObservableProperty] private int _borrowersAlreadyPresent;
    [ObservableProperty] private int _loansAdded;
    [ObservableProperty] private int _loansAlreadyPresent;
    [ObservableProperty] private bool _wasCancelled;
    [ObservableProperty] private System.Collections.Generic.IReadOnlyList<string>? _errors;

    /// <summary>What the import reports that is not a failure: a book that kept its own volumes, a loan the backup
    /// cannot place.</summary>
    [ObservableProperty] private System.Collections.Generic.IReadOnlyList<string>? _notes;

    /// <summary>What was filled in the books already in the library.</summary>
    public ObservableCollection<ImportFillRow> Fills { get; } = [];

    public bool HasFills => Fills.Count > 0;

    public string FilledHeader => string.Format(Localization.Resources.Import_Step5_Filled, Fills.Count);

    public ImportStep5ViewModel()
    {
        Fills.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasFills));
            OnPropertyChanged(nameof(FilledHeader));
        };
    }
}
