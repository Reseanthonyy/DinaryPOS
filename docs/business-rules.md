# DinaryPOS — Reglas de Negocio Confirmadas

Documento vivo con las decisiones de negocio confirmadas por el dueño del producto. Antes de implementar módulos nuevos o pruebas, consultar este archivo; si un escenario no está cubierto aquí, **preguntar al usuario antes de asumir**.

## Catálogo e Inventario

- **Stock negativo permitido:** Un producto puede venderse aunque su stock esté en cero, en negativo o llegue a negativo al completar la venta.
- **Precio de venta en `$0.00`:** Se permite vender productos con precio `$0.00` (liquidaciones, cortesías, ofertas).
- **Eliminación lógica (*soft delete*):** Al eliminar un producto, se marca como inactivo (`IsActive = false`) para ocultarlo del catálogo activo y bloquear nuevas ventas, sin alterar nunca el historial de tickets ya cobrados.
- **Grupos de venta / Favoritos:** Desvincular un producto de un grupo o eliminar el grupo nunca elimina el producto del catálogo.

## Punto de Venta (POS) y Carrito

- **Líneas unificadas por producto:** Escanear o agregar varias veces el mismo producto siempre se suma en una sola línea del ticket. Si el cajero editó manualmente el precio o descuento de esa línea y vuelve a agregar el mismo producto, la cantidad sigue sumándose en esa misma línea conservando el ajuste manual.
- **Mayoreo vs. precio manual:** Cuando la cantidad alcanza el mínimo de mayoreo, el precio baja automáticamente al precio de mayoreo. Si el cajero modifica el precio manualmente, el precio manual prevalece y el mayoreo deja de aplicarse automáticamente en esa línea aunque siga aumentando la cantidad.
- **IVA:** El precio de venta se toma **sin IVA**. Si el producto tiene tasa de IVA configurada, el IVA se calcula y se suma encima del precio base.
- **Descuentos, propinas y comisiones:** Solo existe **descuento porcentual por línea** (en el ajuste de precio del producto en el carrito). No hay descuento global al ticket, propina ni comisión bancaria, ni gestión de mesas/vendedores en POS.
- **Producto eliminado con ticket abierto:** Si un producto se da de baja mientras ya estaba en un ticket abierto, al intentar cobrar debe rechazarse indicando que el producto fue eliminado.
- **Modo dual de búsqueda y escáner (`Lupa` ↔ `Código de barras`):** Al abrir o regresar a Punto de Venta, inicia siempre en modo **Lupa** (escritura manual habilitada y desplegable de resultados). Al alternar al botón **Código de barras**, se bloquea la escritura manual de teclado y se capturan automáticamente en toda la vista las ráfagas rápidas de lectores HID seguidas de `Enter` o `Tab`. Cuando un código o búsqueda no tiene coincidencias, se muestra un aviso contextual no bloqueante debajo de la barra con auto-ocultado (~3.5 s) sin abrir modales; en modo Lupa además se muestra estado *"Sin resultados"* en el desplegable y se limpia la caja al confirmar con `Enter`.
- **Navegación por teclado en desplegable de búsqueda:** Cuando el desplegable de resultados está abierto, el primer resultado queda resaltado por defecto; `↑` / `↓` mueven la selección (sincronizada con el puntero del mouse) y `Enter` agrega el producto resaltado.
- **Ajuste rápido `+` / `-` sobre último producto:** Presionar `+` o `-` ajusta silenciosamente la cantidad del último producto agregado o escaneado en el ticket activo (`1` unidad o `0.5` en granel). Al llegar a `0` con `-`, elimina la línea y retrocede al producto anterior del ticket; re-escanear o volver a agregar un producto ya existente lo convierte nuevamente en el último producto.
- **Distribución de acciones de cobro:** Debajo del total, la primera fila muestra **Cotizar** y **Por pagar** (marcadores deshabilitados *Próximamente*) a la izquierda y **Pago (`F12`)** a la derecha; debajo de **Pago** y con el mismo ancho se ubica **Pago rápido (`F11`)**.

## Devoluciones y Cancelaciones

