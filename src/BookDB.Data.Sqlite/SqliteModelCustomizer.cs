using System;
using System.Globalization;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace BookDB.Data.Sqlite;

/// <summary>
/// Stores every <see cref="bool"/>/<c>bool?</c> property as an integer, since SQLite has no native
/// boolean type. This was a global convention on the shared <c>BookDbContext</c>; it lives in the SQLite
/// provider so the context stays engine-neutral (PostgreSQL uses the native <c>boolean</c> type).
/// Every <see cref="DateTime"/>/<c>DateTime?</c> is stored as <see cref="DateFormat"/>: UTC, fixed width so
/// text order is time order, microseconds as the other two engines keep, read back as
/// <see cref="DateTimeKind.Utc"/>.
/// </summary>
internal sealed class SqliteModelCustomizer : RelationalModelCustomizer
{
    // Mirrored by the rewrite in V004_OneDateForm.sql; the two change together.
    internal const string DateFormat = "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'";

    private static readonly ValueConverter<DateTime, string> DateConverter = new(
        toDb => ToStored(toDb),
        fromDb => FromStored(fromDb));

    public SqliteModelCustomizer(ModelCustomizerDependencies dependencies)
        : base(dependencies)
    {
    }

    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        base.Customize(modelBuilder, context);

        var converter = new BoolToZeroOneConverter<int>();
        var properties = modelBuilder.Model.GetEntityTypes().SelectMany(entityType => entityType.GetProperties()).ToList();
        foreach (var property in properties.Where(property => property.ClrType == typeof(bool) || property.ClrType == typeof(bool?)))
            property.SetValueConverter(converter);
        foreach (var property in properties.Where(property => property.ClrType == typeof(DateTime) || property.ClrType == typeof(DateTime?)))
            property.SetValueConverter(DateConverter);
    }

    // The wall-clock is written as it is, as the other engines' converters do: entities carry UTC.
    internal static string ToStored(DateTime value) => value.ToString(DateFormat, CultureInfo.InvariantCulture);

    // Lenient on read: a value no writer of this form produced (a hand-edited file) still opens.
    internal static DateTime FromStored(string value) =>
        DateTime.SpecifyKind(
            DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
            DateTimeKind.Utc);
}
