namespace BookDB.Logic.Books;

/// <summary>
/// One person's credit on a book, as the editor saves it. <paramref name="PersonId"/> is the person the credit already
/// names, when the name was left as it was: two people may share a name, so the name alone could move the credit.
/// Without it, the name finds a person or adds one.
/// </summary>
public sealed record ContributorEntry(string PersonName, int? RoleId, int? PersonId = null);