- **Devolución parcial por cantidad (entera o fraccionaria):** Se puede devolver una cantidad específica de una partida (por piezas, gramos, kilos, litros, etc., enteros o decimales) sin tener que devolver toda la línea ni todo el ticket.
- **Devolución de producto con *soft delete*:** Se permite devolver un producto de un ticket pasado aunque ya haya sido dado de baja lógicamente. La devolución restaura stock internamente, mantiene el producto inactivo y no altera los precios históricos del ticket.

## Dinero, Ganancias y Reportes de Ventas

- **IVA y base de utilidad:** Las **Ventas** muestran el total cobrado al cliente (incluyendo IVA cuando aplica), mientras que la **Utilidad bruta** y el porcentaje de **Rentabilidad bruta (`%`)** se calculan sobre el **Subtotal sin IVA** menos el costo registrado.
- **Costo `null` o `$0.00` tratados como "sin costo registrado":** Tanto los productos sin precio de compra (`null`) como aquellos con costo `$0.00` se excluyen del cálculo de utilidad (`Profit = null`) y del denominador de rentabilidad bruta (`%`), contabilizándose en el aviso de artículos sin costo para evitar márgenes artificiales del `100%`.
- **Ganancia real neta (incluyendo pérdidas):** Si un producto con costo `> $0.00` se vende por debajo de su costo (ej. costo `$20`, venta `$15`), genera ganancia negativa (`-$5`) y **resta** de la ganancia neta total del reporte.
- **Devoluciones y cancelaciones en fechas posteriores:** Toda devolución parcial o cancelación ajusta el ticket original en su fecha de venta (conservando la coincidencia exacta por fecha entre Tablero y Reporte de Ventas). Los tickets cancelados permanecen visibles en el historial para auditoría (etiqueta `Cancelado` y total tachado), pero se excluyen de los totales del resumen (`Tickets`, `Total vendido`, `Ganancia registrada`).
- **Búsqueda en reportes:** Al filtrar el reporte por texto, los totales del resumen se recalculan únicamente sobre las ventas visibles que coinciden con el filtro.
- **Filtros por fecha:**
  - `Hoy` respeta la medianoche en hora local (aunque en UTC ya sea el día siguiente).
  - `Últimos 7 días` incluye hoy más los 6 días calendario anteriores.
  - Un rango personalizado invertido (`Desde > Hasta`) simplemente devuelve 0 resultados y resumen en `$0.00`.

## Compras y Abastecimiento

- **Borradores vs. compras concluidas:**
  - `Guardar compra` guarda o actualiza un borrador (`Draft`) sin modificar stock ni precios del catálogo; los borradores se pueden editar o eliminar en cualquier momento.
  - `Guardar y agregar stock` concluye la compra (`Completed`), suma inventario, actualiza costos/precios de venta y la mueve a **Compras realizadas** (solo historial de consulta, sin cancelación).
- **Proveedor opcional y filtro independiente:** Cada compra puede asociarse opcionalmente a un proveedor (cabecera `#C00001` + nota/referencia opcional). El checkbox *"Solo productos de este proveedor"* filtra la tabla de captura sin borrar cantidades ya capturadas de otros productos.
- **Regalos / bonificaciones y costo efectivo:** En cada partida se pueden registrar piezas de regalo (`BonusQuantity >= 0`). Al stock entra `Cantidad + Regalo`, el subtotal cobra solo `Cantidad × P. Compra`, y si *"Prorratear costo con piezas de regalo"* está activo, el costo unitario efectivo se calcula como `Subtotal / (Cantidad + Regalo)` (permite `P. Compra = $0.00`).
- **Promediar precio compra (activado por defecto):** Si el stock previo es `> 0` y el producto ya tenía costo registrado, calcula el promedio ponderado `((stock_previo × costo_anterior) + (cant_recibida × costo_efectivo)) / (stock_previo + cant_recibida)`. Si el stock previo es `<= 0`, no tenía costo previo o la opción está desactivada, aplica directo el costo efectivo de la compra.
- **Productos eliminados (*soft delete*):** Si un producto guardado en un borrador fue eliminado del catálogo, al intentar dar clic en `Guardar y agregar stock` debe bloquearse e indicar qué producto quitar antes de concluir.
- **Sesión persistente, sincronización y auto-guardado:** Cambiar entre Compras, Punto de Venta y Productos conserva intacta la compra abierta en memoria y sincroniza en vivo existencias, altas nuevas y bajas al volver. Pulsar `Regresar` con cambios sin guardar pide confirmación; cerrar la ventana (`X`) con cambios pendientes auto-guarda silenciosamente el borrador en SQLite.
- **Escaneo rápido y alerta preventiva de precios:** Escanear un código exacto en el buscador de Nueva compra (`Enter`) suma `+1` en `COMPRAS`. Al dar clic en `Guardar y agregar stock`, si algún producto pagado (`Cantidad > 0`) tiene `P. Compra = $0.00` o `P. Compra > P. Venta`, muestra una confirmación rápida no bloqueante antes de concluir.

