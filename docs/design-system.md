# DinaryPOS — Sistema de Diseño y Estándares de Interfaz

Guía visual oficial de **DinaryPOS**, fundamentada en **Microsoft Fluent 2 / WinUI 3**, principios de legibilidad de **Nielsen Norman Group (NN/g)** y accesibilidad **WCAG 2.2 AA** para aplicaciones de escritorio de uso continuo en comercio minorista.

---

## 1. Sistema de Color y Regla 60-30-10

- **Distribución visual:** ~60% fondos base neutros, ~30% superficies/controles neutros y máximo **≤ 10%** para el acento primario e indicadores semánticos.
- **Sin colores arbitrarios en vistas:** Usar exclusivamente recursos `DynamicResource` definidos en [AppStyles.axaml](file:///home/reseanthonyy/Projects/Personales/DinaryPOS/src/DinaryPOS.Desktop/Themes/AppStyles.axaml). Prohibido usar hexadecimales fijos, degradados decorativos o efectos *glassmorphism*.
- **Prevención de halación en modo oscuro:** Nunca usar negro puro (`#000000`) ni blanco puro (`#FFFFFF`) en textos de lectura; usar grises carbón (`#202020` / `#272727`) y texto suave (`#F3F3F3`).
- **Tema predeterminado y persistencia:** El arranque predeterminado utiliza tema **Claro (`Light`)** (polaridad positiva para legibilidad en punto de venta iluminado) y acento **Cian (`Teal`)**. Desde **Configuración > Apariencia** el usuario puede elegir entre **Claro**, **Oscuro** o **Seguir al sistema**, además de **7 paletas de acento calibradas** (`Cian`, `Azul`, `Índigo`, `Esmeralda`, `Terracota`, `Frambuesa` y `Grafito`) con contraste WCAG 2.2 AA en ambos modos; las preferencias se persisten localmente en `preferences.json`.
- **Nunca depender solo del color:** Todo estado de éxito, advertencia, stock bajo o error debe incluir etiqueta descriptiva o icono además del color.

### Contraste mínimo WCAG 2.2 AA (`>= 4.5:1` en texto normal)

| Rol de color | Claro (`Light`) | Oscuro (`Dark`) | Uso permitido |
| :--- | :--- | :--- | :--- |
| **Primario (Acento)** | `#0F766E` | `#0F766E` (CTA) / `#2DD4BF` (texto/link) | Botón principal por vista, indicador activo |
| **Éxito** | `#E6F4EA` / `#137333` | `#193124` / `#6CCB5F` | Stock saludable, operaciones concluidas |
| **Advertencia** | `#FEF3C7` / `#92400E` | `#382B14` / `#F5C242` | Stock bajo, avisos no bloqueantes |
| **Peligro / Error** | `#FDECEC` / `#C42B1C` | `#3B1D1E` / `#FF99A4` | Validaciones bloqueantes, stock negativo, borrar |
| **Texto atenuado (`TextMutedBrush`)** | `#616161` | `#9E9E9E` | Encabezados de tabla, ayudas y subtítulos |

---

## 2. Escala Tipográfica Oficial (Windows 11 Type Ramp)

- **Tamaño mínimo legible:** `12 px` Regular para texto de interfaz y encabezados de tabla (evitar textos menores a `12 px` salvo micro-etiquetas secundarias indispensables).
- **Redacción (*Sentence case*):** Usar tipo oración en títulos de vista, botones y encabezados de tabla (`Código`, `Nombre`, `Precio venta`) para acelerar la lectura visual; evitar frases largas en `TODO MAYÚSCULAS`.
- **Números tabulares (`+tnum`):** Todo monto monetario (`$`), subtotal, total, existencia, mínimo, código numérico o consecutivo `#` debe aplicar `Classes="numeric"` para alinear columnas dígito a dígito.

| Estilo (`Classes`) | Tamaño | Peso | Uso |
| :--- | :--- | :--- | :--- |
| `caption` | `12 px` | Regular | Ayudas, pies de tabla, encabezados secundarios (`table-header` / `table-header-btn`) |
| `body` | `13 px` | Regular | Texto estándar de filas, formularios y descripciones |
| `body-strong` | `13 px` | SemiBold | Nombres de productos, totales de fila, subtítulos clave |
| `subtitle` | `15 px` | SemiBold | Títulos de tarjetas y bloques internos |
| `title` | `18 px` | SemiBold | Encabezado principal de módulo o diálogo |
| `display` | `24 px` | Bold | Total a cobrar en Caja o cifras principales de cierre |
| `numeric` | Heredado | `+tnum` | Alineación tabular fija para dinero, cantidades y códigos |

---

## 3. Alturas, Radios y Espaciado Estándar

- **Márgenes de página:** `24,18` estándar (`20,14` en la vista de alta densidad de Punto de Venta).
- **Alturas de controles (`Height`):**
  - **Compacto (`30 px`):** controles dentro de filas de tablas o barra de paginación (`PaginationBar`).
  - **Estándar (`34 px`):** barras de herramientas, buscadores, `ComboBox` y botones de acción regular.
  - **Énfasis (`42–48 px`):** botón principal de cobro o acciones táctiles rápidas en Caja.
- **Radios de esquina (`CornerRadius`):** `4` en botones, inputs y badges; `6` en banners de aviso/selección; `8` en cards, modales y paneles laterales.
- **Jerarquía de acciones:** Máximo **1 botón primario (`Classes="primary"`)** visible por vista o modal; las acciones destructivas requieren confirmación explícita con conteo si son masivas.
- **Estados obligatorios:** Toda vista de datos debe contemplar estados *Vacío* (centrado, sin botones duplicados), *Cargando / Progreso*, *Error* y *Desbordamiento* (`TextTrimming="CharacterEllipsis"` y tablas virtualizadas con ancho mínimo bloqueado).

---

## 4. Economía de Texto, Relación Señal-Ruido y Revelado Progresivo

Para evitar sobrecarga de texto (*UI Text Overload*) y reducir la carga cognitiva extrínseca en operación diaria (principios de **NN/g** y calma visual de **Fluent 2**):

- **Regla de no duplicación semántica:** Nunca repetir en un subtítulo lo que ya comunican el título, el *breadcrumb* o la barra de pestañas inmediatamente inferior. Si las pestañas ya nombran las secciones (`Productos | Categorías | Grupos de Venta`), omitir el subtítulo descriptivo genérico en la cabecera superior.
- **Top Bar enfocada en ubicación y usuario:** La barra superior muestra título y *breadcrumb* (`Directorios / Productos`). Los controles utilitarios globales y permanentes (**Tema claro/oscuro** y **Cerrar sesión**) usan botones compactos de solo icono (`icon-btn`) con `ToolTip.Tip` descriptivo, dejando texto únicamente para identificar al usuario activo.
- **Microcopy mínimo en controles:**
  - Los *placeholders* de búsqueda deben tener entre **2 y 5 palabras** (`"Buscar producto, código o proveedor..."`, `"Buscar categoría..."`) sin enumerar todas las columnas ni repetir instrucciones obvias.
  - Cuando existan filtros de estado con conteos relevantes, integrar el contador dentro del mismo chip (`Todos (120)` · `Stock bajo (4)`) en vez de duplicar etiquetas en extremos opuestos de la misma fila.
- **Revelado progresivo (*Progressive Disclosure*):**
  - Mantener en tablas únicamente los datos de consulta frecuente al instante y evitar prefijos verbales decorativos.
  - Omitir avisos instructivos obvios en formularios (`"Los campos marcados con * son obligatorios."`) o descripciones decorativas en controles auxiliares; si una aclaración no es crítica para prevenir errores, moverla a `ToolTip.Tip` contextual.
