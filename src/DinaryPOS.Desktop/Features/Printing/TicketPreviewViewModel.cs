using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Abstractions.Printing;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Printing;

public sealed partial class TicketPreviewViewModel : ObservableObject
{
    private readonly IReceiptFormatter _formatter;
    private readonly IReceiptPdfExporter _pdfExporter;
    private readonly ITicketPrinterService _printerService;
    private readonly IReceiptPdfPickerService _pdfPicker;
    private readonly IToastService _toast;

    private ReceiptDocument? _currentDocument;
    private PrintingPreferences _preferences = new();

    [ObservableProperty]
    private bool _isOpen;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _title = "Vista previa de ticket";

    [ObservableProperty]
    private string _paperWidthBadge = "80 mm";

    [ObservableProperty]
    private double _paperPixelWidth = 370;

    [ObservableProperty]
    private double _previewFontSize = 11.5;

    [ObservableProperty]
    private string _plainTextPreview = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLogo))]
    private string? _logoAbsolutePath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanPrintDirect))]
    private string? _printerName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatusBanner))]
    private string? _statusBannerMessage;

    [ObservableProperty]
    private bool _isStatusBannerError;

    public TicketPreviewViewModel(
        IReceiptFormatter formatter,
        IReceiptPdfExporter pdfExporter,
        ITicketPrinterService printerService,
        IReceiptPdfPickerService pdfPicker,
        IToastService toast)
    {
        _formatter = formatter;
        _pdfExporter = pdfExporter;
        _printerService = printerService;
        _pdfPicker = pdfPicker;
        _toast = toast;
    }

    public bool HasLogo => !string.IsNullOrWhiteSpace(LogoAbsolutePath);

    public bool CanPrintDirect => !string.IsNullOrWhiteSpace(PrinterName);

    public bool HasStatusBanner => !string.IsNullOrWhiteSpace(StatusBannerMessage);

    public void Open(
        ReceiptDocument document,
        PrintingPreferences preferences,
        string? noticeMessage = null,
        bool isNoticeError = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(preferences);

        _currentDocument = document;
        _preferences = preferences;

        var formatted = _formatter.Format(document, preferences.PaperWidth, preferences.AutoCut);
        Title = document.DocumentTitle;
        PaperWidthBadge = preferences.PaperWidth == TicketPaperWidth.Width58Mm ? "58 mm" : "80 mm";
        PaperPixelWidth = preferences.PaperWidth == TicketPaperWidth.Width58Mm ? 276 : 388;
        PreviewFontSize = preferences.PaperWidth == TicketPaperWidth.Width58Mm ? 11.0 : 11.5;
        PlainTextPreview = formatted.PlainTextPreview;
        LogoAbsolutePath = document.Business.LogoAbsolutePath;
        PrinterName = preferences.PrinterName;
        StatusBannerMessage = noticeMessage;
        IsStatusBannerError = isNoticeError;
        IsOpen = true;
    }

    [RelayCommand]
    public void Close()
    {
        if (IsBusy)
        {
            return;
        }

        IsOpen = false;
        _currentDocument = null;
        StatusBannerMessage = null;
        IsStatusBannerError = false;
    }

    [RelayCommand]
    private async Task PrintDirectAsync()
    {
        if (_currentDocument is null || IsBusy)
        {
            return;
        }

        if (!CanPrintDirect)
        {
            StatusBannerMessage = "Selecciona una impresora térmica en Configuración > Impresión.";
            IsStatusBannerError = true;
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _printerService.PrintDirectAsync(_currentDocument, _preferences);
            if (result.IsFailure)
            {
                StatusBannerMessage = result.Error.Message;
                IsStatusBannerError = true;
                _toast.ShowError(result.Error.Message);
                return;
            }

            StatusBannerMessage = null;
            IsStatusBannerError = false;
            _toast.ShowSuccess($"Ticket enviado a \"{PrinterName}\".");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SavePdfAsync()
    {
        if (_currentDocument is null || IsBusy)
        {
            return;
        }

        var path = await _pdfPicker.PickPdfSavePathAsync(_currentDocument.SuggestedPdfFileName);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _pdfExporter.ExportAsync(_currentDocument, _preferences.PaperWidth, path);
            StatusBannerMessage = null;
            IsStatusBannerError = false;
            _toast.ShowSuccess($"Ticket guardado en PDF: {Path.GetFileName(path)}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            StatusBannerMessage = $"No se pudo generar el PDF: {ex.Message}";
            IsStatusBannerError = true;
            _toast.ShowError(StatusBannerMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
