using System.Collections.Generic;
using BookDB.Desktop.Localization;
using BookDB.Models.Enums;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BookDB.Desktop.Books;

public partial class SearchConditionViewModel : ObservableObject
{
    [ObservableProperty]
    private SearchFieldOption _selectedField =
        new(SearchField.Title, Resources.SearchField_Title);

    [ObservableProperty]
    private SearchOperatorOption _selectedOperator =
        new(SearchOperator.Contains, Resources.SearchOperator_Contains);

    [ObservableProperty]
    private string _value = string.Empty;

    public static IReadOnlyList<SearchFieldOption> AvailableFields { get; } =
    [
        new(SearchField.Title,     Resources.SearchField_Title),
        new(SearchField.Author,    Resources.SearchField_Author),
        new(SearchField.Publisher, Resources.SearchField_Publisher),
        new(SearchField.Series,    Resources.SearchField_Series),
        new(SearchField.Isbn,      Resources.SearchField_Isbn),
        new(SearchField.Keywords,  Resources.SearchField_Keywords),
        new(SearchField.Comments,  Resources.SearchField_Comments),
        new(SearchField.Category,  Resources.SearchField_Category),
        new(SearchField.Format,    Resources.SearchField_Format),
        new(SearchField.Language,  Resources.SearchField_Language),
        new(SearchField.Rating,    Resources.SearchField_Rating),
        new(SearchField.Status,    Resources.SearchField_Status),
        new(SearchField.Location,  Resources.SearchField_Location),
        new(SearchField.Owner,     Resources.SearchField_Owner),
        new(SearchField.Year,      Resources.SearchField_Year),
    ];

    public static IReadOnlyList<SearchOperatorOption> AvailableOperators { get; } =
    [
        new(SearchOperator.Contains,    Resources.SearchOperator_Contains),
        new(SearchOperator.NotContains, Resources.SearchOperator_NotContains),
        new(SearchOperator.Equals,      Resources.SearchOperator_Equals),
        new(SearchOperator.NotEquals,   Resources.SearchOperator_NotEquals),
        new(SearchOperator.StartsWith,  Resources.SearchOperator_StartsWith),
        new(SearchOperator.EndsWith,    Resources.SearchOperator_EndsWith),
        new(SearchOperator.IsEmpty,     Resources.SearchOperator_IsEmpty),
        new(SearchOperator.IsNotEmpty,  Resources.SearchOperator_IsNotEmpty),
    ];
}
