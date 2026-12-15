namespace DinaryPOS.Desktop.Common;

/// <summary>
/// Uniform vector path geometries (24x24 viewBox, Fluent-inspired outline weight)
/// for crisp, dependency-free icons on Windows and Linux.
/// </summary>
public static class AppIcons
{
    // Navigation modules
    public const string Dashboard =
        "M3 3h8v9H3V3zm2 2v5h4V5H5zm8-2h8v5h-8V3zm2 2v1h4V5h-4zM3 14h8v7H3v-7zm2 2v3h4v-3H5zm8-6h8v11h-8V10zm2 2v7h4v-7h-4z";

    public const string Pos =
        "M4 4h16a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2zm0 2v3h16V6H4zm0 5v5h16v-5H4zm2 2h4v2H6v-2zm6 0h6v2h-6v-2z";

    public const string Inventory =
        "M21 16V8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16zM12 4.15 18.04 7.6 12 11.05 5.96 7.6 12 4.15zM5 9.35l6 3.43v6.86l-6-3.43V9.35zm14 6.86-6 3.43v-6.86l6-3.43v6.86z";

    public const string Categories =
        "M3 3h8v8H3V3zm2 2v4h4V5H5zm8-2h8v8h-8V3zm2 2v4h4V5h-4zM3 13h8v8H3v-8zm2 2v4h4v-4H5zm8-2h8v8h-8v-8zm2 2v4h4v-4h-4z";

    public const string Suppliers =
        "M1 3h15v13H1V3zm2 2v9h11V5H3zm13 3h4l3 4v4h-7V8zm2 2v4h3v-1.33L19.25 10H18zM5.5 18a2.5 2.5 0 1 1 0 5 2.5 2.5 0 0 1 0-5zm13 0a2.5 2.5 0 1 1 0 5 2.5 2.5 0 0 1 0-5z";

    // Outline tag/collection icon (consistent stroke weight with sibling module icons)
    public const string SalesGroups =
        "M20.59 13.41l-7.17 7.17a2 2 0 0 1-2.83 0L2 12V2h10l8.59 8.59a2 2 0 0 1 0 2.82zM4 4v7.17l7.59 7.59 7.17-7.17L11.17 4H4zm3.5 2a1.5 1.5 0 1 1 0 3 1.5 1.5 0 0 1 0-3z";

    public const string CashRegister =
        "M2 6a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V6zm2 0v12h16V6H4zm8 2a4 4 0 1 1 0 8 4 4 0 0 1 0-8zm0 2a2 2 0 1 0 0 4 2 2 0 0 0 0-4z";

    public const string Reports =
        "M4 19h16v2H2V3h2v16zm4-2H6v-6h2v6zm5 0h-2V7h2v10zm5 0h-2v-9h2v9z";

    public const string Settings =
        "M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8zm0 2a2 2 0 1 1 0 4 2 2 0 0 1 0-4zm9.14 1.24-1.69-.29a7.4 7.4 0 0 0-.69-1.66l.99-1.4a1 1 0 0 0-.11-1.28l-1.42-1.42a1 1 0 0 0-1.28-.11l-1.4.99a7.4 7.4 0 0 0-1.66-.69l-.29-1.69A1 1 0 0 0 12.6 2h-2a1 1 0 0 0-.99.84l-.29 1.69a7.4 7.4 0 0 0-1.66.69l-1.4-.99a1 1 0 0 0-1.28.11L3.56 5.76a1 1 0 0 0-.11 1.28l.99 1.4a7.4 7.4 0 0 0-.69 1.66l-1.69.29a1 1 0 0 0-.84.99v2a1 1 0 0 0 .84.99l1.69.29c.15.58.38 1.14.69 1.66l-.99 1.4a1 1 0 0 0 .11 1.28l1.42 1.42a1 1 0 0 0 1.28.11l1.4-.99c.52.31 1.08.54 1.66.69l.29 1.69a1 1 0 0 0 .99.84h2a1 1 0 0 0 .99-.84l.29-1.69a7.4 7.4 0 0 0 1.66-.69l1.4.99a1 1 0 0 0 1.28-.11l1.42-1.42a1 1 0 0 0 .11-1.28l-.99-1.4c.31-.52.54-1.08.69-1.66l1.69-.29a1 1 0 0 0 .84-.99v-2a1 1 0 0 0-.84-.99z";

    // Shell & Utility icons
    public const string Menu =
        "M3 6h18v1.75H3V6zm0 5.125h18v1.75H3v-1.75zm0 5.125h18V18H3v-1.75z";

