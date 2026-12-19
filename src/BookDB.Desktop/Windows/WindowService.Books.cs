using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using BookDB.Desktop.Books;
using BookDB.Desktop.Cataloguing;
using BookDB.Desktop.Shell;
using BookDB.Models.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace BookDB.Desktop.Windows;

public sealed partial class WindowService
{
    public async Task<bool?> ShowAddBookDialogAsync(int? defaultCollectionId = null, string? prefillIsbn = null)
    {
        var viewModel = _serviceProvider.GetRequiredService<AddBookDialogViewModel>();
        viewModel.Reset(defaultCollectionId);
        if (!string.IsNullOrWhiteSpace(prefillIsbn))
            viewModel.Isbn = prefillIsbn;
        await viewModel.InitializeAsync();

        var dialog = new AddBookDialog();
        dialog.DataContext = viewModel;
        viewModel.CloseDialog = result => dialog.Close(result);
        return await dialog.ShowDialog<bool?>(GetMainWindow());
    }

    public async Task<bool?> ShowAddBookIdentifyDialogAsync(int? collectionId = null)
    {
        var viewModel = _serviceProvider.GetRequiredService<AddBookIdentifyViewModel>();
        viewModel.Initialize(collectionId);
        var dialog = new AddBookIdentifyDialog { DataContext = viewModel };
        viewModel.CloseDialog = result => dialog.Close(result);
        return await dialog.ShowDialog<bool?>(GetMainWindow());
    }

    public async Task<bool?> ShowBulkEditDialogAsync(IReadOnlyList<int> bookIds)
    {
        var viewModel = _serviceProvider.GetRequiredService<BulkEditViewModel>();
        await viewModel.InitializeAsync(bookIds);
        var dialog = new BulkEditDialog { DataContext = viewModel };
        viewModel.CloseDialog = result => dialog.Close(result);
        return await dialog.ShowDialog<bool?>(GetMainWindow());
    }

    public async Task<bool?> ShowAdvancedSearchDialogAsync(SavedSearch? searchToEdit = null)
    {
        var viewModel = _serviceProvider.GetRequiredService<AdvancedSearchViewModel>();
        await viewModel.InitializeAsync();
        if (searchToEdit != null)
            viewModel.LoadFromSavedSearch(searchToEdit);
        var dialog = new AdvancedSearchDialog { DataContext = viewModel };
        viewModel.SetCloseAction(result => dialog.Close(result));
        return await dialog.ShowDialog<bool?>(GetMainWindow());
    }

    public async Task<UnsavedChangesResult> ShowUnsavedChangesDialogAsync(string bookTitle)
    {
        var spec = new MessageDialogSpec(
            Localization.Resources.UnsavedChanges_Title,
            string.Format(Localization.Resources.UnsavedChanges_Body, bookTitle),
            [
                new DialogButton(Localization.Resources.Common_Save, UnsavedChangesResult.Save,
                    DialogButtonRole.Primary, IsDefault: true),
                new DialogButton(Localization.Resources.Common_Discard, UnsavedChangesResult.Discard),
                new DialogButton(Localization.Resources.UnsavedChanges_Cancel, UnsavedChangesResult.KeepEditing,
                    IsCancel: true),
            ],
            SafeCloseResult: UnsavedChangesResult.KeepEditing,
            MinWidth: 380);
        // Visible-only: the registry also holds the batch-queue window, which minimize-to-status-bar
        // Hide()s without unregistering — a hidden owner makes ShowDialog throw.
        Window owner = _secondaryWindows.LastOrDefault(w => w.IsActive)
                       ?? _secondaryWindows.LastOrDefault(w => w.IsVisible)
                       ?? GetMainWindow();
        return (UnsavedChangesResult)(await ShowMessageDialogAsync(spec, owner))!;
    }

    public async Task<bool?> ShowDeleteConfirmationAsync(
        string message, string? confirmLabel = null, string? cancelLabel = null, string? title = null)
    {
        // Delete never sits on Enter, and Esc/X decline — destructive actions take a pointed click.
        var spec = new MessageDialogSpec(
            title ?? Localization.Resources.Delete_Dialog_Title,
            message,
            [
                new DialogButton(
                    confirmLabel ?? Localization.Resources.Delete_Confirm_Button, true, DialogButtonRole.Danger),
                new DialogButton(
                    cancelLabel ?? Localization.Resources.Delete_Cancel_Button, false, IsCancel: true),
            ],
            SafeCloseResult: false);
        // Owned by the main window, it would leave the window that asks live behind it.
        Window owner = _secondaryWindows.LastOrDefault(window => window.IsActive) ?? GetMainWindow();
        return (bool?)await ShowMessageDialogAsync(spec, owner);
    }

    public async Task OpenFullDetailsWindowAsync(int bookId)
    {
        var existing = _secondaryWindows.OfType<FullDetailsWindow>()
            .FirstOrDefault(w => (w.DataContext as FullDetailsWindowViewModel)?.CurrentBook?.BookId == bookId);
        if (existing is { IsVisible: true })
        {
            existing.Activate();
            return;
        }
        var viewModel = _serviceProvider.GetRequiredService<FullDetailsWindowViewModel>();
        // Load before creating the window so a failed load (e.g. the remote DB is down) never leaves a blank
        // window on screen — LoadBookAsync surfaces a connection loss on the status indicator instead.
        if (!await viewModel.LoadBookAsync(bookId))
            return;
        var window = new FullDetailsWindow { DataContext = viewModel };
        viewModel.CloseWindow = () => window.Close();
        window.Show();
        // The first binding pass coerces every lookup ComboBox's SelectedValue (null, then back), which
        // lands in the VM as edits — the window would open already dirty and guard its close. Reset once
        // the initial realization settles; no user input can arrive before the idle callback runs.
        Dispatcher.UIThread.Post(
            () => viewModel.HasUnsavedChanges = false,
            DispatcherPriority.ApplicationIdle);
        RegisterOpenWindow(window, WindowCategory.BookEdit);
    }

    public async Task<string?> ShowIsbnPromptDialogAsync(string bookTitle)
    {
        var viewModel = new IsbnPromptViewModel(bookTitle);
        var dialog = new IsbnPromptDialog { DataContext = viewModel };
        var choice = new TaskCompletionSource<string?>();
        viewModel.CloseDialog = result => { choice.TrySetResult(result); dialog.Close(); };
        dialog.Closed += (_, _) => choice.TrySetResult(null);
        await dialog.ShowDialog(GetMainWindow());
        return await choice.Task;
    }

    public async Task<bool?> ShowCheckOutDialogAsync(int bookId)
    {
        var viewModel = _serviceProvider.GetRequiredService<Loans.CheckOutDialogViewModel>();
        await viewModel.InitializeAsync(bookId);
        var dialog = new Loans.CheckOutDialog { DataContext = viewModel };
        viewModel.CloseDialog = result => dialog.Close(result);
        return await dialog.ShowDialog<bool?>(GetMainWindow());
    }

    public async Task ShowManageBorrowersAsync()
    {
        var existing = _secondaryWindows.OfType<Loans.ManageBorrowersWindow>().FirstOrDefault();
        if (existing is { IsVisible: true })
        {
            existing.Activate();
            return;
        }

        var viewModel = _serviceProvider.GetRequiredService<Loans.ManageBorrowersViewModel>();
        await viewModel.InitializeAsync();
        var win = new Loans.ManageBorrowersWindow { DataContext = viewModel };
        viewModel.CloseWindow = () => win.Close();
        RegisterOpenWindow(win, WindowCategory.Utility);
        win.Show(GetMainWindow());
    }
}
