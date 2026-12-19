using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Data;
using BookDB.Data.DbContexts;
using BookDB.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookDB.Logic.Books;

internal static class PersonQueries
{
    /// <summary>
    /// Case-insensitive Person lookup by display name for reuse-or-create paths. A plain
    /// <c>==</c> comparison's case sensitivity is collation-dependent (SQLite/PostgreSQL
    /// case-sensitive, MySQL not); lowering both sides makes every backend reuse "tolkien" for
    /// "Tolkien". SQLite's LOWER() only folds ASCII, so the name is compared folded that way too
    /// (<see cref="AsciiCase"/>); a variant in the case of a non-ASCII letter still creates a new person there.
    /// Ordered so duplicate case-variants resolve to the same person on every backend. The name is
    /// composed first, as every saved name is.
    /// </summary>
    public static Task<Person?> FindByDisplayNameAsync(
        BookDbContext db, string displayName, CancellationToken ct)
    {
        var composed = TextNormalization.ToComposedForm(displayName);
        var lowered = composed.ToLowerInvariant();
        var asciiLowered = AsciiCase.ToLower(composed);
        return db.People
            .Where(p => p.DisplayName.ToLower() == lowered || p.DisplayName.ToLower() == asciiLowered)
            .OrderBy(p => p.PersonId)
            .FirstOrDefaultAsync(ct);
    }
}
