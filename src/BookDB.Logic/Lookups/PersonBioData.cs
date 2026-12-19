namespace BookDB.Logic.Lookups;

public sealed record PersonBioData(
    string? Bio,
    string? BirthDate,
    string? BirthPlace,
    string? DeathDate,
    string? DeathPlace,
    string? Website);
