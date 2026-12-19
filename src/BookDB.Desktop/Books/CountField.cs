using System.Globalization;
using BookDB.Desktop.Localization;

namespace BookDB.Desktop.Books;

/// <summary>A box for a whole number, in the user's number form. A required one cannot be left empty.</summary>
public sealed class CountField : ValueField<int>
{
    public CountField(string name) : base(name) { }

    /// <summary>A number that must have a value, and the one it starts with.</summary>
    public CountField(string name, int initial) : base(name, isRequired: true) => Show(initial);

    protected override string ErrorText => Resources.NumberBox_NotANumber;

    protected override string Format(int value) => value.ToString(CultureInfo.CurrentCulture);

    protected override int? Parse(string text) =>
        NumberText.Parse(text, CultureInfo.CurrentCulture) is { } number
        && number == decimal.Truncate(number) && number is >= int.MinValue and <= int.MaxValue
            ? (int)number
            : null;
}
