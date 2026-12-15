using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Settings;

public sealed class SettingsPlaceholderTabViewModel : PageViewModelBase
{
    public SettingsPlaceholderTabViewModel(
        string moduleKey,
        string title,
        string subtitle,
        string iconData,
        IReadOnlyList<string> plannedCapabilities)
    {
        ModuleKey = moduleKey;
        Title = title;
        Subtitle = subtitle;
        IconData = iconData;
        PlannedCapabilities = plannedCapabilities;
    }

    public override string ModuleKey { get; }

    public override string Title { get; }

    public override string Subtitle { get; }

    public override string IconData { get; }

    public override string StatusLabel => "Próximamente";

    public override IReadOnlyList<string> PlannedCapabilities { get; }
}
