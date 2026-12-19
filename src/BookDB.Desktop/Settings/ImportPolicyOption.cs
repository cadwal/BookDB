using System;
using System.Collections.Generic;
using System.Linq;
using BookDB.Desktop.Localization;
using BookDB.Logic.Import;

namespace BookDB.Desktop.Settings;

/// <summary>A choice in Settings ▸ Import for the books already in the library, worded as the import wizard words it.</summary>
public sealed record ImportPolicyOption(ImportPolicy Policy, string Label)
{
    public override string ToString() => Label;

    public static IReadOnlyList<ImportPolicyOption> Create() =>
        [.. Enum.GetValues<ImportPolicy>().Select(policy => new ImportPolicyOption(policy, Describe(policy)))];

    public static string Describe(ImportPolicy policy) => policy switch
    {
        ImportPolicy.AddNewOnly  => Resources.ImportPolicy_AddNewOnly,
        ImportPolicy.FillMissing => Resources.ImportPolicy_FillMissing,
        ImportPolicy.Overwrite   => Resources.ImportPolicy_Overwrite,
        _ => throw new ArgumentOutOfRangeException(nameof(policy), policy, null),
    };
}
