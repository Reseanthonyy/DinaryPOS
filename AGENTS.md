# DinaryPOS — Agent Instructions

DinaryPOS is a cross-platform desktop Point of Sale (POS) application built with **.NET 10**, **Avalonia UI 12**, **CommunityToolkit.Mvvm**, and **EF Core 10 (SQLite)**.

## Solution Layout (`DinaryPOS.slnx`)

- `src/DinaryPOS.Domain` — Core domain models and business rules grouped by business area (`Common/`, `Inventory/`, `Sales/`, etc.).
- `src/DinaryPOS.Application` — Infrastructure interfaces in `Abstractions/` and Vertical Slice use cases + DTOs in `Features/<Module>/`.
- `src/DinaryPOS.Infrastructure` — Persistence (EF Core + SQLite + Migrations) and local storage/external integrations.
- `src/DinaryPOS.Desktop` — Avalonia UI desktop presentation layer (MVVM).
- `tests/DinaryPOS.Domain.Tests` — Unit tests for domain logic (xUnit).
- `tests/DinaryPOS.Desktop.Tests` — Unit tests for ViewModels and POS UI logic (xUnit).
- `tests/DinaryPOS.Infrastructure.Tests` — Persistence and SQLite integration tests (xUnit).

## Build, Test & Run Commands

- Build solution: `dotnet build DinaryPOS.slnx`
- Run all tests: `dotnet test DinaryPOS.slnx`
- Run a specific test project: `dotnet test tests/DinaryPOS.Domain.Tests/DinaryPOS.Domain.Tests.csproj`
- Run desktop app: `dotnet run --project src/DinaryPOS.Desktop/DinaryPOS.Desktop.csproj`
- Add EF Core migration: `dnx dotnet-ef --yes migrations add <Name> --project src/DinaryPOS.Infrastructure --startup-project src/DinaryPOS.Infrastructure --output-dir Persistence/Migrations`

## Business Rules & Clarifications

- Read [docs/business-rules.md](docs/business-rules.md) when working on domain logic, money, taxes, inventory, returns, or reports.
- Before implementing new modules, ambiguous business rules, or test suites, ask the user clarifying questions about expected business behavior instead of assuming. When the user confirms a new business rule, update `docs/business-rules.md`.

## Conventions & Language

- **Language:** Write code, types, and identifiers in **English**; write UI copy, user-facing messages, and commit messages in **Spanish**.
- **Stack & Tooling:** `net10.0`, `Nullable=enable`, `AnalysisLevel=latest-recommended` (`Directory.Build.props`), formatting per `.editorconfig`.
- **UI & MVVM:** Use Avalonia UI 12 idioms (compiled bindings where applicable) and `CommunityToolkit.Mvvm` source generators (`[ObservableProperty]`, `[RelayCommand]`). Follow the visual tokens, WCAG 2.2 AA contrast, type ramp (`+tnum` for numbers), and layout conventions in [docs/design-system.md](docs/design-system.md).
- **Tests:** Use xUnit with `Method_Scenario_Expected` naming (`CA1707` is disabled under `tests/`).
- **Simplicity (YAGNI):** Build only what is needed for the active requirement; avoid speculative abstractions, wrappers, or unused layers.
- **Documentation MCPs:** Before guessing APIs or breaking changes for **.NET 10 / EF Core 10**, **Avalonia UI 12**, or **NuGet packages**, query the configured MCP servers (`microsoft-learn`, `avalonia-docs`, `nuget`).

## Guardrails

- Manage all NuGet versions centrally in `Directory.Packages.props`; never put `Version` attributes in `.csproj` files.
- Never suppress compiler or analyzer warnings without a clear, documented reason.
- Never consider a code change finished without verifying `dotnet build DinaryPOS.slnx` and `dotnet test DinaryPOS.slnx` pass.
