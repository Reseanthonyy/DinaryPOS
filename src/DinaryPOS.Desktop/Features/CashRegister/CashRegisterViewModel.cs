using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.CashRegister;

public sealed class CashRegisterViewModel : PageViewModelBase
{
    public override string ModuleKey => "cash-register";

    public override string Title => "Cortes de Caja";

    public override string Subtitle => "Turnos de caja, fondo inicial, entradas/retiros de efectivo y cortes X / Z.";

    public override string IconData => AppIcons.CashRegister;

    public override IReadOnlyList<string> PlannedCapabilities =>
    [
        "Apertura de turno con fondo inicial y control de caja activa",
        "Registro de entradas y salidas de efectivo con motivo obligatorio",
        "Corte X (parcial) y Corte Z (cierre con arqueo esperado vs contado)",
        "Historial auditable de turnos cerrados y comprobante simulado",
    ];
}
