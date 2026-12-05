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
- **Producto eliminado con ticket abierto:** Si un producto se da de baja mientras ya estaba en un ticket abierto, al intentar cobrar debe rechazarse indicando que el producto fue eliminado.

## Devoluciones y Cancelaciones

- **Devolución parcial por cantidad (entera o fraccionaria):** Se puede devolver una cantidad específica de una partida (por piezas, gramos, kilos, litros, etc., enteros o decimales) sin tener que devolver toda la línea ni todo el ticket.
- **Devolución de producto con *soft delete*:** Se permite devolver un producto de un ticket pasado aunque ya haya sido dado de baja lógicamente. La devolución restaura stock internamente, mantiene el producto inactivo y no altera los precios históricos del ticket.
- **Propina y comisión bancaria:** Al realizar devoluciones de partidas en un ticket, la propina y la comisión bancaria se mantienen íntegras.

## Dinero, Ganancias y Reportes de Ventas

- **Ganancia real neta (incluyendo pérdidas):** Si un producto se vende por debajo de su costo (ej. costo `$20`, venta `$15`), genera ganancia negativa (`-$5`) y **resta** de la ganancia neta total del reporte.
- **Tickets cancelados en reportes:** Los tickets cancelados permanecen visibles en la tabla de ventas para auditoría (etiqueta `Cancelado` y total tachado), pero se excluyen de los totales del resumen (`Tickets`, `Total vendido`, `Ganancia registrada`).
- **Búsqueda en reportes:** Al filtrar el reporte por texto, los totales del resumen se recalculan únicamente sobre las ventas visibles que coinciden con el filtro.
- **Filtros por fecha:**
  - `Hoy` respeta la medianoche en hora local (aunque en UTC ya sea el día siguiente).
  - `Últimos 7 días` incluye hoy más los 6 días calendario anteriores.
  - Un rango personalizado invertido (`Desde > Hasta`) simplemente devuelve 0 resultados y resumen en `$0.00`.

## Pendientes / En evaluación

- **Descuento global por ticket:** El usuario está evaluando eliminarlo por completo del POS (manteniendo únicamente el descuento porcentual por línea). Confirmar antes de construir nueva lógica que dependa de descuento global.