## Gastos y Gastos Programados

- **Categorías editables con semillas:** Se precargan categorías iniciales (*Renta*, *Servicios*, *Insumos y bolsas*, *Sueldos*, *Mantenimiento*, *Otros*). Todas se pueden renombrar o eliminar; si se elimina una categoría en uso, los gastos existentes se conservan intactos como *"Sin categoría"* (`SetNull`).
- **Captura rápida sin forma de pago:** Cada gasto registra concepto, categoría opcional, monto (`> $0.00`), fecha del gasto, clasificación (`Único`, `Mensual fijo`, `Mensual variable`) y nota opcional, sin pedir forma de pago.
- **Edición, eliminación definitiva y repetición:** Cualquier gasto del historial puede editarse o eliminarse definitivamente con confirmación (sin auditoría de cancelaciones tachadas). Se permiten fechas pasadas y futuras en gastos manuales y múltiples gastos idénticos el mismo día. El botón **Repetir** precarga un nuevo gasto idéntico con la fecha de hoy para capturar recibos recurrentes en segundos.
- **Gastos programados (100% offline):** Permiten configurar reglas con periodicidad (`Semanal`, `Quincenal`, `Mensual`, `Bimestral`, `Anual`):
  - **Fecha inicial válida:** Al crear una regla nueva no se permite fecha de próximo vencimiento anterior a hoy (`NextDueDate >= Hoy`) para evitar generar meses atrasados por error de calendario.
  - **Fijo automático:** Al abrir la aplicación o entrar a Gastos, si la fecha de vencimiento ya llegó o pasó (`NextDueDate <= Hoy`), el gasto se registra automáticamente en el Historial (hasta un tope de seguridad de **12 periodos** si la app estuvo cerrada varios meses), avanza su próxima fecha al siguiente periodo y notifica discretamente. Si luego se elimina ese gasto generado, no se vuelve a regenerar para el mismo periodo.
  - **Variable con recordatorio (o fijo manual):** Desde 3 días antes de su vencimiento (y si ya venció) aparece en el banner superior de pendientes con opciones para **Registrar pago** (capturando el monto real del recibo y avanzando el periodo) u **Omitir periodo**.
  - **Reactivación sin cobros atrasados:** Si se pausa un gasto programado y se reactiva meses después, no cobra los meses en pausa; avanza automáticamente `NextDueDate` al siguiente vencimiento vigente (`>= Hoy`) respetando su día de cobro.

## Mermas

