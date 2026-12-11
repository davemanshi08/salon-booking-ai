using System.Text.Json;
using System.Text.Json.Nodes;

namespace Salon.Mcp;

/// <summary>
/// Minimal Model Context Protocol server (JSON-RPC 2.0 over stdio), written without an SDK
/// so the protocol handling is visible: initialize → tools/list → tools/call.
/// stdout carries protocol messages only; diagnostics go to stderr.
/// </summary>
public sealed class McpServer(IToolHost tools, TextWriter log)
{
    public const string ProtocolVersion = "2025-06-18";

    public async Task RunAsync(TextReader input, TextWriter output, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && await input.ReadLineAsync(ct) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var response = await HandleAsync(line, ct);
            if (response is null) continue; // notifications get no reply
            await output.WriteLineAsync(response.ToJsonString());
            await output.FlushAsync(ct);
        }
    }

    internal async Task<JsonObject?> HandleAsync(string line, CancellationToken ct)
    {
        JsonObject request;
        try { request = JsonNode.Parse(line)!.AsObject(); }
        catch (JsonException) { return Error(null, -32700, "Parse error"); }

        var id = request["id"]?.DeepClone();
        var method = request["method"]?.GetValue<string>();
        var @params = request["params"] as JsonObject;
        if (id is null) { log.WriteLine($"notification: {method}"); return null; }

        try
        {
            return method switch
            {
                "initialize" => Result(id, new JsonObject
                {
                    ["protocolVersion"] = ProtocolVersion,
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
                    ["serverInfo"] = new JsonObject { ["name"] = "salon-booking", ["version"] = "1.0.0" },
                    ["instructions"] = "Use find_available_slots before book_appointment. Confirm the slot, staff and price with the guest before booking.",
                }),
                "ping" => Result(id, new JsonObject()),
                "tools/list" => Result(id, new JsonObject { ["tools"] = new JsonArray(tools.Definitions.Select(d => (JsonNode)d.DeepClone()).ToArray()) }),
                "tools/call" => Result(id, await CallToolAsync(@params, ct)),
                _ => Error(id, -32601, $"Method not found: {method}"),
            };
        }
        catch (Exception ex)
        {
            log.WriteLine(ex);
            return Error(id, -32603, "Internal error");
        }
    }

    private async Task<JsonObject> CallToolAsync(JsonObject? @params, CancellationToken ct)
    {
        var name = @params?["name"]?.GetValue<string>() ?? "";
        var args = @params?["arguments"] as JsonObject ?? new JsonObject();
        ToolResult result;
        try { result = await tools.CallAsync(name, args, ct); }
        catch (ToolInputException ex) { result = ToolResult.Fail(ex.Message); }

        // Tool failures are reported inside the result (isError) so the model can read and recover.
        return new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = result.Text }),
            ["isError"] = result.IsError,
        };
    }

    private static JsonObject Result(JsonNode id, JsonNode result) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };

    private static JsonObject Error(JsonNode? id, int code, string message) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };
}

public sealed record ToolResult(string Text, bool IsError)
{
    public static ToolResult Ok(string text) => new(text, false);
    public static ToolResult Fail(string text) => new(text, true);
}

public sealed class ToolInputException(string message) : Exception(message);

public interface IToolHost
{
    IReadOnlyList<JsonObject> Definitions { get; }
    Task<ToolResult> CallAsync(string name, JsonObject args, CancellationToken ct);
}
