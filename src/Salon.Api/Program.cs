using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Salon.Api;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddDbContext<SalonDbContext>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Salon")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<SalonMetrics>();
builder.Services.AddScoped<BookingService>();
builder.Services.AddHealthChecks().AddDbContextCheck<SalonDbContext>("sql");
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins("http://localhost:5173").AllowAnyHeader().AllowAnyMethod()));
// Per-client limit on writes: protects slots from scripted grabbing and runaway agents.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("writes", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "anon",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

app.UseExceptionHandler();
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }
app.UseCors();
app.UseRateLimiter();
app.MapHealthChecks("/health");

var api = app.MapGroup("/api");

api.MapGet("/services", async (SalonDbContext db, CancellationToken ct) =>
    await db.Services.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct));

api.MapGet("/staff", async (SalonDbContext db, CancellationToken ct) =>
    await db.Staff.AsNoTracking().Select(s => new { s.Id, s.Name, s.Skills }).ToListAsync(ct));

api.MapGet("/availability", async (string serviceCode, DateOnly date, int? staffId, BookingService svc, CancellationToken ct) =>
    await svc.AvailabilityAsync(serviceCode, date, staffId, ct));

api.MapGet("/appointments", async (DateOnly date, SalonDbContext db, CancellationToken ct) =>
{
    var from = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    return await db.Appointments.AsNoTracking()
        .Where(a => a.StartUtc >= from && a.StartUtc < from.AddDays(1))
        .OrderBy(a => a.StartUtc)
        .Select(a => new { a.Id, a.StaffId, a.ServiceCode, a.GuestName, a.StartUtc, a.EndUtc, a.Status })
        .ToListAsync(ct);
});

api.MapPost("/appointments", async (BookRequest req, HttpRequest http, BookingService svc, CancellationToken ct) =>
{
    var key = http.Headers["Idempotency-Key"].FirstOrDefault();
    if (key is { Length: > 64 }) return Results.Problem("Idempotency-Key is too long.", statusCode: 400);
    return await svc.BookAsync(req, key, ct) switch
    {
        BookOutcome.Created c when c.Replayed => Results.Ok(c.Appointment),
        BookOutcome.Created c => Results.Created($"/api/appointments/{c.Appointment.Id}", c.Appointment),
        BookOutcome.Invalid i => Results.Problem(i.Reason, statusCode: 400),
        BookOutcome.SlotTaken => Results.Problem("That slot is no longer available.", statusCode: 409),
        _ => Results.StatusCode(500),
    };
}).RequireRateLimiting("writes");

api.MapPost("/appointments/{id:int}/cancel", async (int id, BookingService svc, CancellationToken ct) =>
    await svc.CancelAsync(id, ct) ? Results.NoContent() : Results.NotFound()).RequireRateLimiting("writes");

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<SalonDbContext>().Database.EnsureCreatedAsync();

app.Run();

public partial class Program;
