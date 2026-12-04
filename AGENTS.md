# DinaryPOS — Agent Instructions

DinaryPOS is a cross-platform desktop Point of Sale (POS) application built with **.NET 10**, **Avalonia UI 12**, **CommunityToolkit.Mvvm**, and **EF Core 10 (SQLite)**.

## Solution Layout (`DinaryPOS.slnx`)

- `src/DinaryPOS.Domain` — Core domain models and business rules grouped by business area (`Common/`, `Inventory/`, etc.).
- `src/DinaryPOS.Application` — Infrastructure interfaces in `Abstractions/` and Vertical Slice use cases + DTOs in `Features/<Module>/`.
- `src/DinaryPOS.Infrastructure` — Persistence (EF Core + SQLite + Migrations) and local storage/external integrations.
- `src/DinaryPOS.Desktop` — Avalonia UI desktop presentation layer (MVVM).
- `tests/DinaryPOS.Domain.Tests` — Unit tests for domain logic (xUnit).
- `tests/DinaryPOS.Infrastructure.Tests` — Persistence / infrastructure tests (xUnit).

## Build, Test & Run Commands

- Build solution: `dotnet build DinaryPOS.slnx`
- Run all tests: `dotnet test DinaryPOS.slnx`
- Run a specific test project: `dotnet test tests/DinaryPOS.Domain.Tests/DinaryPOS.Domain.Tests.csproj`
- Run desktop app: `dotnet run --project src/DinaryPOS.Desktop/DinaryPOS.Desktop.csproj`
- Add EF Core migration: `dnx dotnet-ef --yes migrations add <Name> --project src/DinaryPOS.Infrastructure --startup-project src/DinaryPOS.Infrastructure --output-dir Persistence/Migrations`

## Stack & Coding Conventions

- **Target & Analyzers:** `net10.0`, `Nullable=enable`, `ImplicitUsings=enable`, `AnalysisLevel=latest-recommended` (see `Directory.Build.props`).
- **Central Package Management (CPM):** All NuGet versions live in `Directory.Packages.props`. Add `<PackageReference Include="..." />` in `.csproj` files **without** a `Version` attribute.
- **Formatting:** Follow `.editorconfig` (4 spaces for C#, 2 spaces for `.axaml`/`.xml`/`.csproj`/`.props`/`.slnx`, LF, UTF-8).
- **UI & MVVM:** Use Avalonia UI 12 idioms (compiled bindings where applicable) and `CommunityToolkit.Mvvm` source generators (`[ObservableProperty]`, `[RelayCommand]`).
- **Tests:** Use xUnit and the `Method_Scenario_Expected` naming convention (`CA1707` is intentionally disabled under `tests/`).

## Design Principles (YAGNI)

- Keep implementations pragmatic and proportional to current requirements.
- Avoid speculative abstractions, generic wrappers, base classes, or entities not needed by an active feature.
- Refactor or introduce patterns only when concrete complexity justifies them.

## Documentation & MCP Usage

- Before guessing APIs or breaking changes for **.NET 10 / EF Core 10**, **Avalonia UI 12**, or **NuGet packages**, query the configured MCP servers (`microsoft-learn`, `avalonia-docs`, `nuget`).

## Guardrails

- Never place package `Version` attributes inside individual `.csproj` files; manage versions centrally in `Directory.Packages.props`.
- Never suppress compiler or analyzer warnings without a clear, documented reason.
- Never consider a code change finished without verifying `dotnet build DinaryPOS.slnx` and `dotnet test DinaryPOS.slnx` pass.
