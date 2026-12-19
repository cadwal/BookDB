using System;
using BookDB.Contracts;
using CommunityToolkit.Mvvm.Input;

namespace BookDB.Mobile.ViewModels;

/// <summary>One author on the detail page, tapped to list that person's books.</summary>
public sealed partial class DetailAuthorViewModel : ViewModelBase
{
    private readonly Action<PersonRef> _onOpen;

    public DetailAuthorViewModel(PersonRef person, Action<PersonRef> onOpen)
    {
        Person = person;
        _onOpen = onOpen;
    }

    public PersonRef Person { get; }

    public string Name => Person.Name;

    [RelayCommand]
    private void Open() => _onOpen(Person);
}
