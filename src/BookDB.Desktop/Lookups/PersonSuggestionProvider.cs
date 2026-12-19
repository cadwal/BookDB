using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Models.Entities;

namespace BookDB.Desktop.Lookups;

/// <summary>
/// Shared person type-ahead with the lend flow's semantics (CheckOutDialogViewModel): filters an
/// in-memory snapshot loaded once at open — a per-keystroke remote query would complete after
/// later keystrokes and reset the box to the stale (shorter) search text, dropping characters on
/// a high-latency backend. Matches both name orders ("First Last" via DisplayName, "Last, First"
/// via SortName) case-insensitively and appends a localized "new author" row when no exact match
/// exists. The typed text stays the single source of truth; <see cref="Resolve"/> maps it back to
/// an existing person in memory, because a DB name match is collation-dependent.
/// </summary>
public sealed class PersonSuggestionProvider
{
    private IReadOnlyList<Person> _people = [];

    public PersonSuggestionProvider()
    {
        Populator = PopulateAsync;
    }

    /// <summary>AsyncPopulator for an AutoCompleteBox — suggestion-only, no SelectedItem binding.</summary>
    public Func<string, CancellationToken, Task<IEnumerable<object?>?>> Populator { get; }

    /// <summary>Installs the people snapshot the suggestions and resolution work against.</summary>
    public void LoadSnapshot(IReadOnlyList<Person> people) => _people = people;

    private Task<IEnumerable<object?>?> PopulateAsync(string text, CancellationToken ct)
    {
        if (text.Length < 1) return Task.FromResult<IEnumerable<object?>?>(null);

        var matches = _people
            .Where(p =>
                p.DisplayName.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                p.SortName.Contains(text, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.SortName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.PersonId)
            .Take(20)
            .ToList();

        bool exactMatch = matches.Any(p => IsExactMatch(p, text));

        var suggestions = new List<IPersonSuggestion>();
        foreach (var p in matches)
            suggestions.Add(new ExistingPersonSuggestion(p));
        if (!exactMatch)
            suggestions.Add(new NewPersonSuggestion(text));

        return Task.FromResult<IEnumerable<object?>?>(suggestions.Cast<object?>());
    }

    /// <summary>
    /// Resolves typed text to an existing person by exact case-insensitive match on either name
    /// order, against the snapshot. Null means the name is new and should be created on save.
    /// </summary>
    public Person? Resolve(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0) return null;
        return _people.FirstOrDefault(p => IsExactMatch(p, trimmed));
    }

    private static bool IsExactMatch(Person person, string text) =>
        string.Equals(person.DisplayName.Trim(), text.Trim(), StringComparison.OrdinalIgnoreCase) ||
        string.Equals(person.SortName.Trim(), text.Trim(), StringComparison.OrdinalIgnoreCase);
}

// ── Row editor ────────────────────────────────────────────────────────────────
