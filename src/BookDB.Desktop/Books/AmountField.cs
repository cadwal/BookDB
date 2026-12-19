using System.Globalization;
using BookDB.Desktop.Localization;

namespace BookDB.Desktop.Books;

/// <summary>A box for an amount, in the user's number form.</summary>
public sealed class AmountField : ValueField<decimal>
{
    public AmountField(string name) : base(name) { }

    protected override string ErrorText => Resources.NumberBox_NotANumber;

    protected override string Format(decimal value) => value.ToString(CultureInfo.CurrentCulture);

    protected override decimal? Parse(string text) => NumberText.Parse(text, CultureInfo.CurrentCulture);
}
