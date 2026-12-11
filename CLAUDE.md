# Agent instructions for this repo

- .NET 8, C# 12, nullable on, warnings as errors. Run `dotnet test` before proposing changes.
- Business rules belong in `Salon.Core` (pure, no I/O). Don't put rules in endpoints.
- Every write endpoint must stay idempotent-safe and rate-limited.
- Never log raw phone numbers; use `PhoneNumber.Mask`.
- New MCP tools: narrow inputs, JSON schema with `required`, failures as `isError` results, cap output size.
- Web: React + TypeScript, no new dependencies without a reason in the PR description.
- When you generate tests, also list which cases you did *not* cover.
