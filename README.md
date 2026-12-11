# Salon Booking + AI Assistant

Appointment booking for a beauty & wellness business — **.NET 8 / C# API, SQL Server, React + TypeScript**, plus an **MCP server in C#** so an AI assistant can find and book slots safely.

## What's in it

| Part | Tech | Highlights |
|---|---|---|
| `src/Salon.Core` | C# (no dependencies) | Availability engine: shifts, skills, 15-min slots, clean-up buffer, never in the past |
| `src/Salon.Api` | ASP.NET Core 8 minimal API, EF Core, SQL Server | Serializable re-check on booking, **Idempotency-Key**, rate limiting, ProblemDetails, health checks, custom metrics, PII-masked logs |
| `src/Salon.Mcp` | C#, JSON-RPC 2.0 over stdio, no SDK | Model Context Protocol server: `list_services`, `find_available_slots`, `book_appointment`, `cancel_appointment` |
| `web` | React 18 + TypeScript + Vite, Vitest | Slot picker grouped by time; per-attempt idempotency key; handles 409 "slot taken" |
| `docs/` | | [Design doc](docs/design.md), [STRIDE threat model](docs/threat-model.md) |
| `CLAUDE.md` | | Agent instruction file used for AI-assisted development |

## Run

```bash
docker run -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD=Your_strong_password1 -p 1433:1433 -d mcr.microsoft.com/mssql/server:2022-latest
dotnet run --project src/Salon.Api        # http://localhost:5090/swagger
cd web && npm install && npm run dev      # http://localhost:5173
```

Use the assistant: add `mcp.example.json` to Claude Desktop (or any MCP client), then ask
*"Book a haircut with Riya tomorrow morning for Asha, +91 98765 43210."*

## Test

```bash
dotnet test           # availability rules, booking outcomes, MCP protocol
cd web && npm test    # Vitest
```

## AI-assisted development

Built with Claude Code and Copilot-style workflows: agent instructions in `CLAUDE.md`, AI-generated tests reviewed for gaps (listed in the design doc), and every AI-written change checked for security (PII, idempotency, rate limits) before merging.
