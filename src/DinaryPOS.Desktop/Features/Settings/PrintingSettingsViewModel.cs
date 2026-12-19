using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Abstractions.Printing;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Features.Printing;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Settings;

public sealed partial class PrintingSettingsViewModel : PageViewModelBase
{
    private readonly IUserPreferencesStorage _preferencesStorage;
    private readonly ISystemPrinterDiscovery _printerDiscovery;
    private readonly ITicketPrintWorkflowService _printWorkflow;
    private readonly IToastService _toast;

    private bool _suppressSave;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreviewMode))]
    [NotifyPropertyChangedFor(nameof(IsDirectPrinterMode))]
    [NotifyPropertyChangedFor(nameof(ActiveModeSummary))]
    private TicketOutputMode _outputMode = TicketOutputMode.Preview;

    [ObservableProperty]
    private string? _selectedPrinterName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWidth80Mm))]
    [NotifyPropertyChangedFor(nameof(IsWidth58Mm))]
    private TicketPaperWidth _paperWidth = TicketPaperWidth.Width80Mm;

    [ObservableProperty]
    private bool _autoCut = true;

    [ObservableProperty]
    private bool _isRefreshingPrinters;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoPrinters))]
    private bool _hasPrinters;

    public PrintingSettingsViewModel(
        IUserPreferencesStorage preferencesStorage,
        ISystemPrinterDiscovery printerDiscovery,
        ITicketPrintWorkflowService printWorkflow,
        IToastService toast)
    {
        _preferencesStorage = preferencesStorage;
        _printerDiscovery = printerDiscovery;
        _printWorkflow = printWorkflow;
        _toast = toast;

        LoadFromPreferences();
    }

    public override string ModuleKey => "settings-printing";

    public override string Title => "Impresión y respaldos";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Printer;

    public override string StatusLabel => "Activo";

    public ObservableCollection<string> InstalledPrinters { get; } = [];

    public bool IsPreviewMode => OutputMode == TicketOutputMode.Preview;

    public bool IsDirectPrinterMode => OutputMode == TicketOutputMode.DirectPrinter;

    public bool IsWidth80Mm => PaperWidth == TicketPaperWidth.Width80Mm;

    public bool IsWidth58Mm => PaperWidth == TicketPaperWidth.Width58Mm;

    public bool HasNoPrinters => !HasPrinters;

    public string ActiveModeSummary => IsDirectPrinterMode
        ? "Impresora térmica"
        : "Vista previa";

    public override void OnNavigatedTo()
    {
        LoadFromPreferences();
        _ = RefreshPrintersAsync();
    }

    [RelayCommand]
    private void SelectOutputMode(string modeKey)
    {
        OutputMode = string.Equals(modeKey, "direct", StringComparison.OrdinalIgnoreCase)
            ? TicketOutputMode.DirectPrinter
            : TicketOutputMode.Preview;
    }

    [RelayCommand]
    private void SelectPaperWidth(string widthKey)
    {
        PaperWidth = string.Equals(widthKey, "58", StringComparison.OrdinalIgnoreCase)
            ? TicketPaperWidth.Width58Mm
            : TicketPaperWidth.Width80Mm;
    }

    [RelayCommand]
    public async Task RefreshPrintersAsync()
    {
        if (IsRefreshingPrinters)
        {
            return;
        }

        IsRefreshingPrinters = true;
        try
        {
            var printers = await _printerDiscovery.GetInstalledPrintersAsync();
            var previousSelection = SelectedPrinterName;

            _suppressSave = true;
            InstalledPrinters.Clear();
            foreach (var printer in printers)
            {
                InstalledPrinters.Add(printer);
            }

            if (!string.IsNullOrWhiteSpace(previousSelection) &&
                !InstalledPrinters.Contains(previousSelection))
            {
                InstalledPrinters.Insert(0, previousSelection);
            }

            SelectedPrinterName = previousSelection;
            HasPrinters = InstalledPrinters.Count > 0;
            _suppressSave = false;
        }
        finally
        {
            _suppressSave = false;
            IsRefreshingPrinters = false;
        }
    }

    [RelayCommand]
    private void ClearSelectedPrinter()
        => SelectedPrinterName = null;

    [RelayCommand]
    private async Task TestPrintAsync()
    {
        var currentPrefs = BuildCurrentPreferences();
        SavePreferences(currentPrefs);
        await _printWorkflow.PrintOrPreviewTestAsync(currentPrefs);
    }

    partial void OnOutputModeChanged(TicketOutputMode value) => PersistIfReady();

    partial void OnSelectedPrinterNameChanged(string? value) => PersistIfReady();

    partial void OnPaperWidthChanged(TicketPaperWidth value) => PersistIfReady();

    partial void OnAutoCutChanged(bool value) => PersistIfReady();

    private void LoadFromPreferences()
    {
        _suppressSave = true;
        try
        {
            var printing = _preferencesStorage.Load().GetPrintingPreferences();
            OutputMode = Enum.IsDefined(printing.OutputMode) ? printing.OutputMode : TicketOutputMode.Preview;
            PaperWidth = Enum.IsDefined(printing.PaperWidth) ? printing.PaperWidth : TicketPaperWidth.Width80Mm;
            AutoCut = printing.AutoCut;
            SelectedPrinterName = printing.PrinterName;

            InstalledPrinters.Clear();
            if (!string.IsNullOrWhiteSpace(printing.PrinterName))
            {
                InstalledPrinters.Add(printing.PrinterName);
            }

            HasPrinters = InstalledPrinters.Count > 0;
        }
        finally
        {
            _suppressSave = false;
        }
    }

    private PrintingPreferences BuildCurrentPreferences()
        => new(
            OutputMode: OutputMode,
            PrinterName: string.IsNullOrWhiteSpace(SelectedPrinterName) ? null : SelectedPrinterName.Trim(),
            PaperWidth: PaperWidth,
            AutoCut: AutoCut);

    private void PersistIfReady()
    {
        if (_suppressSave)
        {
            return;
        }

        SavePreferences(BuildCurrentPreferences());
        if (IsDirectPrinterMode && string.IsNullOrWhiteSpace(SelectedPrinterName))
        {
            _toast.ShowSuccess("Modo impresora directa guardado. Selecciona una impresora cuando la conectes.");
        }
    }

    private void SavePreferences(PrintingPreferences printing)
    {
        var existing = _preferencesStorage.Load();
        _preferencesStorage.Save(existing with { Printing = printing });
    }
}
