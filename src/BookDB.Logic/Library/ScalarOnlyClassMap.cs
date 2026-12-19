using System;
using System.Reflection;
using CsvHelper.Configuration;

namespace BookDB.Logic.Library;

/// <summary>
/// Maps only the scalar columns of an entity, by name. The CSV archive was written with CsvHelper's auto-map,
/// which also emits navigation/reference columns; binding those back would wrongly materialise related entities,
/// so they are left unmapped (ignored on read). Cover-image bytes are loaded from the archive's images folder, not the CSV.
/// </summary>
public sealed class ScalarOnlyClassMap<T> : ClassMap<T>
{
    public ScalarOnlyClassMap()
    {
        foreach (var property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || !property.CanRead || !property.CanWrite)
                continue;
            if (IsScalar(property.PropertyType))
                Map(typeof(T), property);
        }
    }

    private static bool IsScalar(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsPrimitive || type.IsEnum
            || type == typeof(string) || type == typeof(decimal)
            || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(Guid);
    }
}
