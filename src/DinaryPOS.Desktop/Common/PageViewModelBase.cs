namespace DinaryPOS.Desktop.Common;

/// <summary>
/// Base class for top-level navigable module pages hosted inside the main shell.
/// </summary>
public abstract class PageViewModelBase : ViewModelBase
{
    public abstract string ModuleKey { get; }

    public abstract string Title { get; }

    public abstract string Subtitle { get; }

    public bool HasSubtitle => !string.IsNullOrWhiteSpace(Subtitle);

    public abstract string IconData { get; }

    public virtual string StatusLabel => "En planeación";

    public virtual bool IsPriorityModule => false;

    public virtual IReadOnlyList<string> PlannedCapabilities => [];

    public virtual void OnNavigatedTo()
    {
    }
}
