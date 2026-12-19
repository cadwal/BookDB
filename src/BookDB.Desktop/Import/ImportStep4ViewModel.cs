using BookDB.Desktop.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BookDB.Desktop.Import;

public sealed partial class ImportStep4ViewModel : ObservableObject
{
    [ObservableProperty] private double _progressPercent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText))]
    private int _processedCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText))]
    private int _totalCount;

    [ObservableProperty] private string _currentTitle = string.Empty;
    [ObservableProperty] private bool _isCancelling;

    // The noun follows the total, so the total picks the form.
    public string ProgressText =>
        string.Format(
            CountedText.Pick(TotalCount, Resources.Import_Step4_Progress_One, Resources.Import_Step4_Progress_Other),
            ProcessedCount, TotalCount);

    // Command delegated from ImportWizardViewModel (set after construction)
    public IRelayCommand? CancelImportCommand { get; set; }
}