    public const string ThemeToggle =
        "M12 3a9 9 0 1 0 9 9 7 7 0 0 1-9-9z";

    public const string Search =
        "M10.5 3a7.5 7.5 0 1 0 4.65 13.38l4.23 4.24 1.24-1.24-4.24-4.23A7.5 7.5 0 0 0 10.5 3zm0 1.75a5.75 5.75 0 1 1 0 11.5 5.75 5.75 0 0 1 0-11.5z";

    public const string Plus =
        "M11.125 4h1.75v7.125H20v1.75h-7.125V20h-1.75v-7.125H4v-1.75h7.125V4z";

    public const string Close =
        "M6.225 4.811 4.811 6.225 10.586 12l-5.775 5.775 1.414 1.414L12 13.414l5.775 5.775 1.414-1.414L13.414 12l5.775-5.775-1.414-1.414L12 10.586 6.225 4.811z";

    // Row actions
    public const string Edit =
        "M3 17.25V21h3.75L17.81 9.94l-3.75-3.75L3 17.25zm1.75 2v-1.26l9.31-9.31 1.26 1.26-9.31 9.31H4.75zM20.71 7.04a1 1 0 0 0 0-1.41l-2.34-2.34a1 1 0 0 0-1.41 0l-1.83 1.83 3.75 3.75 1.83-1.83z";

    public const string Delete =
        "M9 3h6l1 2h4v1.75h-1.25l-1 13.1A2 2 0 0 1 15.76 21.7H8.24a2 2 0 0 1-1.99-1.85l-1-13.1H4V5h4l1-2zm-1.99 3.75.98 12.95c.01.14.12.25.25.25h7.52c.13 0 .24-.11.25-.25l.98-12.95H7.01zM10 9.5h1.5v7.5H10V9.5zm2.5 0H14v7.5h-1.5V9.5z";

    public const string Restore =
        "M12 5a7 7 0 1 1-6.58 9.36l1.64-.62a5.25 5.25 0 1 0 .64-4.99H10V10.5H4.5V5h1.75v2.27A6.98 6.98 0 0 1 12 5z";

    public const string Image =
        "M4 5a2 2 0 0 1 2-2h12a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V5zm2 0v10.59l3.3-3.3a1 1 0 0 1 1.4 0L14 15.59l1.8-1.8a1 1 0 0 1 1.4 0L18 14.59V5H6zm0 13.41V19h12v-1.59l-1.5-1.5-1.8 1.8a1 1 0 0 1-1.4 0L10 14.41l-4 4zM9.5 8a1.5 1.5 0 1 1 0 3 1.5 1.5 0 0 1 0-3z";

    // Hierarchical navigation icons
    public const string Directories =
        "M3 5a2 2 0 0 1 2-2h4.59a2 2 0 0 1 1.41.59L12.41 5H19a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5zm2 0v12h14V7h-7.41L10.17 5.59 9.59 5H5z";

    public const string Tools =
        "M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.77-3.77a6 6 0 0 1-7.94 7.94l-6.91 6.91a2.12 2.12 0 0 1-3-3l6.91-6.91a6 6 0 0 1 7.94-7.94l-3.76 3.76z";

    public const string ChevronRight =
        "M9.29 6.71a1 1 0 0 0 0 1.41L13.17 12l-3.88 3.88a1 1 0 1 0 1.41 1.41l4.59-4.59a1 1 0 0 0 0-1.41L10.7 6.7a1 1 0 0 0-1.41.01z";

    public const string ChevronDown =
        "M6.71 9.29a1 1 0 0 1 1.41 0L12 13.17l3.88-3.88a1 1 0 1 1 1.41 1.41l-4.59 4.59a1 1 0 0 1-1.41 0L6.7 10.7a1 1 0 0 1 .01-1.41z";

    public const string Purchases =
        "M6 2 3 6v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2V6l-3-4H6zm0 2h12l1.5 2h-15L6 4zm-1 4h14v12H5V8zm4 2v2a3 3 0 0 0 6 0v-2h-1.75v2a1.25 1.25 0 0 1-2.5 0v-2H9z";

