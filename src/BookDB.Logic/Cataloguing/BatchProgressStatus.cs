namespace BookDB.Logic.Cataloguing;

public enum BatchProgressStatus
{
    None = 0,
    QueryingSources,
    ProcessingResults,
    FetchingCovers,
    Saving,
    Complete
}
