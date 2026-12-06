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

## Devoluciones y Cancelaciones

- **Devolución parcial por cantidad (entera o fraccionaria):** Se puede devolver una cantidad específica de una partida (por piezas, gramos, kilos, litros, etc., enteros o decimales) sin tener que devolver toda la línea ni todo el ticket.
- **Devolución de producto con *soft delete*:** Se permite devolver un producto de un ticket pasado aunque ya haya sido dado de baja lógicamente. La devolución restaura stock internamente, mantiene el producto inactivo y no altera los precios históricos del ticket.

## Dinero, Ganancias y Reportes de Ventas

- **Ganancia real neta (incluyendo pérdidas):** Si un producto se vende por debajo de su costo (ej. costo `$20`, venta `$15`), genera ganancia negativa (`-$5`) y **resta** de la ganancia neta total del reporte.
- **Tickets cancelados en reportes:** Los tickets cancelados permanecen visibles en la tabla de ventas para auditoría (etiqueta `Cancelado` y total tachado), pero se excluyen de los totales del resumen (`Tickets`, `Total vendido`, `Ganancia registrada`).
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
