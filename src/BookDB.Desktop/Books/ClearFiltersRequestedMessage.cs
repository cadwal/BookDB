using CommunityToolkit.Mvvm.Messaging.Messages;

namespace BookDB.Desktop.Books;

public sealed class ClearFiltersRequestedMessage : ValueChangedMessage<int>
{
    public ClearFiltersRequestedMessage() : base(0) { }
}
