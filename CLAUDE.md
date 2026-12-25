# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

QueryKit is a .NET library for parsing and applying filtering and sorting operations to IQueryable and IEnumerable collections. It provides a fluent, string-based syntax for complex queries. A source generator writes the code that reads the filtered types, so the library uses no reflection and runs under Native AOT.

## Architecture

- **Core Library**: `/QueryKit/` - reads the text of a filter or sort, and applies it
  - `QueryKitExtensions.cs` - Extension methods (`ApplyQueryKitFilter`, `ApplyQueryKitSort`, `ApplyQueryKit`)
  - `FilterParser.cs`, `SortParser.cs` - The entry points that return an expression, or the parts of a sort
  - `/Syntax/` - Turns the text into nodes (e.g., `Name == "John" && Age > 25`). It knows nothing about the filtered type
  - `/Binding/` - Resolves names, converts values, and applies the rules of the configuration
  - `/Trees/` - Builds the expression tree for an `IQueryable`
  - `/Memory/` - Builds the steps that test rows of an `IEnumerable`, and compiles the filter of a large list
  - `/Generated/` - The public types that generated code calls. Consumers do not use them directly
  - `/Mappings/` - Property aliases, derived properties, and custom operations
  - `/Configuration/` - Configuration classes for customizing parsing behavior
  - `/Operators/` - Comparison, logical, and arithmetic operators
  - `/Exceptions/` - Custom exception types
- **Source Generator**: `/QueryKit.Generator/` - Finds the filtered types and writes their metadata. Its analyzer reports `QK001` to `QK014`. The QueryKit package contains it

- **Test Projects**:
  - `/QueryKit.UnitTests/` - Unit tests using xUnit
  - `/QueryKit.Generator.Tests/` - Tests of the source generator and the analyzer
  - `/QueryKit.IntegrationTests/` - Integration tests with Entity Framework and PostgreSQL via Testcontainers
  - `/QueryKit.AotTests/` - An app that must give the same results on the JIT and as a Native AOT binary
  - `/QueryKit.PackageTests/` - Consumer apps (C#, F#, Razor) that use the packed package. They are not in QueryKit.sln
  - `/QueryKit.WebApiTestProject/` - Test web API for integration scenarios
  - `/SharedTestingHelper/` - Shared test utilities and data builders
- **Tools**: `/tools/` - Comparison with the published 1.18.0, formal checks, and benchmarks. See `tools/README.md`
- **Documents**: `/docs/v2/` - The v2 design, the migration guide, and the release notes

## Development Commands

### Building
```bash
dotnet build
dotnet build --configuration Release
```

### Testing
```bash
# Run all tests
dotnet test

# Run specific test project
dotnet test QueryKit.UnitTests/
dotnet test QueryKit.Generator.Tests/
dotnet test QueryKit.IntegrationTests/

# Compare the JIT with Native AOT (the default framework is net10.0)
QueryKit.AotTests/run.sh net11.0

# Build and run the consumer apps of the packed package
QueryKit.PackageTests/run.sh

# Compare the results with QueryKit 1.18.0
tools/diff.sh

# Run tests with coverage
dotnet test --collect:"XPlat Code Coverage"
```

### Packaging
```bash
# Pack NuGet package (already configured for multi-targeting: net10.0, net11.0)
dotnet pack --configuration Release
```

## Key Dependencies

The package has no dependencies, and it must stay that way. These analyzers check the library at build time:

- **Microsoft.CodeAnalysis.PublicApiAnalyzers** - Fails the build when the public API differs from `QueryKit/PublicAPI.Shipped.txt`. When you change the API on purpose, change that file too
- **Microsoft.CodeAnalysis.BannedApiAnalyzers** - Fails the build on the APIs in `QueryKit/BannedSymbols.txt`, such as `System.Reflection`

## Development Notes

- The library supports multiple .NET versions (net10.0 and net11.0)
- Integration tests use PostgreSQL via Testcontainers for realistic database scenarios  
- Filter syntax supports complex expressions with parentheses, logical operators (&&, ||), and extensive comparison operators
- Property mappings allow aliasing entity properties to different query names
- Custom operators and derived properties can be configured via QueryKitConfiguration
- When you change code that a formal check covers, follow the `querykit-formal-checks` skill. The files are in `.agents/skills/querykit-formal-checks/coverage/`, for example `QueryKit/Syntax/`. CI is red until you confirm the change
- No file in `QueryKit/` or `QueryKit.Generator/` can have more than 400 lines. CI checks this
- Error handling provides specific exception types for different parsing failures