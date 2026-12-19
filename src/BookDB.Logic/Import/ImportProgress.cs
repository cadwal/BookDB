namespace BookDB.Logic.Import;

/// <summary>Progress update for the import progress step.</summary>
public record ImportProgress(int Processed, int Total, string CurrentTitle);
