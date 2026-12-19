using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Messages;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Logic.Lookups;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Serilog;

namespace BookDB.Desktop.Lookups;

public partial class PersonTabViewModel : ObservableObject
{
    protected ILookupManagementService Service { get; }
    protected ILookupService LookupService { get; }
    protected IWindowService WindowService { get; }
    private readonly IMessenger _messenger;
    private bool _hasAuthorRole;

    public ObservableCollection<PersonRow> Persons { get; } = [];
    public PersonCleanupViewModel Cleanup { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FilteredPersons))]
    private string _filterText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyPropertyChangedFor(nameof(IsEditorVisible))]
    [NotifyPropertyChangedFor(nameof(IsPlaceholderVisible))]
    [NotifyPropertyChangedFor(nameof(IsBioSectionVisible))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    [NotifyCanExecuteChangedFor(nameof(MergePersonCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenDataCleanupCommand))]
    [NotifyCanExecuteChangedFor(nameof(FilterToAuthorCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveBioCommand))]
    private PersonRow? _selectedPerson;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _editDisplayName = string.Empty;

    [ObservableProperty]
    private string _editSortName = string.Empty;

    [ObservableProperty]
    private string _suggestedSortName = string.Empty;

    [ObservableProperty]
    private bool _hasSortNameSuggestion;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    [NotifyPropertyChangedFor(nameof(UsedByText))]
    private int _usedByCount;

    public string UsedByText =>
        string.Format(CountedText.Pick(UsedByCount, Resources.ManageLookups_UsedInBooks_One, Resources.ManageLookups_UsedInBooks_Other), UsedByCount);

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private int _addFocusSequence;

    [ObservableProperty]
    private string? _editBio;

    [ObservableProperty]
    private string? _editBirthDate;

    [ObservableProperty]
    private string? _editBirthPlace;

    [ObservableProperty]
    private string? _editDeathDate;

    [ObservableProperty]
    private string? _editDeathPlace;

    [ObservableProperty]
    private string? _editWebsite;

    // --- Merge panel state (State C) ---
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditorVisible))]
    [NotifyPropertyChangedFor(nameof(IsMergePanelVisible))]
    [NotifyPropertyChangedFor(nameof(IsPlaceholderVisible))]
    [NotifyCanExecuteChangedFor(nameof(OpenDataCleanupCommand))]
    private bool _isMergePanelOpen;

    [ObservableProperty]
    private PersonRow? _mergeSource;

    [ObservableProperty]
    private PersonRow? _mergeTarget;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmMergeCommand))]
    [NotifyPropertyChangedFor(nameof(IsSourceCanonical))]
    [NotifyPropertyChangedFor(nameof(IsTargetCanonical))]
    private PersonRow? _canonicalPerson;

    /// <summary>What confirming deletes: the details of the person not kept that differ from the kept person's.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLostDetails))]
    [NotifyPropertyChangedFor(nameof(LostDetailsHeading))]
    private IReadOnlyList<LostPersonDetail> _lostDetails = [];

    public bool HasLostDetails => LostDetails.Count > 0;

    public string LostDetailsHeading => string.Format(
        CultureInfo.CurrentCulture,
        Resources.Person_Merge_DetailsLost,
        (IsSourceCanonical ? MergeTarget : MergeSource)?.DisplayName);

    public bool IsSourceCanonical => CanonicalPerson is not null && MergeSource is not null && CanonicalPerson.PersonId == MergeSource.PersonId;
    public bool IsTargetCanonical => CanonicalPerson is not null && MergeTarget is not null && CanonicalPerson.PersonId == MergeTarget.PersonId;

    // A merge launched from the cleanup panel's suspected-duplicate list should return to that panel when
    // aborted, not to the person list. Tracks that entry point across the merge commands the two paths share.
    private bool _returnToCleanupAfterMerge;

    // --- Cleanup panel state (State D) ---
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditorVisible))]
    [NotifyPropertyChangedFor(nameof(IsCleanupPanelVisible))]
    [NotifyPropertyChangedFor(nameof(IsCleanupProposalsVisible))]
    [NotifyPropertyChangedFor(nameof(IsIgnoredListVisible))]
    [NotifyPropertyChangedFor(nameof(IsPlaceholderVisible))]
    // IsMergePanelVisible reads !IsCleanupPanelOpen, so closing cleanup to open the merge panel (from a duplicate
    // row) must re-evaluate it — otherwise both panels read hidden and the pane goes blank.
    [NotifyPropertyChangedFor(nameof(IsMergePanelVisible))]
    [NotifyPropertyChangedFor(nameof(HasNoCleanup))]
    // CanOpenDataCleanup depends on this, so closing the panel must re-enable the entry button — otherwise a
    // CanExecute re-evaluation while the panel was open (e.g. selecting a person) leaves it stuck disabled.
    [NotifyCanExecuteChangedFor(nameof(OpenDataCleanupCommand))]
    private bool _isCleanupPanelOpen;

    public bool HasSelection => SelectedPerson is not null;
    public bool IsPlaceholderVisible => !HasSelection && !IsMergePanelOpen && !IsCleanupPanelOpen;
    public bool IsEditorVisible => HasSelection && !IsMergePanelOpen && !IsCleanupPanelOpen;
    public bool IsMergePanelVisible => IsMergePanelOpen && !IsCleanupPanelOpen;
    public bool IsCleanupPanelVisible => IsCleanupPanelOpen;
    public bool IsCleanupProposalsVisible => IsCleanupPanelOpen && !Cleanup.IsIgnoredListOpen;
    public bool IsIgnoredListVisible => IsCleanupPanelOpen && Cleanup.IsIgnoredListOpen;
    public bool HasNoCleanup => IsCleanupPanelOpen && Cleanup.HasNothingPending;
    public bool IsBioSectionVisible => SelectedPerson is { PersonId: > 0 };

    public IEnumerable<PersonRow> FilteredPersons =>
        string.IsNullOrWhiteSpace(FilterText)
            ? Persons
            : Persons.Where(p =>
                (p.DisplayName?.Contains(FilterText, StringComparison.OrdinalIgnoreCase) == true) ||
                (p.SortName?.Contains(FilterText, StringComparison.OrdinalIgnoreCase) == true));

    public PersonTabViewModel(
        ILookupManagementService service,
        ILookupService lookupService,
        IWindowService windowService,
        IMessenger messenger)
    {
        Service = service;
        LookupService = lookupService;
        WindowService = windowService;
        _messenger = messenger;
        Cleanup = new PersonCleanupViewModel(
            service, Persons, () => LoadAsync(), message => StatusMessage = message, windowService, messenger);
        Cleanup.PropertyChanged += OnCleanupPropertyChanged;
    }

    private void OnCleanupPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PersonCleanupViewModel.IsIgnoredListOpen):
                OnPropertyChanged(nameof(IsCleanupProposalsVisible));
                OnPropertyChanged(nameof(IsIgnoredListVisible));
                break;
            case nameof(PersonCleanupViewModel.HasNothingPending):
                OnPropertyChanged(nameof(HasNoCleanup));
                break;
        }
    }

    public virtual async Task LoadAsync()
    {
        try
        {
            Persons.Clear();
            var items = await LookupService.GetAllAsync<Person>();
            foreach (var p in items.OrderBy(p => p.SortName, StringComparer.OrdinalIgnoreCase))
                Persons.Add(new PersonRow(p.PersonId, p.DisplayName, p.SortName));
            OnPropertyChanged(nameof(FilteredPersons));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "PersonTabViewModel: LoadAsync failed");
        }
        await Cleanup.LoadSuspectedDuplicatesAsync();
        await Cleanup.RefreshPendingCountAsync();
    }

    // The status belongs to the panel it was set in.
    partial void OnIsMergePanelOpenChanged(bool value) => StatusMessage = null;
    partial void OnIsCleanupPanelOpenChanged(bool value) => StatusMessage = null;

    partial void OnSelectedPersonChanged(PersonRow? value)
    {
        StatusMessage = null;
        if (value is null)
        {
            EditDisplayName = string.Empty;
            EditSortName = string.Empty;
            SuggestedSortName = string.Empty;
            HasSortNameSuggestion = false;
            UsedByCount = 0;
            _hasAuthorRole = false;
            FilterToAuthorCommand.NotifyCanExecuteChanged();
            EditBio = null;
            EditBirthDate = null;
            EditBirthPlace = null;
            EditDeathDate = null;
            EditDeathPlace = null;
            EditWebsite = null;
            return;
        }
        EditDisplayName = value.DisplayName;
        EditSortName = value.SortName;
        SuggestedSortName = string.Empty;
        HasSortNameSuggestion = false;
        _ = LoadPersonUsageAsync(value);
        _ = LoadPersonBioAsync(value);
        _ = LoadPersonAuthorRoleAsync(value);
    }

    partial void OnEditDisplayNameChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            SuggestedSortName = string.Empty;
            HasSortNameSuggestion = false;
            return;
        }
        var suggestion = PersonNameHelper.DeriveSortName(value);
        SuggestedSortName = suggestion;
        HasSortNameSuggestion = !string.Equals(suggestion, EditSortName, StringComparison.Ordinal);
    }

    partial void OnEditSortNameChanged(string value)
    {
        if (!string.IsNullOrEmpty(SuggestedSortName))
            HasSortNameSuggestion = !string.Equals(SuggestedSortName, value, StringComparison.Ordinal);
    }

    private async Task LoadPersonUsageAsync(PersonRow row)
    {
        try
        {
            var count = row.PersonId > 0 ? await Service.GetPersonBookContributionCountAsync(row.PersonId) : 0;
            if (!ReferenceEquals(SelectedPerson, row)) return;
            UsedByCount = count;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "PersonTabViewModel: usage count failed for {Id}", row.PersonId);
            UsedByCount = 0;
        }
    }

    private async Task LoadPersonBioAsync(PersonRow row)
    {
        try
        {
            if (row.PersonId <= 0) return;
            var bio = await Service.GetPersonBioAsync(row.PersonId);
            if (bio is null) return;
            if (!ReferenceEquals(SelectedPerson, row)) return;
            row.Bio        = bio.Bio;
            row.BirthDate  = bio.BirthDate;
            row.BirthPlace = bio.BirthPlace;
            row.DeathDate  = bio.DeathDate;
            row.DeathPlace = bio.DeathPlace;
            row.Website    = bio.Website;
            EditBio        = bio.Bio;
            EditBirthDate  = bio.BirthDate;
            EditBirthPlace = bio.BirthPlace;
            EditDeathDate  = bio.DeathDate;
            EditDeathPlace = bio.DeathPlace;
            EditWebsite    = bio.Website;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "PersonTabViewModel: bio load failed for {Id}", row.PersonId);
            // bio properties remain null — section stays hidden
        }
    }

    // --- Add / Save / Cancel / Delete ---

    [RelayCommand]
    private void Add()
    {
        var transient = new PersonRow(0, string.Empty, string.Empty);
        Persons.Add(transient);
        SelectedPerson = transient;
        EditDisplayName = string.Empty;
        EditSortName = string.Empty;
        AddFocusSequence++;
    }

    private bool CanSave() => SelectedPerson is not null && !string.IsNullOrWhiteSpace(EditDisplayName);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (SelectedPerson is null) return;
        var display = EditDisplayName?.Trim() ?? string.Empty;
        var sort = string.IsNullOrWhiteSpace(EditSortName) ? display : EditSortName.Trim();
        if (string.IsNullOrWhiteSpace(display))
        {
            StatusMessage = Resources.ManageLookups_ErrorEmptyName;
            return;
        }
        try
        {
            if (SelectedPerson.PersonId == 0)
            {
                var newId = await Service.AddPersonAsync(display, sort);
                await LoadAsync();
                SelectedPerson = Persons.FirstOrDefault(p => p.PersonId == newId);
            }
            else
            {
                await Service.UpdatePersonAsync(SelectedPerson.PersonId, display, sort);
                _messenger.Send(new BookSavedMessage(0));
                SelectedPerson.DisplayName = display;
                SelectedPerson.SortName = sort;
                var snap = Persons.OrderBy(p => p.SortName, StringComparer.OrdinalIgnoreCase).ToList();
                Persons.Clear();
                foreach (var p in snap) Persons.Add(p);
                OnPropertyChanged(nameof(FilteredPersons));
                await Cleanup.LoadSuspectedDuplicatesAsync();
                await Cleanup.RefreshPendingCountAsync();
            }
            HasSortNameSuggestion = false;
            StatusMessage = null;
            _messenger.Send(new LookupsChangedMessage());
        }
        catch (Exception ex)
        {
            StatusMessage = Resources.ManageLookups_ErrorSaveFailed;
            Log.Error(ex, "PersonTabViewModel: save failed");
        }
    }

    private bool CanSaveBio() => SelectedPerson is { PersonId: > 0 };

    [RelayCommand(CanExecute = nameof(CanSaveBio))]
    private async Task SaveBioAsync()
    {
        if (SelectedPerson is null || SelectedPerson.PersonId <= 0) return;
        try
        {
            await Service.UpdatePersonBioAsync(
                SelectedPerson.PersonId,
                EditBio, EditBirthDate, EditBirthPlace,
                EditDeathDate, EditDeathPlace, EditWebsite);
            SelectedPerson.Bio        = EditBio;
            SelectedPerson.BirthDate  = EditBirthDate;
            SelectedPerson.BirthPlace = EditBirthPlace;
            SelectedPerson.DeathDate  = EditDeathDate;
            SelectedPerson.DeathPlace = EditDeathPlace;
            SelectedPerson.Website    = EditWebsite;
            StatusMessage = null;
        }
        catch (Exception ex)
        {
            StatusMessage = Resources.Person_ErrorBioSaveFailed;
            Log.Error(ex, "PersonTabViewModel: bio save failed for {Id}", SelectedPerson.PersonId);
        }
    }

    private bool CanCancel() => SelectedPerson is not null;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        if (SelectedPerson is null) return;
        if (SelectedPerson.PersonId == 0)
        {
            Persons.Remove(SelectedPerson);
            SelectedPerson = null;
        }
        else
        {
            EditDisplayName = SelectedPerson.DisplayName;
            EditSortName = SelectedPerson.SortName;
            HasSortNameSuggestion = false;
        }
        StatusMessage = null;
    }

    private bool CanDelete() => SelectedPerson is { PersonId: > 0 } && UsedByCount == 0;

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        if (SelectedPerson is null || SelectedPerson.PersonId == 0) return;
        var confirmMessage = string.Format(Resources.ManageLookups_DeleteConfirm, SelectedPerson.DisplayName);
        var confirmed = await WindowService.ShowDeleteConfirmationAsync(
            confirmMessage, cancelLabel: Resources.Common_Cancel);
        if (confirmed != true) return;
        try
        {
            await Service.DeletePersonAsync(SelectedPerson.PersonId);
            Persons.Remove(SelectedPerson);
            SelectedPerson = null;
            OnPropertyChanged(nameof(FilteredPersons));
            _messenger.Send(new LookupsChangedMessage());
            await Cleanup.LoadSuspectedDuplicatesAsync();
            await Cleanup.RefreshPendingCountAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = Resources.ManageLookups_ErrorDeleteFailed;
            Log.Error(ex, "PersonTabViewModel: delete failed");
        }
    }

    [RelayCommand]
    private void AcceptSortNameSuggestion()
    {
        if (string.IsNullOrEmpty(SuggestedSortName)) return;
        EditSortName = SuggestedSortName;
        HasSortNameSuggestion = false;
    }

    private async Task LoadPersonAuthorRoleAsync(PersonRow row)
    {
        try
        {
            if (row.PersonId <= 0)
            {
                _hasAuthorRole = false;
                FilterToAuthorCommand.NotifyCanExecuteChanged();
                return;
            }
            var hasRole = await Service.PersonHasAuthorRoleAsync(row.PersonId);
            if (!ReferenceEquals(SelectedPerson, row)) return;
            _hasAuthorRole = hasRole;
            FilterToAuthorCommand.NotifyCanExecuteChanged();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "PersonTabViewModel: author role check failed for {Id}", row.PersonId);
            _hasAuthorRole = false;
            FilterToAuthorCommand.NotifyCanExecuteChanged();
        }
    }

    // --- Filter to author ---

    private bool CanFilterToAuthor() => SelectedPerson is { PersonId: > 0 } && _hasAuthorRole;

    [RelayCommand(CanExecute = nameof(CanFilterToAuthor))]
    private void FilterToAuthor()
    {
        if (SelectedPerson is null) return;
        _messenger.Send(new FilterToAuthorMessage(SelectedPerson.PersonId));
    }

    // --- Merge flow ---

    private bool CanMergePerson() => SelectedPerson is { PersonId: > 0 } && !IsMergePanelOpen && !IsCleanupPanelOpen;

    [RelayCommand(CanExecute = nameof(CanMergePerson))]
    private async Task MergePersonAsync()
    {
        if (SelectedPerson is null || SelectedPerson.PersonId == 0) return;
        var source = SelectedPerson;
        var candidates = Persons
            .Where(p => p.PersonId != source.PersonId && p.PersonId > 0)
            .Select(p => new LookupEntryRow(p.PersonId, p.DisplayName))
            .ToList();
        var targetId = await WindowService.ShowMergeTargetPickerAsync(
            source.DisplayName,
            source.PersonId,
            candidates);
        if (targetId is null) return;
        var target = Persons.FirstOrDefault(p => p.PersonId == targetId.Value);
        if (target is null) return;
        MergeSource = source;
        MergeTarget = target;
        CanonicalPerson = null;
        _returnToCleanupAfterMerge = false;
        IsMergePanelOpen = true;
    }

    [RelayCommand]
    private void SelectDuplicatePair(SuspectedDuplicatePair? pair)
    {
        if (pair is null) return;
        MergeSource = pair.Left;
        MergeTarget = pair.Right;
        CanonicalPerson = null;
        _returnToCleanupAfterMerge = true;
        // Close cleanup before opening merge so IsMergePanelVisible (which reads !IsCleanupPanelOpen) settles true.
        IsCleanupPanelOpen = false;
        IsMergePanelOpen = true;
    }

    // The person is kept, and the merge can be confirmed, only once the panel shows what the merge deletes.
    [RelayCommand]
    private async Task SetAsCanonicalAsync(string? which)
    {
        var (kept, notKept) = which == "source" ? (MergeSource, MergeTarget) : (MergeTarget, MergeSource);
        if (kept is null || notKept is null) return;
        StatusMessage = null;
        CanonicalPerson = null;
        try
        {
            var keptDetails = await Service.GetPersonBioAsync(kept.PersonId);
            var notKeptDetails = await Service.GetPersonBioAsync(notKept.PersonId);
            // The panel may have been left, or opened on another pair, meanwhile.
            if (!(ReferenceEquals(kept, MergeSource) && ReferenceEquals(notKept, MergeTarget))
                && !(ReferenceEquals(kept, MergeTarget) && ReferenceEquals(notKept, MergeSource)))
                return;
            if (keptDetails is null || notKeptDetails is null)
            {
                StatusMessage = Resources.ManageLookups_ErrorMergeFailed;
                Log.Error("PersonTabViewModel: person {Kept} or {NotKept} is gone", kept.PersonId, notKept.PersonId);
                return;
            }
            CanonicalPerson = kept;
            LostDetails = LostPersonDetail.Between(keptDetails, notKeptDetails);
        }
        catch (Exception ex)
        {
            StatusMessage = Resources.ManageLookups_ErrorMergeFailed;
            Log.Error(ex, "PersonTabViewModel: reading the details to merge failed");
        }
    }

    partial void OnCanonicalPersonChanged(PersonRow? value) => LostDetails = [];

    private bool CanConfirmMerge() => CanonicalPerson is not null && MergeSource is not null && MergeTarget is not null;

    [RelayCommand(CanExecute = nameof(CanConfirmMerge))]
    private async Task ConfirmMergeAsync()
    {
        if (CanonicalPerson is null || MergeSource is null || MergeTarget is null) return;
        var canonical = CanonicalPerson;
        var source = canonical.PersonId == MergeSource.PersonId ? MergeTarget : MergeSource;
        var target = canonical;
        StatusMessage = null;
        try
        {
            if (!await WindowService.CloseBookEditorsAsync()) return;
            await Service.MergePersonsAsync(source.PersonId, target.PersonId);
            _messenger.Send(new LookupMergedMessage("Author", source.PersonId, target.PersonId));
            _messenger.Send(new LookupsChangedMessage());
            _messenger.Send(new BookSavedMessage(0));
            IsMergePanelOpen = false;
            MergeSource = null;
            MergeTarget = null;
            CanonicalPerson = null;
            SelectedPerson = null;
            _returnToCleanupAfterMerge = false;
            await LoadAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = Resources.ManageLookups_ErrorMergeFailed;
            Log.Error(ex, "PersonTabViewModel: merge failed");
        }
    }

    [RelayCommand]
    private void CancelMerge()
    {
        IsMergePanelOpen = false;
        MergeSource = null;
        MergeTarget = null;
        CanonicalPerson = null;
        // A duplicate fix launched from cleanup returns to the cleanup panel it came from; its proposal and
        // duplicate lists are untouched by an abort, so no rescan is needed.
        if (_returnToCleanupAfterMerge)
        {
            _returnToCleanupAfterMerge = false;
            IsCleanupPanelOpen = true;
        }
    }

    // --- Data cleanup flow ---

    private bool CanOpenDataCleanup() => !IsMergePanelOpen && !IsCleanupPanelOpen;

    [RelayCommand(CanExecute = nameof(CanOpenDataCleanup))]
    private async Task OpenDataCleanupAsync()
    {
        try
        {
            await Cleanup.RescanAsync();
            Cleanup.IsIgnoredListOpen = false;
            IsCleanupPanelOpen = true;
        }
        catch (Exception ex)
        {
            StatusMessage = Resources.ManageLookups_ErrorCleanupScanFailed;
            Log.Error(ex, "PersonTabViewModel: cleanup scan failed");
        }
    }

    [RelayCommand]
    private void CloseDataCleanup()
    {
        Cleanup.Reset();
        IsCleanupPanelOpen = false;
    }
}