- **Espejo de Compras (borradores vs. concluidas):** `Guardar borrador` guarda o actualiza la captura (`Draft`, folio `#M00001`) sin modificar el inventario; `Concluir merma` descuenta el stock, congela el costo unitario y precio venta vigentes para histórico y la mueve a **Mermas concluidas**.
- **Captura minimalista (5 columnas):** Tabla con `Código`, `Nombre`, `Proveedor`, `Existencias` y `Merma` (entero o decimal para granel, resaltado en azul cuando `> 0`), sin motivos obligatorios ni columna *Bloquear*. Incluye escaneo rápido (`Enter` → `+1`; si hay un proveedor filtrado y se escanea un producto de otro proveedor, suma `+1` y cambia el filtro a *"Todos los proveedores"*), filtro por proveedor y toggle *"Solo capturados"* (activo por defecto al editar un borrador).
- **Alerta preventiva al concluir:** Al dar clic en `Concluir merma`, si algún producto capturado tiene `Merma > Existencias` o `Costo = $0.00`, muestra una confirmación rápida no bloqueante antes de concluir definitivamente.
- **Piso de stock en `0` al concluir:** Si la merma supera las existencias actuales en el sistema (ej. existencias `2`, merma `3`), se registra la cantidad real perdida en el costo de la merma y el stock baja como mínimo a `0` sin quedar en negativo (si el producto ya estaba en negativo por ventas previas, no suma stock fantasma).
- **Productos eliminados (*soft delete*):** Si un producto guardado en borrador fue dado de baja del catálogo, al intentar concluir la merma se bloquea indicando qué producto quitar.
- **Historial solo lectura:** Las **Mermas concluidas** solo permiten consulta de detalle (botón de ojo con costo perdido y precio venta de referencia), sin edición ni cancelación.
- **Sesión persistente multitarea:** Cambiar entre Mermas, Punto de Venta y Productos conserva abierta la merma en edición, sincroniza existencias/altas/bajas al volver, pide confirmación en `Regresar` si hay cambios sin guardar y auto-guarda silenciosamente el borrador al cerrar la ventana (`X`).

## Importación de Catálogo (CSV / Excel)

- **Formatos y mapeo flexible:** Soporta archivos `.xlsx` y `.csv` (UTF-8 y Windows-1252/Latin-1, delimitadores `,`, `;` o tabulador). Auto-detecta la fila de encabezados (por ejemplo si la fila 1 es un título y la fila 2 contiene los encabezados) y permite mapear cada columna manualmente o marcarla como *"Ignorar columna"* (ej. `pedidos`, `TL`).
- **Códigos de barras y detección de anomalías:** Conserva los códigos de barras tal cual (incluyendo letras, `-`, `'`, `#`) para no romper coincidencias con lectores físicos, quitando únicamente espacios externos y el apóstrofe inicial de escape de Excel (`'7501...` → `7501...`). Resalta en amarillo en vista previa símbolos inusuales o filas posiblemente invertidas (`Código ↔ Nombre`) ofreciendo intercambio `⇄` y edición en línea antes de guardar.
- **Existentes y duplicados:** Permite elegir entre **Omitir existentes** *(por defecto)* o **Actualizar existentes** buscando coincidencia por código de barras activo. Códigos duplicados dentro del mismo archivo se marcan como error para corregir o excluir.
- **Proveedores, categorías y valores por defecto:** Crea automáticamente los proveedores y categorías faltantes sin duplicar por mayúsculas o acentos. Si no se mapea unidad de medida, usa `Pieza (pz)`.
- **Existencias negativas y celdas vacías:** Las existencias negativas se importan como `0` por defecto (configurable antes de importar). Precio compra y stock mínimo vacíos → `null`; precio venta vacío → `$0.00` (con advertencia). Al confirmar, importa todas las filas válidas y omite las que sigan con error, mostrando resumen exacto.
- **Ordenamiento, virtualización y progreso en lotes:** La vista previa ordena por defecto **Errores → Advertencias → Listos** (manteniendo el número de fila original dentro de cada grupo, con opción a cambiar a orden original del archivo y filtros por `Todos`, `Con advertencias / errores` o `Solo errores`), y utiliza la barra de paginación reutilizable (`10 / 25 / 50 / 100 / Todos`, por defecto `25`) importando al confirmar todas las filas válidas de todas las páginas. La lectura de `.xlsx` se realiza en streaming descartando celdas vacías de formato Excel, y la persistencia en SQLite se ejecuta en lotes transaccionales reportando progreso real en pantalla.

## Paginación, Filtrado y Ordenamiento en Catálogo de Productos

