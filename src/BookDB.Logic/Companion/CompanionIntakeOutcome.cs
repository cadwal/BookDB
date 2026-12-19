namespace BookDB.Logic.Companion;

public enum CompanionIntakeOutcome
{
    /// <summary>A new book was created from the ISBN and queued for cataloguing.</summary>
    Created,

    /// <summary>The ISBN was already in the library, and the scanned photos were added to that book.</summary>
    AddedToExisting,

    /// <summary>The ISBN was already in the library and there was nothing to add.</summary>
    AlreadyOwned,

    Failed,
}
