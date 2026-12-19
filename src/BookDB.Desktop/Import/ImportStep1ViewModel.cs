using System.Collections.ObjectModel;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BookDB.Desktop.Import;

public sealed partial class ImportStep1ViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsValid))]
    private string _filePath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsValid))]
    [NotifyPropertyChangedFor(nameof(SelectedCollectionId))]
    private Collection? _selectedCollection;

    [ObservableProperty]
    private string? _errorMessage;

    public int? SelectedCollectionId => SelectedCollection?.CollectionId;

    public ObservableCollection<Collection> AvailableCollections { get; } = [];

    [ObservableProperty]
    private string _newCollectionName = string.Empty;

    public bool IsValid =>
        !string.IsNullOrWhiteSpace(FilePath) && SelectedCollection is not null;

    // Commands delegated from ImportWizardViewModel (set after construction)
    public IRelayCommand? PickFileCommand { get; set; }
    public IRelayCommand? PickFolderCommand { get; set; }
    public IRelayCommand? CreateCollectionCommand { get; set; }
}
