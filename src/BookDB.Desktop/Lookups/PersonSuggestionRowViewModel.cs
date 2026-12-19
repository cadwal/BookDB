using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Models.Entities;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BookDB.Desktop.Lookups;

/// <summary>
/// One editable person row for the PersonSuggestionBox control: the typed text plus its live
/// resolution against the shared provider, so consumers can show existing-vs-new per row and, on save,
/// persist <see cref="NameToPersist"/> — the resolved person's canonical name — so reuse works even when
/// the user typed a sort-name or a different case.
/// </summary>
public partial class PersonSuggestionRowViewModel : ObservableObject
{
    private readonly PersonSuggestionProvider _provider;

    public PersonSuggestionRowViewModel(PersonSuggestionProvider provider)
    {
        _provider = provider;
        Populator = provider.Populator;
    }

    public Func<string, CancellationToken, Task<IEnumerable<object?>?>> Populator { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResolvedPerson))]
    [NotifyPropertyChangedFor(nameof(IsExistingPerson))]
    [NotifyPropertyChangedFor(nameof(IsNewPerson))]
    [NotifyPropertyChangedFor(nameof(NameToPersist))]
    private string _searchText = string.Empty;

    /// <summary>The existing person the typed text resolves to, or null to create new on save.</summary>
    public Person? ResolvedPerson => _provider.Resolve(SearchText);

    public bool IsExistingPerson => ResolvedPerson is not null;

    /// <summary>True when non-empty text does not match any existing person.</summary>
    public bool IsNewPerson => !string.IsNullOrWhiteSpace(SearchText) && ResolvedPerson is null;

    /// <summary>
    /// The name to save for this row. When the typed text resolves to an existing person, this is that
    /// person's canonical <see cref="Person.DisplayName"/> — because the save-time reuse matches on
    /// DisplayName only, so persisting the sort-name form the user may have typed (e.g. "Tolkien, J.R.R.")
    /// would miss the match and mint a duplicate. Otherwise it is the trimmed typed text (a new person).
    /// </summary>
    public string NameToPersist => ResolvedPerson?.DisplayName ?? SearchText.Trim();
}
