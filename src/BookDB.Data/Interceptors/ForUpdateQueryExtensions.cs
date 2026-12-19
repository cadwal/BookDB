using System.Linq;
using Microsoft.EntityFrameworkCore;

namespace BookDB.Data.Interceptors;

public static class ForUpdateQueryExtensions
{
    private const string Tag = "BookDB: FOR UPDATE";

    internal const string Marker = "-- " + Tag;

    /// <summary>Reads the rows so they are held until the transaction ends: no other transaction writes them, or takes
    /// them so, in between. Only inside a transaction, and only on a read of one table: PostgreSQL refuses
    /// <c>FOR UPDATE</c> after an outer join, <c>DISTINCT</c> or an aggregate.</summary>
    public static IQueryable<T> ForUpdate<T>(this IQueryable<T> query) => query.TagWith(Tag);
}
