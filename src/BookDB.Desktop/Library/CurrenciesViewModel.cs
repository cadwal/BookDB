using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BookDB.Desktop.Localization;
using BookDB.Desktop.Messages;
using BookDB.Desktop.Windows;
using BookDB.Logic.Books;
using BookDB.Logic.Library;
using BookDB.Models.Results;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Serilog;

namespace BookDB.Desktop.Library;

/// <summary>
/// The Maintenance ▸ Currencies tab: every currency the library's prices carry, each changeable to an ISO 4217 code
/// across the library without converting an amount, and the zero prices an import wrote, which can be cleared. Each
/// change is confirmed, and the service takes a safety backup before it writes.
/// </summary>
public sealed partial class CurrenciesViewModel : ObservableObject
{
    private readonly IDatabaseMaintenanceService _maintenanceService;
    private readonly IWindowService _windowService;
    private readonly IDefaultCurrencyService _defaultCurrencyService;
    private readonly IMessenger _messenger;
    private readonly MaintenanceActivity _activity;

    public CurrenciesViewModel(
        IDatabaseMaintenanceService maintenanceService, MaintenanceActivity activity, IWindowService windowService,
        IDefaultCurrencyService defaultCurrencyService, IMessenger messenger)
    {
        _activity = activity;
        _activity.PropertyChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsRunning));
            ClearZeroPricesCommand.NotifyCanExecuteChanged();
            foreach (var row in Rows)
                row.ChangeCommand.NotifyCanExecuteChanged();
        };
        _maintenanceService = maintenanceService;
        _windowService = windowService;
        _defaultCurrencyService = defaultCurrencyService;
        _messenger = messenger;
    }

    public ObservableCollection<CurrencyRelabelRow> Rows { get; } = [];

    /// <summary>The library has been read at least once, so the rows and the count are its own.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoCurrencies))]
    [NotifyPropertyChangedFor(nameof(ZeroPricesText))]
    private bool _isLoaded;

    public bool HasNoCurrencies => IsLoaded && Rows.Count == 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeroPricesText))]
    [NotifyCanExecuteChangedFor(nameof(ClearZeroPricesCommand))]
    private int _zeroPriceBooks;

    public string ZeroPricesText => (IsLoaded, ZeroPriceBooks) switch
    {
        (false, _) => string.Empty,
        (true, 0) => Resources.Currencies_ZeroPrices_None,
        _ => string.Format(CountedText.Pick(ZeroPriceBooks, Resources.Currencies_ZeroPrices_One, Resources.Currencies_ZeroPrices_Other), ZeroPriceBooks),
    };

    /// <summary>An action is running, on this tab or another.</summary>
    public bool IsRunning => _activity.IsRunning;

    /// <summary>What the last change did, and where its safety backup went.</summary>
    [ObservableProperty]
    private string _statusText = string.Empty;

    /// <summary>Reads the currencies and the zero prices again.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var currencies = await _maintenanceService.GetCurrenciesAsync(cancellationToken);
            var zeroPriceBooks = await _maintenanceService.CountZeroPricesAsync(cancellationToken);
            var defaultCode = await _defaultCurrencyService.GetAsync(cancellationToken);
            Rows.Clear();
            foreach (var currency in currencies)
                Rows.Add(new CurrencyRelabelRow(currency, defaultCode, ChangeAsync, () => IsRunning));
            ZeroPriceBooks = zeroPriceBooks;
            IsLoaded = true;
            OnPropertyChanged(nameof(HasNoCurrencies));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "CurrenciesViewModel: reading the library's currencies failed");
            // After a change, its result and its backup's path stay.
            StatusText = Lines(StatusText, Resources.Currencies_ReadFailed);
        }
    }

    private async Task ChangeAsync(CurrencyRelabelRow row)
    {
        var to = row.ChangeTo.Code;
        if (to is null || !row.CanChange) return;

        var question = string.Format(
            CountedText.Pick(row.BookCount, Resources.Currencies_ChangeConfirm_One, Resources.Currencies_ChangeConfirm_Other),
            row.Value, to, row.BookCount);
        await RunAsync(
            question,
            Resources.Currencies_Change,
            () => _maintenanceService.RelabelCurrencyAsync(row.Value, to, CancellationToken.None),
            books => string.Format(
                CountedText.Pick(books, Resources.Currencies_Changed_One, Resources.Currencies_Changed_Other), row.Value, to, books));
    }

    private bool CanClearZeroPrices => ZeroPriceBooks > 0 && !IsRunning;

    [RelayCommand(CanExecute = nameof(CanClearZeroPrices))]
    private async Task ClearZeroPricesAsync()
    {
        var question = string.Format(
            CountedText.Pick(ZeroPriceBooks, Resources.Currencies_ClearConfirm_One, Resources.Currencies_ClearConfirm_Other),
            ZeroPriceBooks);
        await RunAsync(
            question,
            Resources.Currencies_ClearZeroPrices,
            () => _maintenanceService.ClearZeroPricesAsync(CancellationToken.None),
            books => string.Format(
                CountedText.Pick(books, Resources.Currencies_Cleared_One, Resources.Currencies_Cleared_Other), books));
    }

    private async Task RunAsync(
        string question, string confirmLabel, Func<Task<PriceChangeResult>> change, Func<int, string> describe)
    {
        if (!_activity.TryBegin()) return;
        try
        {
            if (await _windowService.ShowDeleteConfirmationAsync(
                    question, confirmLabel, Resources.Common_Cancel, Resources.Maintenance_CurrenciesHeader) != true
                || !await _windowService.CloseBookEditorsAsync())
                return;

            StatusText = string.Empty;
            await ChangePricesAsync(change, describe);
            await LoadAsync();
        }
        finally
        {
            _activity.End();
        }
    }

    private async Task ChangePricesAsync(Func<Task<PriceChangeResult>> change, Func<int, string> describe)
    {
        try
        {
            var result = await Task.Run(change);
            var backupLine = result.SafetyBackupPath is null
                ? null
                : string.Format(Resources.Maintenance_SafetyBackupSaved, result.SafetyBackupPath);
            if (result.Success)
            {
                StatusText = Lines(describe(result.Books), backupLine);
                // The list shows prices and currencies.
                _messenger.Send(new BookSavedMessage(0));
            }
            else
            {
                StatusText = Lines(Resources.Currencies_ChangeFailed, result.ErrorMessage, backupLine);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "CurrenciesViewModel: a price change failed");
            StatusText = Resources.Currencies_ChangeFailed;
        }
    }

    private static string Lines(params string?[] lines)
        => string.Join(Environment.NewLine, lines.Where(line => !string.IsNullOrEmpty(line)));
}
