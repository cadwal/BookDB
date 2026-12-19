using BookDB.Desktop.Localization;

namespace BookDB.Desktop.Lookups;

public sealed record NewPersonSuggestion(string InputName) : IPersonSuggestion
{
    public string DisplayText => string.Format(Resources.PersonSuggestion_NewAuthor_Format, InputName);
    public string ValueText => InputName;
}
