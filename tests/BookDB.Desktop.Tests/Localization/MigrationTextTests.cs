using System;
using System.Collections.Generic;
using System.Linq;
using BookDB.Desktop.Localization;
using BookDB.Models.Results;
using Xunit;

namespace BookDB.Desktop.Tests.Localization;

/// <summary>
/// The Move-library log names each phase of a move, and gives a line of its own only to the tables a user would
/// recognise; the lookup and join tables copy without one.
/// </summary>
public sealed class MigrationTextTests
{
    [Fact]
    public void EveryPhaseHasItsOwnText()
    {
        var texts = Enum.GetValues<MigrationPhase>().Select(MigrationText.Describe).ToList();

        Assert.All(texts, text => Assert.False(string.IsNullOrWhiteSpace(text)));
        Assert.Equal(texts.Count, texts.Distinct().Count());
        Assert.Equal(Resources.MoveLibrary_Phase_Preparing, MigrationText.Describe(MigrationPhase.Clearing));
    }

    [Fact]
    public void OnlyTheTablesAUserRecognisesGetALine()
    {
        var expected = new Dictionary<MigrationTable, string>
        {
            [MigrationTable.Book]      = Resources.MoveLibrary_Table_Books,
            [MigrationTable.BookImage] = Resources.MoveLibrary_Table_CoverImages,
            [MigrationTable.Loan]      = Resources.MoveLibrary_Table_Loans,
            [MigrationTable.Borrower]  = Resources.MoveLibrary_Table_Borrowers,
            [MigrationTable.Person]    = Resources.MoveLibrary_Table_People,
            [MigrationTable.Publisher] = Resources.MoveLibrary_Table_Publishers,
        };

        foreach (var table in Enum.GetValues<MigrationTable>())
        {
            var described = MigrationText.TryDescribe(table, out var label);
            Assert.Equal(expected.ContainsKey(table), described);
            Assert.Equal(expected.GetValueOrDefault(table, string.Empty), label);
        }
    }
}
