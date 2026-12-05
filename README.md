# DinaryPOS

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![Avalonia UI 12](https://img.shields.io/badge/Avalonia%20UI-12-8B44AC)
![EF Core 10](https://img.shields.io/badge/EF%20Core-10%20%2B%20SQLite-003B57?logo=sqlite&logoColor=white)
![Offline First](https://img.shields.io/badge/Modo-100%25%20Offline-2E7D32)

**DinaryPOS** es una aplicación de escritorio multiplataforma de **Punto de Venta (POS)** construida con **.NET 10**, **Avalonia UI 12** y **SQLite**, pensada para operar de forma rápida, confiable y 100% local sin depender de conexión a internet.

---

## Características principales

- **Punto de Venta (POS) multi-ticket:**
  - Múltiples tickets abiertos simultáneamente con búsqueda rápida por nombre o código de barras.
  - Unificación automática de líneas por producto, descuentos por línea, precios de mayoreo automáticos y cálculo de IVA sobre precio base.
  - Soporte para ventas a granel/fraccionarias, stock negativo permitido y cobro con cálculo de cambio.
- **Devoluciones y cancelaciones:**
  - Devolución parcial por cantidad (entera o fraccionaria) y cancelación total de tickets con restauración automática de inventario.
  - Integridad histórica: editar precios o eliminar lógicamente (*soft delete*) un producto nunca altera ventas pasadas.
- **Catálogo y operación:**
  - Gestión de **Productos**, **Categorías**, **Grupos de Venta (Favoritos)**, **Clientes** y **Proveedores**.
- **Reportes de ventas y ganancias:**
  - Filtros por fecha (`Hoy`, `Últimos 7 días`, `Este mes`, rango personalizado), búsqueda en vivo, auditoría de tickets cancelados y cálculo de ganancia neta real (incluyendo ventas con pérdida).
- **100% local y multiplataforma:**
  - Base de datos SQLite integrada con migraciones automáticas de EF Core; funciona en Linux, Windows y macOS.

---

## Stack tecnológico

| Capa | Tecnología |
| --- | --- |
| Plataforma | .NET 10 (`net10.0`, `Nullable=enable`) |
| Interfaz de escritorio | Avalonia UI 12 + CommunityToolkit.Mvvm |
| Persistencia | Entity Framework Core 10 + SQLite |
| Arquitectura | Clean Architecture + Vertical Slices (`Features/<Module>`) |
| Pruebas | xUnit (unitarias de dominio, ViewModels e integración SQLite) |

---

## Estructura del proyecto

```text
DinaryPOS/
├── src/
│   ├── DinaryPOS.Domain/          # Entidades, invariantes y reglas de negocio
│   ├── DinaryPOS.Application/     # Casos de uso (Vertical Slices), DTOs y abstracciones
│   ├── DinaryPOS.Infrastructure/  # EF Core 10, SQLite, migraciones y servicios locales
│   └── DinaryPOS.Desktop/         # Interfaz gráfica en Avalonia UI 12 (MVVM)
├── tests/
│   ├── DinaryPOS.Domain.Tests/          # Pruebas unitarias de dominio
│   ├── DinaryPOS.Desktop.Tests/         # Pruebas de ViewModels y lógica POS
│   └── DinaryPOS.Infrastructure.Tests/  # Pruebas de integración con SQLite real
├── docs/
│   └── business-rules.md          # Reglas de negocio confirmadas del POS
├── AGENTS.md                      # Guía técnica y convenciones para agentes de IA
├── Directory.Build.props          # Configuración compartida del compilador y analizadores
├── Directory.Packages.props       # Central Package Management (versiones de NuGet)
└── DinaryPOS.slnx                 # Solución principal
```

---

## Inicio rápido

### Requisitos previos
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

### Clonar, compilar y ejecutar

```bash
git clone git@github.com:Reseanthonyy/DinaryPOS.git
cd DinaryPOS

# Compilar toda la solución
dotnet build DinaryPOS.slnx

# Ejecutar la aplicación de escritorio
dotnet run --project src/DinaryPOS.Desktop/DinaryPOS.Desktop.csproj
```

### Ejecutar pruebas

```bash
# Todas las pruebas (Dominio, Desktop e Infraestructura SQLite)
dotnet test DinaryPOS.slnx
```

### Crear una migración de EF Core

```bash
dnx dotnet-ef --yes migrations add <NombreMigracion> \
  --project src/DinaryPOS.Infrastructure \
  --startup-project src/DinaryPOS.Infrastructure \
  --output-dir Persistence/Migrations
```

---

## Documentación

- [Reglas de negocio confirmadas](docs/business-rules.md) — Comportamiento esperado de inventario, POS, IVA, mayoreo, devoluciones y reportes.
- [Guía del repositorio (`AGENTS.md`)](AGENTS.md) — Convenciones de código, comandos y principios de diseño del proyecto.

---

## Estado actual

- [x] Catálogo completo (Productos, Categorías, Grupos de Venta, Clientes y Proveedores)
- [x] Punto de Venta multi-ticket con mayoreo, IVA y devoluciones parciales
- [x] Reporte de ventas con filtros por fecha, búsqueda y ganancia neta
- [x] Suite de pruebas automatizadas (Dominio, POS e Integración SQLite)
- [ ] Módulos de caja / cortes de turno, compras e impresión de tickets
