using BookDB.Models.Entities;

namespace BookDB.Desktop.Lookups;

public sealed record ExistingPersonSuggestion(Person Person) : IPersonSuggestion
{
    public string DisplayText => Person.DisplayName;
    public string ValueText => Person.DisplayName;
}
