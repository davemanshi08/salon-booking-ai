using System.Text.Json.Nodes;
using Salon.Mcp;
using Xunit;

namespace Salon.Tests;

public class McpServerTests
{
    private sealed class FakeTools : IToolHost
    {
        public IReadOnlyList<JsonObject> Definitions { get; } = [new JsonObject { ["name"] = "echo" }];
        public Task<ToolResult> CallAsync(string name, JsonObject args, CancellationToken ct) => name == "echo"
            ? Task.FromResult(ToolResult.Ok(args["text"]?.GetValue<string>() ?? ""))
            : throw new ToolInputException($"Unknown tool: {name}");
    }

    private static readonly McpServer Server = new(new FakeTools(), TextWriter.Null);

    private static async Task<JsonObject?> Send(string json) => await Server.HandleAsync(json, default);

    [Fact]
    public async Task Initialize_advertises_tools_capability()
    {
        var res = await Send("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""");
        Assert.Equal(McpServer.ProtocolVersion, res!["result"]!["protocolVersion"]!.GetValue<string>());
        Assert.NotNull(res["result"]!["capabilities"]!["tools"]);
    }

    [Fact]
    public async Task Notifications_get_no_response()
        => Assert.Null(await Send("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));

    [Fact]
    public async Task Tool_call_returns_text_content()
    {
        var res = await Send("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"echo","arguments":{"text":"hi"}}}""");
        Assert.Equal("hi", res!["result"]!["content"]![0]!["text"]!.GetValue<string>());
        Assert.False(res["result"]!["isError"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Bad_tool_input_is_reported_as_tool_error_not_protocol_error()
    {
        var res = await Send("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"missing"}}""");
        Assert.True(res!["result"]!["isError"]!.GetValue<bool>());
        Assert.Null(res["error"]);
    }

    [Fact]
    public async Task Unknown_method_and_bad_json_use_jsonrpc_error_codes()
    {
        Assert.Equal(-32601, (await Send("""{"jsonrpc":"2.0","id":4,"method":"nope"}"""))!["error"]!["code"]!.GetValue<int>());
        Assert.Equal(-32700, (await Send("not json"))!["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public void Idempotency_key_is_stable_for_the_same_booking()
    {
        JsonObject Args() => new() { ["serviceCode"] = "HAIRCUT", ["staffId"] = 1, ["startUtc"] = "2026-12-15T10:00:00Z", ["guestPhone"] = "+919876543210", ["guestName"] = "A" };
        var a = SalonTools.IdempotencyKey(Args());
        var b = SalonTools.IdempotencyKey(Args().Also(o => o["guestName"] = "Different name"));
        Assert.Equal(a, b);
        Assert.StartsWith("mcp-", a);
    }
}

internal static class JsonObjectExtensions
{
    public static JsonObject Also(this JsonObject o, Action<JsonObject> change) { change(o); return o; }
}
