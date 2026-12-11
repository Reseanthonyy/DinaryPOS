using System.Data.Common;
using Avalonia.Controls;

namespace DinaryPOS.Desktop.Shell;

public partial class MainWindow : Window
{
    private bool _allowClose;
    private bool _isAutoSavingBeforeClose;

    public MainWindow()
    {
        InitializeComponent();
    }

    public void CloseWithoutAutoSave()
    {
        _allowClose = true;
        Close();
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);

        if (_allowClose || _isAutoSavingBeforeClose || e.Cancel)
        {
            if (_isAutoSavingBeforeClose)
            {
                e.Cancel = true;
            }

            return;
        }

        if (DataContext is MainWindowViewModel vm && vm.HasPendingAutoSave)
        {
            e.Cancel = true;
            _isAutoSavingBeforeClose = true;
            try
            {
                await vm.AutoSavePendingDraftsAsync();
            }
            catch (Exception ex) when (ex is DbException or InvalidOperationException or OperationCanceledException)
            {
                // Never block closing the app if local auto-save fails unexpectedly
            }
            finally
            {
                _allowClose = true;
                _isAutoSavingBeforeClose = false;
                Close();
            }
        }
    }
}
