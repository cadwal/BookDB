namespace BookDB.Text;

/// <summary>
/// The two forms a counted string takes in BookDB's resources (<c>…_One</c> and <c>…_Other</c>). CLDR's
/// <c>many</c> category, which Spanish, French, Italian and Portuguese use for multiples of a million, reads as
/// <see cref="Other"/> here.
/// </summary>
public enum PluralForm
{
    One,
    Other,
}