    public const string InventoryCount =
        "M9 2a2 2 0 0 0-1.94 1.5H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2V5.5a2 2 0 0 0-2-2h-2.06A2 2 0 0 0 15 2H9zm0 1.75h6a.25.25 0 0 1 .25.25v1a.25.25 0 0 1-.25.25H9a.25.25 0 0 1-.25-.25V4A.25.25 0 0 1 9 3.75zM5 5.25h2.06A2 2 0 0 0 9 6.75h6a2 2 0 0 0 1.94-1.5H19a.25.25 0 0 1 .25.25v14a.25.25 0 0 1-.25.25H5a.25.25 0 0 1-.25-.25v-14a.25.25 0 0 1 .25-.25zm10.65 5.65-4.7 4.7-2.6-2.6-1.24 1.24 3.84 3.84 5.94-5.94-1.24-1.24z";

    public const string ArrowLeft =
        "M19 11.125H7.83l4.88-4.88-1.24-1.24L4.47 12l7 7 1.24-1.24-4.88-4.88H19v-1.755z";

    public const string CheckCircle =
        "M12 2a10 10 0 1 0 10 10A10 10 0 0 0 12 2zm0 1.75A8.25 8.25 0 1 1 3.75 12 8.25 8.25 0 0 1 12 3.75zm-1.15 10.65-2.6-2.6-1.24 1.24 3.84 3.84 6.6-6.6-1.24-1.24-5.36 5.36z";

    public const string Eye =
        "M12 5C6.5 5 2.1 8.4 1 12c1.1 3.6 5.5 7 11 7s9.9-3.4 11-7c-1.1-3.6-5.5-7-11-7zm0 12.25c-4.4 0-8.1-2.55-9.15-5.25C3.9 9.3 7.6 6.75 12 6.75S20.1 9.3 21.15 12c-1.05 2.7-4.75 5.25-9.15 5.25zM12 8.5A3.5 3.5 0 1 0 15.5 12 3.5 3.5 0 0 0 12 8.5zm0 5.25A1.75 1.75 0 1 1 13.75 12 1.75 1.75 0 0 1 12 13.75z";

    public const string Expenses =
        "M5 3h14a1 1 0 0 1 1 1v17l-2.5-1.5L15 21l-3-1.5L9 21l-2.5-1.5L4 21V4a1 1 0 0 1 1-1zm1 2v13.09l.5.3L9 19.62l3-1.5 3 1.5 2.5-1.23.5-.3V5H6zm2 3h8v1.75H8V8zm0 3.5h8v1.75H8V11.5zm0 3.5h5v1.75H8V15z";

    public const string Warning =
        "M12 2 2 19.5h20L12 2zm0 3.5L19 17.75H5L12 5.5zM11.125 9.5v4.5h1.75V9.5h-1.75zm0 5.75v1.75h1.75v-1.75h-1.75z";

    public const string Repeat =
        "M17 2 21 6l-4 4V7H7v5H5V5h12V2zM7 22l-4-4 4-4v3h10v-5h2v7H7v3z";

    public const string CalendarClock =
        "M7 2h1.75v2h6.5V2H17v2h2a2 2 0 0 1 2 2v13a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2V2zm12 6H5v11h14V8zm-7.75 2H13v4l3 1.75-.9 1.5-3.85-2.25V10z";

    public const string Upload =
        "M12 3 6.5 8.5l1.24 1.24 3.385-3.385V16h1.75V6.355l3.385 3.385L17.5 8.5 12 3zM4 18.25V20h16v-1.75H4z";

    public const string Download =
        "M12 15.5 6.5 10l1.24-1.24 3.385 3.385V3h1.75v9.145l3.385-3.385L17.5 10 12 15.5zM4 18.25V20h16v-1.75H4z";

    public const string Swap =
        "M6.99 11 3 15l3.99 4v-3H14v-2H6.99v-3zM21 9l-3.99-4v3H10v2h7.01v3L21 9z";

    public const string Barcode =
        "M2 5h2v14H2V5zm3 0h1v14H5V5zm2 0h2v14H7V5zm3 0h1v14h-1V5zm2 0h2v14h-2V5zm3 0h1v14h-1V5zm2 0h1v14h-1V5zm2 0h3v14h-3V5z";

    public const string Users =
        "M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zm0-6.25A2.25 2.25 0 1 1 6.75 7 2.25 2.25 0 0 1 9 4.75zM16 11a3 3 0 1 0 0-6 3 3 0 0 0 0 6zm0-4.25A1.25 1.25 0 1 1 14.75 8 1.25 1.25 0 0 1 16 6.75zM2 19.25C2 15.9 5.05 13.5 9 13.5s7 2.4 7 5.75V21H2v-1.75zm1.75 0V19.25h10.5c-.22-2.08-2.42-4-5.25-4s-5.03 1.92-5.25 4zM17.5 19.25V21H22v-1.75c0-2.54-1.89-4.53-4.63-5.23l-.45 1.7c1.94.5 3.33 1.77 3.33 3.53h-2.75z";

