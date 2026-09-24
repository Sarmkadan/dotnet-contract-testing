# Contributing

## Build and test

```bash
dotnet build
dotnet test
```

Warnings are treated as errors and code style is enforced at build time, so a clean
`dotnet build` is the minimum bar.

## Pull requests

1. Branch from `main`; one logical change per PR.
2. Add or update xUnit tests in `tests/dotnet-contract-testing.Tests` for any behaviour change.
3. Keep public API documented with XML comments; the build fails on missing docs.
4. Use conventional commit prefixes: `feat:`, `fix:`, `docs:`, `test:`, `refactor:`, `chore:`.
5. Describe in the PR what changed and why; link an issue if one exists.

## Style

See `.editorconfig`. Summary: file-scoped namespaces, 4 spaces, braces always,
`_camelCase` private fields, records for data.
