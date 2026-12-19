namespace BookDB.Logic.Import;

/// <summary>What an import does to a backup book that is already in the library.</summary>
public enum ImportPolicy
{
    /// <summary>The book is left as it is; only its loans come across.</summary>
    AddNewOnly,

    /// <summary>Every empty field, and each related list the book has none of, is filled from the backup.</summary>
    FillMissing,

    /// <summary>Every field the backup holds replaces the library's.</summary>
    Overwrite,
}

public static class ImportPolicies
{
    /// <summary>The setting the wizard remembers the choice in, and Settings ▸ Import edits.</summary>
    public const string SettingKey = "Import.OverwritePolicy";

    /// <summary>
    /// The saved choice. Before 4.2 the setting held <c>Skip</c>, which already filled empty fields, or <c>Ask</c>, a
    /// dialog per duplicate that the preview's list replaces; both read as filling in, as does nothing saved.
    /// </summary>
    public static ImportPolicy Parse(string? saved) => saved switch
    {
        nameof(ImportPolicy.AddNewOnly) => ImportPolicy.AddNewOnly,
        nameof(ImportPolicy.Overwrite) => ImportPolicy.Overwrite,
        _ => ImportPolicy.FillMissing,
    };

    public static string ToSetting(ImportPolicy policy) => policy.ToString();
}