    public const string Logout =
        "M10 3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h5v-1.75H5V4.75h5V3zm5.5 4.25-1.24 1.24 2.63 2.635H9v1.75h7.89l-2.63 2.635 1.24 1.24L20.75 12 15.5 7.25z";

    // Settings & Appearance icons (24x24 viewBox)
    public const string Palette =
        "M12 2a10 10 0 0 0 0 20 2.5 2.5 0 0 0 2.5-2.5c0-.61-.23-1.2-.64-1.67-.39-.44-.11-1.08.48-1.08H16a6 6 0 0 0 6-6c0-4.96-4.48-8.75-10-8.75zm4 13h-1.66a2.33 2.33 0 0 0-1.76 3.86c.1.12.17.27.17.44a.75.75 0 0 1-.75.75 8.25 8.25 0 1 1 0-16.5c4.54 0 8.25 3.13 8.25 7A4.25 4.25 0 0 1 16 15zm-9.5-4.5a1.5 1.5 0 1 0 0-3 1.5 1.5 0 0 0 0 3zm3-3a1.5 1.5 0 1 0 0-3 1.5 1.5 0 0 0 0 3zm5 0a1.5 1.5 0 1 0 0-3 1.5 1.5 0 0 0 0 3zm3 3a1.5 1.5 0 1 0 0-3 1.5 1.5 0 0 0 0 3z";

    public const string Store =
        "M4 4h16v2H4V4zm16 3H4l-1 5v2h1v6h10v-6h4v6h2v-6h1v-2l-1-5zm-8 11H6v-4h6v4zm-7.14-6 .6-3h13.08l.6 3H4.86z";

    public const string Printer =
        "M6 3h12v4h2a2 2 0 0 1 2 2v6a2 2 0 0 1-2 2h-2v4H6v-4H4a2 2 0 0 1-2-2V9a2 2 0 0 1 2-2h2V3zm1.75 1.75V7h8.5V4.75h-8.5zM6 15.25V13h12v2.25h2a.25.25 0 0 0 .25-.25V9a.25.25 0 0 0-.25-.25H4a.25.25 0 0 0-.25.25v6a.25.25 0 0 0 .25.25h2zm1.75-.5v4.5h8.5v-4.5h-8.5zM17 10.5a1 1 0 1 1 0 2 1 1 0 0 1 0-2z";

    public const string LicenseKey =
        "M14.5 3a6.5 6.5 0 0 0-6.16 8.58L2.5 17.42V21h3.58l1.25-1.25V18h1.75v-1.75h1.75l1.59-1.59A6.5 6.5 0 1 0 14.5 3zm0 1.75a4.75 4.75 0 1 1-3.13 8.32l-.6-.53-1.92 1.92v1.54H7.1v1.5H5.35l-1.1 1.1v-1.45l5.99-5.99-.37-.71A4.75 4.75 0 0 1 14.5 4.75zm1.25 2.5a1.25 1.25 0 1 0 0 2.5 1.25 1.25 0 0 0 0-2.5z";

    public const string Sun =
        "M12 7a5 5 0 1 0 0 10 5 5 0 0 0 0-10zm0 1.75a3.25 3.25 0 1 1 0 6.5 3.25 3.25 0 0 1 0-6.5zM11.125 2h1.75v3h-1.75V2zm0 17h1.75v3h-1.75v-3zM2 11.125h3v1.75H2v-1.75zm17 0h3v1.75h-3v-1.75zM4.93 6.17l1.24-1.24 2.12 2.12-1.24 1.24-2.12-2.12zm10.78 10.78 1.24-1.24 2.12 2.12-1.24 1.24-2.12-2.12zm2.12-12.02 1.24 1.24-2.12 2.12-1.24-1.24 2.12-2.12zM7.05 15.71l1.24 1.24-2.12 2.12-1.24-1.24 2.12-2.12z";

    public const string SystemMonitor =
        "M4 4h16a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2h-7v1.5h3.5V21h-9v-1.5H11V18H4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2zm0 1.75a.25.25 0 0 0-.25.25v10a.25.25 0 0 0 .25.25h16a.25.25 0 0 0 .25-.25V6a.25.25 0 0 0-.25-.25H4z";

    public const string Check =
        "M9.55 17.54 4.41 12.4l1.24-1.24 3.9 3.9 8.8-8.8 1.24 1.24-10.04 10.04z";
}
