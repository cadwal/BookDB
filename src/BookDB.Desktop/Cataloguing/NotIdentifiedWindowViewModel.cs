using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Logic.Cataloguing;
using CommunityToolkit.Mvvm.Input;

namespace BookDB.Desktop.Cataloguing;

/// <summary>A book a run could not identify: the book the phone saved for it, if any, and why no source helped.</summary>
public sealed record NotIdentifiedBook(int? BookId, string Isbn, string Title, string Reason)
{
    public bool CanOpen => BookId is not null;
}

/// <summary>
/// The books a run nobody was watching could not identify. The phone saved each one under its ISBN, so the
/// title shown is usually that placeholder; opening a book is how the user finishes it by hand.
/// </summary>
public sealed partial class NotIdentifiedWindowViewModel
{
    private readonly BatchQueueService _queue;
    private readonly IBookService _books;
    private readonly IWindowService _windows;

    public NotIdentifiedWindowViewModel(BatchQueueService queue, IBookService books, IWindowService windows)
    {
        _queue = queue;
        _books = books;
        _windows = windows;
    }

    public ObservableCollection<NotIdentifiedBook> Books { get; } = [];

    public Action? CloseWindow { get; set; }

    public async Task InitializeAsync(IReadOnlyList<int> failedItemIds)
    {
        Books.Clear();
        foreach (var itemId in failedItemIds)
        {
            // An item cleared from the queue since the run ended has nothing left to show.
            var item = await _queue.GetItemAsync(itemId);
            if (item is null)
                continue;

            var book = item.BookId is int bookId ? await _books.GetBookByIdAsync(bookId) : null;
            Books.Add(new NotIdentifiedBook(
                book?.BookId,
                item.Isbn,
                string.IsNullOrWhiteSpace(book?.Title) ? item.Isbn : book.Title,
                BatchFailureText.DescribeCode(item.FailureCode)));
        }
    }

    [RelayCommand]
    private Task OpenAsync(NotIdentifiedBook book)
        => book.BookId is int bookId ? _windows.OpenFullDetailsWindowAsync(bookId) : Task.CompletedTask;

    [RelayCommand]
    private void Close() => CloseWindow?.Invoke();
}
