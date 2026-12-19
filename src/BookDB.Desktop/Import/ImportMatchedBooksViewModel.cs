using System.Collections.ObjectModel;
using BookDB.Logic.Import;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BookDB.Desktop.Import;

/// <summary>
/// The wizard's step for the backup's books that are already in the library: what to do with them, and, for filling
/// in what is missing, every field and list it will fill, read before anything is written. Where no fill is listed,
/// the matched books themselves are, so the count always names its books.
/// </summary>
public sealed partial class ImportMatchedBooksViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading))]
    private int _matchedBookCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAddNewOnly))]
    [NotifyPropertyChangedFor(nameof(IsFillMissing))]
    [NotifyPropertyChangedFor(nameof(IsOverwrite))]
    [NotifyPropertyChangedFor(nameof(ShowFills))]
    [NotifyPropertyChangedFor(nameof(ShowNothingToFill))]
    [NotifyPropertyChangedFor(nameof(ShowMatchedBooks))]
    private ImportPolicy _policy = ImportPolicy.FillMissing;

    public string Heading => string.Format(Localization.Resources.Import_Matched_Heading, MatchedBookCount);

    public bool IsAddNewOnly
    {
        get => Policy == ImportPolicy.AddNewOnly;
        set { if (value) Policy = ImportPolicy.AddNewOnly; }
    }

    public bool IsFillMissing
    {
        get => Policy == ImportPolicy.FillMissing;
        set { if (value) Policy = ImportPolicy.FillMissing; }
    }

    public bool IsOverwrite
    {
        get => Policy == ImportPolicy.Overwrite;
        set { if (value) Policy = ImportPolicy.Overwrite; }
    }

    public ObservableCollection<ImportFillRow> Fills { get; } = [];

    public bool ShowFills => IsFillMissing && Fills.Count > 0;

    public bool ShowNothingToFill => IsFillMissing && Fills.Count == 0;

    public ObservableCollection<ImportBookRow> MatchedBooks { get; } = [];

    public bool ShowMatchedBooks => !ShowFills && MatchedBooks.Count > 0;

    public ImportMatchedBooksViewModel()
    {
        Fills.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(ShowFills));
            OnPropertyChanged(nameof(ShowNothingToFill));
            OnPropertyChanged(nameof(ShowMatchedBooks));
        };
        MatchedBooks.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ShowMatchedBooks));
    }
}
