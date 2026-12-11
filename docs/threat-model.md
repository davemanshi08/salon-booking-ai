# Threat model (STRIDE, lightweight)

Assets: guest names and phone numbers (PII), staff calendars, booking integrity.

| Threat | Example | Mitigation here | Next step |
|---|---|---|---|
| **S**poofing | Anyone can call the API | — (demo has no auth) | Entra ID / JWT for staff; signed links for guests |
| **T**ampering | Client sends a start time that isn't a real slot | Server recomputes availability; only exact slot starts accepted | — |
| **R**epudiation | "I never booked that" | Structured booking logs with masked phone | Audit table with actor id |
| **I**nformation disclosure | Phone numbers in logs | `PhoneNumber.Mask` in log statements; list endpoint omits phone | Encrypt column (Always Encrypted) |
| **D**enial of service | Bot books every slot | Fixed-window rate limit on writes | Per-guest limits, CAPTCHA on web |
| **E**levation of privilege | AI agent cancels arbitrary appointments | MCP tools are narrow; `instructions` tell the agent to confirm first | Require guest phone match for cancel; separate agent API key with limited scope |

## AI-specific risks
- **Prompt injection via guest name** (e.g. a name containing instructions): tool output is data; the MCP server never executes content, and booking still goes through server-side validation.
- **Agent retry loops**: idempotency key derived from booking arguments makes retries safe.
- **Over-broad tools**: there is no "run SQL" or "update any field" tool by design.
