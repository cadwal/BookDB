using CommunityToolkit.Mvvm.Messaging.Messages;

namespace BookDB.Desktop.Books;

public sealed class LoanChangedMessage : ValueChangedMessage<int>
{
    public LoanChangedMessage(int bookId) : base(bookId) { }
}
