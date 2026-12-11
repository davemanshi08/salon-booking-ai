# Design: salon booking with an AI booking assistant

## Problem
Front-desk staff and guests need to find a free stylist for a service and book it without double-booking. We also want an AI assistant (Claude Desktop, Copilot, or any MCP client) to book on a guest's behalf, safely.

## Components
```
React web (Vite) ──► Salon.Api (ASP.NET Core 8 minimal API) ──► SQL Server
                          ▲
AI client ──stdio──► Salon.Mcp (MCP server) ──HTTP──┘

Salon.Core: pure availability engine, shared and unit-tested
```

## Key decisions
| Decision | Why | Trade-off |
|---|---|---|
| Availability is a pure function (`AvailabilityEngine`) | Exhaustively testable; same rules for API and agent | Recomputed per request (fine at salon scale; cache per staff-day if needed) |
| Re-check availability inside a **serializable transaction** on booking | Two guests clicking the same slot can't both win | Short lock on that staff's rows |
| **Idempotency-Key** header (web: per attempt UUID; MCP: hash of booking args) | Network retries and agent retries are common; must not double-book | Key table index; keys never expire in this demo |
| MCP tool errors returned as `isError` results, not JSON-RPC errors | The model can read "slot taken, search again" and recover | — |
| MCP results capped at 20 slots | Keeps the model's context small and cheap | Agent may need to narrow by staff |
| Rate limiting on writes | Stops scripted slot-grabbing and runaway agents | Shared IPs share a bucket |
| Custom `Meter` counters (bookings, cancellations, slot conflicts) | Production health: a spike in conflicts means contention or a client bug | Needs an OpenTelemetry/Azure Monitor exporter in prod |

## Monitoring & alerts (proposed for production)
- `/health` (SQL check) wired to Azure App Service health check.
- Alert: `salon.bookings.slot_conflicts` > 5% of bookings over 15 min.
- Alert: p95 latency of `POST /api/appointments` > 500 ms.
- Dashboard: bookings per service per hour.

## Testing
- Unit: availability rules (shift edges, buffer, cancelled, past), booking outcomes, phone validation/masking, MCP protocol handling.
- UI: Vitest for slot grouping.
- Not yet: load test for concurrent booking of one slot against real SQL Server.
