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
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Serilog;

namespace BookDB.Desktop.Lookups;

/// <summary>
/// The person tab's cleanup data: the rename/split scan, the suspected-duplicate pairs, the ignored lists and the
/// counts, with the apply and ignore commands. The tab owns which panel is showing; this holds what the panels list.
/// </summary>
public partial class PersonCleanupViewModel : ObservableObject
{
    private readonly ILookupManagementService _service;
    private readonly IEnumerable<PersonRow> _persons;
    private readonly Func<Task> _reloadPersonsAsync;
    private readonly Action<string?> _reportStatus;
    private readonly IWindowService _windowService;
    private readonly IMessenger _messenger;

    public ObservableCollection<SuspectedDuplicatePair> SuspectedDuplicates { get; } = [];
    public ObservableCollection<CleanupProposalRow> CleanupProposals { get; } = [];
    public ObservableCollection<IgnoredProposalRow> IgnoredProposals { get; } = [];

    [ObservableProperty]
    private bool _isScanningDuplicates;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCleanupCommand))]
    private int _checkedProposalCount;

    /// <summary>Names the checked splits whose biographical details will be deleted; null when there are none.</summary>
    [ObservableProperty]
    private string? _splitDetailsWarning;

    /// <summary>Rename/split proposals suppressed by a persisted ignore that currently re-derive identically.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IgnoredCount))]
    [NotifyPropertyChangedFor(nameof(HasIgnored))]
    [NotifyPropertyChangedFor(nameof(IgnoredCountText))]
    private int _nameIgnoredCount;

    /// <summary>Suspected-duplicate pairs currently suppressed by a persisted duplicate ignore.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IgnoredCount))]
    [NotifyPropertyChangedFor(nameof(HasIgnored))]
    [NotifyPropertyChangedFor(nameof(IgnoredCountText))]
    private int _duplicateIgnoredCount;

    [ObservableProperty]
    private bool _isIgnoredListOpen;

    // Count of pending cleanup work (renames + splits + suspected duplicates), scanned on load so the entry
    // point can advertise there's something to do without the panel being open.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCleanupWork))]
    [NotifyPropertyChangedFor(nameof(CleanupBadgeText))]
    private int _cleanupPendingCount;

    public int IgnoredCount => NameIgnoredCount + DuplicateIgnoredCount;

    public string IgnoredCountText =>
        string.Format(
            CultureInfo.CurrentCulture,
            CountedText.Pick(IgnoredCount, Resources.Person_Cleanup_IgnoredCount_One, Resources.Person_Cleanup_IgnoredCount_Other),
            IgnoredCount);

    public bool HasCleanupWork => CleanupPendingCount > 0;
    public string CleanupBadgeText => CleanupPendingCount.ToString(CultureInfo.CurrentCulture);
    public bool HasSuspectedDuplicates => SuspectedDuplicates.Count > 0;
    public bool HasCheckedProposals => CheckedProposalCount > 0;
    public bool HasIgnored => IgnoredCount > 0;
    public bool HasNothingPending => CleanupProposals.Count == 0 && SuspectedDuplicates.Count == 0;

    public PersonCleanupViewModel(
        ILookupManagementService service,
        IEnumerable<PersonRow> persons,
        Func<Task> reloadPersonsAsync,
        Action<string?> reportStatus,
        IWindowService windowService,
        IMessenger messenger)
    {
        _windowService = windowService;
        _messenger = messenger;
        _service = service;
        _persons = persons;
        _reloadPersonsAsync = reloadPersonsAsync;
        _reportStatus = reportStatus;
    }

    /// <summary>Scans for pending cleanup work so the entry point's badge reflects it without opening the panel.</summary>
    public async Task RefreshPendingCountAsync()
    {
        try
        {
            var (renames, splits, _) = await _service.ScanPersonNameCleanupAsync();
            CleanupPendingCount = renames.Count + splits.Count + SuspectedDuplicates.Count;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "PersonCleanupViewModel: cleanup pending-count scan failed");
        }
    }

    public async Task LoadSuspectedDuplicatesAsync()
    {
        try
        {
            IsScanningDuplicates = true;
            var ignores = await _service.GetDuplicateIgnoresAsync();
            // A person being added has no id or name yet.
            var snapshot = _persons.Where(person => person.PersonId > 0).ToList();
            var (pairs, suppressed) = snapshot.Count > 500
                ? await Task.Run(() => ScanPairs(snapshot, ignores))
                : ScanPairs(snapshot, ignores);
            SuspectedDuplicates.Clear();
            foreach (var pair in pairs) SuspectedDuplicates.Add(pair);
            DuplicateIgnoredCount = suppressed;
            OnPropertyChanged(nameof(HasSuspectedDuplicates));
            OnPropertyChanged(nameof(HasNothingPending));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "PersonCleanupViewModel: LoadSuspectedDuplicatesAsync failed");
        }
        finally
        {
            IsScanningDuplicates = false;
        }
    }

    private static (List<SuspectedDuplicatePair> Pairs, int Suppressed) ScanPairs(
        List<PersonRow> snapshot, IReadOnlySet<(int AnchorPersonId, string Fingerprint)> ignores)
    {
        var result = new List<SuspectedDuplicatePair>();
        var suppressed = 0;
        for (int i = 0; i < snapshot.Count; i++)
        {
            for (int j = i + 1; j < snapshot.Count; j++)
            {
                var left = snapshot[i];
                var right = snapshot[j];
                // Two people with the same name are the likeliest pair of all, and the one the text normalization
                // pass leaves where two names differed only in how an accented letter was stored.
                if (!StringSimilarityHelper.IsSuspectedDuplicate(left.DisplayName, right.DisplayName))
                    continue;
                // Mirror AddDuplicateIgnoreAsync: lower id anchors. The fingerprint carries the other person's id
                // (so two same-named people can't alias onto one ignore) plus name (so a rename resurfaces the
                // pair). Also match the pre-3.1 bare-name form so existing dismissals survive the upgrade.
                var anchorId = Math.Min(left.PersonId, right.PersonId);
                var otherId = Math.Max(left.PersonId, right.PersonId);
                var otherName = left.PersonId < right.PersonId ? right.DisplayName : left.DisplayName;
                if (ignores.Contains((anchorId, LookupManagementService.DuplicateFingerprint(otherId, otherName)))
                    || ignores.Contains((anchorId, otherName)))
                {
                    suppressed++;
                    continue;
                }
                result.Add(new SuspectedDuplicatePair(left, right));
            }
        }
        return (result, suppressed);
    }

    [RelayCommand]
    private async Task IgnoreDuplicateAsync(SuspectedDuplicatePair? pair)
    {
        if (pair is null) return;
        _reportStatus(null);
        try
        {
            await _service.AddDuplicateIgnoreAsync(
                pair.Left.PersonId, pair.Left.DisplayName, pair.Right.PersonId, pair.Right.DisplayName);
            await LoadSuspectedDuplicatesAsync();
            await RefreshPendingCountAsync();
            OnPropertyChanged(nameof(HasNothingPending));
        }
        catch (Exception ex)
        {
            _reportStatus(Resources.Person_Cleanup_ErrorIgnoreFailed);
            Log.Error(ex, "PersonCleanupViewModel: ignore duplicate failed");
        }
    }

    /// <summary>Re-runs the scan and refreshes the proposal rows and the ignored count — the single seam every
    /// cleanup mutation (apply, ignore, un-ignore) funnels through so the panel stays live.</summary>
    public async Task RescanAsync()
    {
        var (renames, splits, ignoredCount) = await _service.ScanPersonNameCleanupAsync();
        PopulateCleanupProposals(renames, splits);
        NameIgnoredCount = ignoredCount;
        CleanupPendingCount = renames.Count + splits.Count + SuspectedDuplicates.Count;
        OnPropertyChanged(nameof(HasNothingPending));
    }

    /// <summary>Empties the proposal and ignored rows and the counts the open panel showed.</summary>
    public void Reset()
    {
        foreach (var row in CleanupProposals) row.PropertyChanged -= OnProposalPropertyChanged;
        CleanupProposals.Clear();
        IgnoredProposals.Clear();
        IsIgnoredListOpen = false;
        RecountCheckedProposals();
        NameIgnoredCount = 0;
    }

    private void PopulateCleanupProposals(
        IReadOnlyList<CleanupProposal> renames,
        IReadOnlyList<SplitProposal> splits)
    {
        foreach (var row in CleanupProposals) row.PropertyChanged -= OnProposalPropertyChanged;
        CleanupProposals.Clear();

        // Populate rename rows
        foreach (var rename in renames)
        {
            var row = new CleanupProposalRow
            {
                PersonId = rename.PersonId,
                CurrentDisplayName = rename.CurrentDisplayName,
                CurrentSortName = rename.CurrentSortName,
                ScannedRename = rename,
                SuggestedSortName = rename.SuggestedSortName,
                ApplyChecked = true
            };
            row.ProposedDisplayName = rename.ProposedDisplayName; // set after construction (ObservableProperty)
            row.PropertyChanged += OnProposalPropertyChanged;
            CleanupProposals.Add(row);
        }

        // Populate split sub-rows (N rows per SplitProposal)
        foreach (var split in splits)
        {
            var groupId = $"split:{split.PersonId}";
            var first = true;
            foreach (var fragment in split.Fragments)
            {
                var row = new CleanupProposalRow
                {
                    PersonId = split.PersonId,
                    CurrentDisplayName = split.CurrentDisplayName,
                    ScannedSplit = split,
                    SplitGroupId = groupId,
                    IsSplitContinuation = !first,
                    HasDetails = split.HasDetails,
                    SuggestedSortName = fragment.SuggestedSortName,
                    ApplyChecked = true
                };
                first = false;
                row.ProposedDisplayName = fragment.ProposedDisplayName;
                row.PropertyChanged += OnProposalPropertyChanged;
                CleanupProposals.Add(row);
            }
        }

        RecountCheckedProposals();
        OnPropertyChanged(nameof(HasNothingPending));
    }

    private void OnProposalPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CleanupProposalRow.ApplyChecked)) return;
        // A split replaces the original person with everyone in it, so applying it without one of them would
        // delete that person's credits: its rows are checked and unchecked together.
        if (sender is CleanupProposalRow { IsSplitRow: true } changed)
        {
            foreach (var row in CleanupProposals.Where(row => row.SplitGroupId == changed.SplitGroupId))
                row.ApplyChecked = changed.ApplyChecked;
        }
        RecountCheckedProposals();
    }

    private void RecountCheckedProposals()
    {
        CheckedProposalCount = CleanupProposals.Count(row => row.ApplyChecked);
        var losingDetails = CleanupProposals
            .Where(row => row is { ApplyChecked: true, HasDetails: true, IsSplitContinuation: false })
            .Select(row => row.CurrentDisplayName)
            .ToList();
        SplitDetailsWarning = losingDetails.Count == 0
            ? null
            : string.Format(CultureInfo.CurrentCulture, Resources.Person_Cleanup_SplitDetailsLost, string.Join(Resources.Common_ListSeparator, losingDetails));
        OnPropertyChanged(nameof(HasCheckedProposals));
    }

    private bool CanApplyCleanup() => CheckedProposalCount > 0;

    [RelayCommand(CanExecute = nameof(CanApplyCleanup))]
    private async Task ApplyCleanupAsync()
    {
        var checkedRows = CleanupProposals.Where(row => row.ApplyChecked).ToList();
        if (checkedRows.Count == 0) return;
        string? failure = null;
        try
        {
            if (!await _windowService.CloseBookEditorsAsync()) return;

            // Partition into rename rows and split groups
            var renameRows = checkedRows.Where(row => !row.IsSplitRow).ToList();
            var splitRows = checkedRows.Where(row => row.IsSplitRow).ToList();

            // Apply renames
            if (renameRows.Count > 0)
            {
                var toApply = renameRows
                    .Select(row => new CleanupProposal(row.PersonId, row.CurrentDisplayName, row.CurrentSortName, row.ProposedDisplayName, row.SuggestedSortName))
                    .ToList();
                await _service.ApplyPersonNameCleanupAsync(toApply);
            }

            // Apply splits — reconstruct SplitProposal objects grouped by SplitGroupId
            if (splitRows.Count > 0)
            {
                var splitProposals = splitRows
                    .GroupBy(row => row.SplitGroupId!)
                    .Select(splitGroup =>
                    {
                        var firstRow = splitGroup.First();
                        var fragments = splitGroup
                            .Select(row => new SplitFragment(row.ProposedDisplayName, row.SuggestedSortName))
                            .ToList();
                        return new SplitProposal(firstRow.PersonId, firstRow.CurrentDisplayName, fragments);
                    })
                    .ToList();
                await _service.ApplySplitProposalAsync(splitProposals);
            }
        }
        catch (Exception ex)
        {
            failure = Resources.ManageLookups_ErrorApplyCleanupFailed;
            Log.Error(ex, "PersonCleanupViewModel: apply cleanup failed");
        }

        // The renames and each split are saved apart, so a failure can follow changes that stand.
        try
        {
            _messenger.Send(new LookupsChangedMessage());
            _messenger.Send(new BookSavedMessage(0));
            await _reloadPersonsAsync();
            await RescanAsync();
        }
        catch (Exception ex)
        {
            failure ??= Resources.ManageLookups_ErrorCleanupScanFailed;
            Log.Error(ex, "PersonCleanupViewModel: refresh after cleanup failed");
        }
        // Last, since the reload clears the selection and with it the status.
        _reportStatus(failure);
    }

    [RelayCommand]
    private async Task IgnoreProposalAsync(CleanupProposalRow? row)
    {
        if (row is null) return;
        _reportStatus(null);
        try
        {
            if (row.ScannedSplit is { } split)
                await _service.AddCleanupIgnoreAsync(split);
            else if (row.ScannedRename is { } rename)
                await _service.AddCleanupIgnoreAsync(rename);
            await RescanAsync();
        }
        catch (Exception ex)
        {
            _reportStatus(Resources.Person_Cleanup_ErrorIgnoreFailed);
            Log.Error(ex, "PersonCleanupViewModel: ignore proposal failed");
        }
    }

    [RelayCommand]
    private async Task ViewIgnoredAsync()
    {
        _reportStatus(null);
        try
        {
            await LoadIgnoredAsync();
            IsIgnoredListOpen = true;
        }
        catch (Exception ex)
        {
            _reportStatus(Resources.Person_Cleanup_ErrorIgnoreFailed);
            Log.Error(ex, "PersonCleanupViewModel: load ignored failed");
        }
    }

    private async Task LoadIgnoredAsync()
    {
        IgnoredProposals.Clear();
        foreach (var ignored in await _service.GetCleanupIgnoresAsync())
        {
            var (person, change) = DescribeIgnored(ignored);
            IgnoredProposals.Add(new IgnoredProposalRow(ignored.IgnoreId, person, KindLabel(ignored.Kind), change));
        }
    }

    private static string KindLabel(string kind) => kind switch
    {
        CleanupIgnoreKind.Rename => Resources.Person_Cleanup_Kind_Rename,
        CleanupIgnoreKind.Split => Resources.Person_Cleanup_Kind_Split,
        CleanupIgnoreKind.Duplicate => Resources.Person_Cleanup_Kind_Duplicate,
        _ => kind,
    };

    // The stored ProposedContent is a machine fingerprint (name|sort, or fragment;fragment for splits, or the
    // paired name for duplicates). Turn it into what the ignored-list columns should read: the pair shown
    // whole for duplicates, and the raw "display|sort" pipes hidden for renames/splits.
    private static (string Person, string Change) DescribeIgnored(CleanupIgnoreRow ignored) => ignored.Kind switch
    {
        CleanupIgnoreKind.Duplicate => ($"{ignored.PersonDisplayName} / {FormatDuplicateContent(ignored.ProposedContent)}", string.Empty),
        CleanupIgnoreKind.Rename => (ignored.PersonDisplayName, FormatRenameContent(ignored.ProposedContent)),
        CleanupIgnoreKind.Split => (ignored.PersonDisplayName, FormatSplitContent(ignored.ProposedContent)),
        _ => (ignored.PersonDisplayName, ignored.ProposedContent),
    };

    private static string FormatRenameContent(string fingerprint)
    {
        // Fingerprint is "currentSortName|proposedDisplay|suggestedSort" — only the proposed pair is shown.
        var parts = fingerprint.Split('|');
        return parts.Length == 3 ? $"{parts[1]} ({parts[2]})" : fingerprint;
    }

    private static string FormatSplitContent(string fingerprint) =>
        string.Join("; ", fingerprint.Split(';').Select(fragment => fragment.Split('|')[0]));

    private static string FormatDuplicateContent(string fingerprint)
    {
        // New fingerprint is "otherId|otherName" — show only the name. Pre-3.1 rows are the bare name (no leading
        // id), so leave them untouched; guard the split on an actual numeric id so a name containing '|' survives.
        var pipe = fingerprint.IndexOf('|');
        return pipe > 0 && int.TryParse(fingerprint.AsSpan(0, pipe), out _) ? fingerprint[(pipe + 1)..] : fingerprint;
    }

    [RelayCommand]
    private void CloseIgnoredList() => IsIgnoredListOpen = false;

    [RelayCommand]
    private async Task UnignoreAsync(IgnoredProposalRow? row)
    {
        if (row is null) return;
        _reportStatus(null);
        try
        {
            await _service.RemoveCleanupIgnoreAsync(row.IgnoreId);
            await LoadIgnoredAsync();
            // The un-ignored proposal reappears in the list and the ignored count drops. Re-scan both the name
            // proposals and the duplicate pairs, since the ignore could have been either kind.
            await LoadSuspectedDuplicatesAsync();
            await RescanAsync();
        }
        catch (Exception ex)
        {
            _reportStatus(Resources.Person_Cleanup_ErrorUnignoreFailed);
            Log.Error(ex, "PersonCleanupViewModel: un-ignore failed");
        }
    }

    [RelayCommand]
    private void SelectAllCleanup()
    {
        foreach (var row in CleanupProposals) row.ApplyChecked = true;
        RecountCheckedProposals();
    }

    [RelayCommand]
    private void DeselectAllCleanup()
    {
        foreach (var row in CleanupProposals) row.ApplyChecked = false;
        RecountCheckedProposals();
    }
}
