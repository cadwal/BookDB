using CommunityToolkit.Mvvm.Messaging.Messages;

namespace BookDB.Desktop.Messages;

/// <summary>
/// Sent after a book is added or edited to signal that BookListViewModel should refresh. Its value is the book's id, or
/// 0 when any book may read differently: several were changed, or a name they show.
/// </summary>
public sealed class BookSavedMessage : ValueChangedMessage<int>
{
    public BookSavedMessage(int bookId) : base(bookId) { }
}
