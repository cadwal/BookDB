using System;
using System.Globalization;
using BookDB.Desktop.Localization;

namespace BookDB.Desktop.Books;

/// <summary>
/// A box for a day, written year first in every language, as it is shown: <c>05/12/2024</c> is May to one reader and
/// December to another, so it is not guessed at.
/// </summary>
public sealed class DateField : ValueField<DateTime>
{
    private const string ShownForm = "yyyy-MM-dd";

    public DateField(string name) : base(name) { }

    protected override string ErrorText => Resources.DateBox_NotADate;

    protected override string Format(DateTime value) => value.ToString(ShownForm, CultureInfo.InvariantCulture);

    protected override DateTime? Parse(string text) =>
        DateTime.TryParseExact(text, "yyyy-M-d", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    protected override bool IsComplete(string text) => text.Trim().Length >= ShownForm.Length;
}
