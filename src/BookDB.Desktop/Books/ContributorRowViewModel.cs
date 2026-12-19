using CommunityToolkit.Mvvm.ComponentModel;
using BookDB.Desktop.Lookups;
using BookDB.Logic.Books;
using BookDB.Models.Entities;

namespace BookDB.Desktop.Books;

/// <summary>
/// Row-level view model for an inline contributor entry in the Contributors &amp; Admin
/// tab. Bound as an item inside parent VM's Contributors ObservableCollection; one instance
/// per (person, role) pair. The name field is the shared person type-ahead
/// (<see cref="PersonSuggestionRowViewModel"/>), so the editor reuses-or-creates people with
/// the lend flow's semantics.
/// </summary>
public partial class ContributorRowViewModel : PersonSuggestionRowViewModel
{
    private readonly Person? _credited;

    public ContributorRowViewModel(PersonSuggestionProvider provider, Person? credited = null) : base(provider)
    {
        _credited = credited;
        SearchText = credited?.DisplayName ?? string.Empty;
    }

    /// <summary>The credit to save: the person it was loaded with, as long as their name stands unchanged.</summary>
    public ContributorEntry ToEntry() =>
        new(NameToPersist, RoleId, SearchText == _credited?.DisplayName ? _credited.PersonId : null);

    [ObservableProperty]
    private int? _roleId;

    /// <summary>True if this row was added in the current edit session (not loaded from DB).</summary>
    public bool IsNew { get; init; }
}
