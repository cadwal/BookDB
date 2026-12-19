using System;
using System.Collections.Generic;
using System.Linq;
using BookDB.Desktop.Localization;
using BookDB.Logic.Lookups;

namespace BookDB.Desktop.Lookups;

/// <summary>A biographical detail that a merge deletes, with the label its field has in the person editor.</summary>
public sealed record LostPersonDetail(string Label, string Value)
{
    /// <summary>The details of the person not kept that the kept person has another value for. One the kept person
    /// lacks is filled in by the merge, so it is not lost.</summary>
    public static IReadOnlyList<LostPersonDetail> Between(PersonBioData kept, PersonBioData notKept)
    {
        (string Label, string? Kept, string? NotKept)[] details =
        [
            (Resources.Person_Label_Bio, kept.Bio, notKept.Bio),
            (Resources.Person_Label_Born, kept.BirthDate, notKept.BirthDate),
            (Resources.Person_Label_Birthplace, kept.BirthPlace, notKept.BirthPlace),
            (Resources.Person_Label_Died, kept.DeathDate, notKept.DeathDate),
            (Resources.Person_Label_DeathPlace, kept.DeathPlace, notKept.DeathPlace),
            (Resources.Person_Label_Website, kept.Website, notKept.Website),
        ];
        return details
            .Where(detail => !string.IsNullOrWhiteSpace(detail.Kept) && !string.IsNullOrWhiteSpace(detail.NotKept)
                && !string.Equals(detail.Kept.Trim(), detail.NotKept.Trim(), StringComparison.Ordinal))
            .Select(detail => new LostPersonDetail(detail.Label, detail.NotKept!))
            .ToList();
    }
}
