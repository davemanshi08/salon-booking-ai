using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Salon.Mcp;

/// <summary>Exposes the Salon API to an AI agent as four narrowly-scoped tools.</summary>
public sealed class SalonTools(HttpClient api) : IToolHost
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public IReadOnlyList<JsonObject> Definitions { get; } =
    [
        Tool("list_services", "List salon services with duration (minutes) and price (INR).", new JsonObject()),
        Tool("find_available_slots", "Find open appointment slots for a service on a date.", new JsonObject
        {
            ["serviceCode"] = Str("Service code from list_services, e.g. HAIRCUT"),
            ["date"] = Str("Date as YYYY-MM-DD (UTC)"),
            ["staffId"] = new JsonObject { ["type"] = "integer", ["description"] = "Optional: only this staff member" },
        }, "serviceCode", "date"),
        Tool("book_appointment", "Book a slot returned by find_available_slots. Only call after the guest has confirmed.", new JsonObject
        {
            ["serviceCode"] = Str("Service code"),
            ["staffId"] = new JsonObject { ["type"] = "integer" },
            ["startUtc"] = Str("Slot start, ISO 8601 UTC, exactly as returned by find_available_slots"),
            ["guestName"] = Str("Guest's name"),
            ["guestPhone"] = Str("Guest's phone, 10–15 digits"),
        }, "serviceCode", "staffId", "startUtc", "guestName", "guestPhone"),
        Tool("cancel_appointment", "Cancel a booked appointment by id.", new JsonObject
        {
            ["appointmentId"] = new JsonObject { ["type"] = "integer" },
        }, "appointmentId"),
    ];

    public async Task<ToolResult> CallAsync(string name, JsonObject args, CancellationToken ct)
    {
        switch (name)
        {
            case "list_services":
                return ToolResult.Ok(await api.GetStringAsync("api/services", ct));

            case "find_available_slots":
            {
                var code = Required(args, "serviceCode");
                var date = Required(args, "date");
                if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", out _)) throw new ToolInputException("date must be YYYY-MM-DD.");
                var url = $"api/availability?serviceCode={Uri.EscapeDataString(code)}&date={date}";
                if (args["staffId"] is JsonValue s) url += $"&staffId={s.GetValue<int>()}";
                var slots = await api.GetFromJsonAsync<JsonArray>(url, ct) ?? [];
                // Cap what goes back into the model's context.
                var shown = new JsonArray(slots.Take(20).Select(n => n?.DeepClone()).ToArray());
                var note = slots.Count > 20 ? $"\n({slots.Count - 20} more slots not shown; narrow by staffId.)" : "";
                return ToolResult.Ok(slots.Count == 0 ? "No slots available." : shown.ToJsonString(Json) + note);
            }

            case "book_appointment":
            {
                var body = new
                {
                    serviceCode = Required(args, "serviceCode"),
                    staffId = args["staffId"]?.GetValue<int>() ?? throw new ToolInputException("staffId is required."),
                    startUtc = DateTime.Parse(Required(args, "startUtc"), null, System.Globalization.DateTimeStyles.AdjustToUniversal),
                    guestName = Required(args, "guestName"),
                    guestPhone = Required(args, "guestPhone"),
                };
                using var req = new HttpRequestMessage(HttpMethod.Post, "api/appointments") { Content = JsonContent.Create(body) };
                // Same arguments → same key, so an agent retrying the call can't double-book.
                req.Headers.Add("Idempotency-Key", IdempotencyKey(args));
                using var res = await api.SendAsync(req, ct);
                var text = await res.Content.ReadAsStringAsync(ct);
                return res.StatusCode switch
                {
                    HttpStatusCode.Created or HttpStatusCode.OK => ToolResult.Ok("Booked: " + text),
                    HttpStatusCode.Conflict => ToolResult.Fail("That slot was just taken. Call find_available_slots again."),
                    HttpStatusCode.TooManyRequests => ToolResult.Fail("Rate limited. Wait a minute before trying again."),
                    _ => ToolResult.Fail($"Booking failed ({(int)res.StatusCode}): {text}"),
                };
            }

            case "cancel_appointment":
            {
                var id = args["appointmentId"]?.GetValue<int>() ?? throw new ToolInputException("appointmentId is required.");
                using var res = await api.PostAsync($"api/appointments/{id}/cancel", null, ct);
                return res.IsSuccessStatusCode ? ToolResult.Ok($"Appointment {id} cancelled.") : ToolResult.Fail($"Could not cancel {id}.");
            }

            default:
                throw new ToolInputException($"Unknown tool: {name}");
        }
    }

    internal static string IdempotencyKey(JsonObject args)
    {
        var canonical = string.Join("|", new[] { "serviceCode", "staffId", "startUtc", "guestPhone" }
            .Select(k => args[k]?.ToJsonString() ?? ""));
        return "mcp-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))[..32].ToLowerInvariant();
    }

    private static string Required(JsonObject args, string key) =>
        args[key] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s)
            ? s : throw new ToolInputException($"{key} is required.");

    private static JsonObject Str(string description) => new() { ["type"] = "string", ["description"] = description };

    private static JsonObject Tool(string name, string description, JsonObject properties, params string[] required) => new()
    {
        ["name"] = name,
        ["description"] = description,
        ["inputSchema"] = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray(required.Select(r => (JsonNode)r).ToArray()),
        },
    };
}
