using Salon.Mcp;

var baseUrl = Environment.GetEnvironmentVariable("SALON_API_URL") ?? "http://localhost:5090/";
using var http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(15) };
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

var server = new McpServer(new SalonTools(http), Console.Error);
await server.RunAsync(Console.In, Console.Out, cts.Token);
