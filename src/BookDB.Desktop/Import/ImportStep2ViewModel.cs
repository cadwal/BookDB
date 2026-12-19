using System.Collections.ObjectModel;
using BookDB.Logic.Import;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BookDB.Desktop.Import;

public sealed partial class ImportStep2ViewModel : ObservableObject
{
    [ObservableProperty] private ImportPreview? _preview;
    [ObservableProperty] private int _totalRecords;
    [ObservableProperty] private int _alreadyInLibraryCount;
    [ObservableProperty] private int _recordsWithCovers;
    [ObservableProperty] private int _recordsWithIsbn;
    [ObservableProperty] private int _recordsWithoutIsbn;
    [ObservableProperty] private int _borrowerCount;
    [ObservableProperty] private int _loanCount;
    [ObservableProperty] private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWarnings))]
    [NotifyPropertyChangedFor(nameof(WarningHeader))]
    private System.Collections.Generic.IReadOnlyList<string>? _warnings;

    public bool HasWarnings => Warnings is { Count: > 0 };

    public string WarningHeader
    {
        get
        {
            var count = Warnings?.Count ?? 0;
            return string.Format(
                Localization.CountedText.Pick(count, Localization.Resources.Import_Step2_WarningsHeader_One, Localization.Resources.Import_Step2_WarningsHeader_Other),
                count);
        }
    }

    public ObservableCollection<ImportSampleRow> SampleRows { get; } = [];
}