- **Paginación reutilizable:** El catálogo de Productos (y la vista previa del Importador) muestran por defecto `25` registros por página (`10 / 25 / 50 / 100 / Todos`), con navegación `Anterior` / páginas numeradas con elipsis (`1 2 3 4 5 … N`) / `Siguiente` y resumen `Mostrando X–Y de Z`. En Productos la paginación se ejecuta sobre SQLite con desempate determinístico por `Id`.
- **Filtro y presentación limpia en Productos:** El listado principal filtra por búsqueda de texto, estado (`Todos` / `Stock bajo`) y **Proveedor** (`Todos los proveedores`), mostrando totales globales de `Total` y `Stock bajo`, y omitiendo el cuadro de inicial/miniatura antes del nombre para mantener las filas alineadas.
- **Ordenamiento por columna (`↑` / `↓`):** Todos los encabezados de datos en Productos (`Código`, `Nombre`, `Proveedor`, `P. Compra`, `P. Venta`, `Mínimo`, `Existencias`, `Referencia`) son clicables para ordenar ascendente o descendentemente todo el catálogo filtrado antes de paginar.
- **Numeración `#`, selección múltiple y acciones masivas en Productos:** La tabla inicia con la columna `#` (consecutivo global según la página, ej. `26–50` en página 2) y una casilla `CheckBox` por fila más casilla maestra en el encabezado. Al marcar el encabezado se seleccionan todos los productos de la página visible y, si existen más páginas en el filtro actual, aparece la opción explícita *"Seleccionar los N productos del filtro actual"* para abarcar el catálogo filtrado completo con seguridad. La selección se conserva al navegar entre páginas y se limpia al cambiar búsqueda o filtros. Desde el menú **Acciones (N)** se puede **Vincular proveedor** (o dejar *Sin proveedor*), **Cambiar unidad de medida**, **Asignar categoría** (o *Sin categoría*), **Agregar a grupo de venta** o **Eliminar seleccionados** previa confirmación.

## Tablero e Inteligencia de Negocios

- **Periodos del Tablero:** Soporta `Hoy` (medianoche local a fin del día), `7 días` (hoy más los 6 días calendario previos) y `Este mes` (del día 1 del mes local actual hasta hoy en ventas/compras/mermas, y del día 1 al último día del mes en Gastos para coincidir con Historial de Gastos).
- **Ventas del periodo y comparación:** Suma `Sale.Total` cobrado de ventas con `Status == Completed` (neto de devoluciones parciales; excluye canceladas), mostrando número de tickets, ticket promedio y variación porcentual contra el periodo inmediato anterior equivalente (`Este mes` compara **MTD vs. MTD**, es decir, mismos días transcurridos del mes anterior acotados al fin de mes en meses cortos como febrero).
- **Rentabilidad bruta (`%`):** Se calcula sobre Subtotal sin IVA como `(Utilidad bruta / Subtotal activo con costo > $0.00) × 100` (a 1 decimal), acompañada del monto de utilidad bruta en moneda y un aviso cuando existan renglones vendidos con costo `null` o `$0.00`.
- **Gastos del periodo:** Suma `Expense.Amount` cuya `ExpenseDate` cae dentro del periodo seleccionado (`1..fin de mes` en `Este mes`); si existen mermas concluidas en ese rango (`TotalCostLoss > $0`), muestra su referencia informativa aparte en el subtítulo sin sumarla al total de Gastos.
- **Valor del inventario a costo:** Suma `CurrentStock × PurchasePrice` únicamente para productos activos con `CurrentStock > 0` y `PurchasePrice > 0`, evitando que existencias en negativo resten valor patrimonial al resto del inventario.
- **Gráfica Ventas vs. Compras:** Compara el flujo de ingresos por ventas completadas (`SoldAtUtc`) contra egresos por compras concluidas (`PurchaseStatus.Completed`, usando `CompletedAtUtc ?? UpdatedAtUtc`), agrupado por hora en `Hoy` y por día calendario en `7 días` y `Este mes`.
- **Desabasto / bajo stock priorizado por rotación:** Lista productos activos con `CurrentStock <= 0` o `(MinStock > 0 && CurrentStock <= MinStock)`, ordenados primero por mayor cantidad de unidades vendidas en los últimos 30 días (desempate por menor existencia y nombre) para atender primero los faltantes que más afectan la venta diaria.
- **Top productos del periodo:** Muestra los 8 productos con mayor importe vendido neto (descontando devoluciones parciales) en ventas completadas del periodo, con cantidad vendida, importe y utilidad bruta.
