using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Salon.Api;
using Xunit;

namespace Salon.Tests;

public class BookingServiceTests
{
    private static readonly DateTime Slot10 = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);

    private static (BookingService svc, SalonMetrics metrics) Create()
    {
        var db = new SalonDbContext(new DbContextOptionsBuilder<SalonDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)) // InMemory has no transactions
            .Options);
        db.Database.EnsureCreated();
        var meters = new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>();
        var metrics = new SalonMetrics(meters);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero));
        return (new BookingService(db, clock, metrics, NullLogger<BookingService>.Instance), metrics);
    }

    private static BookRequest Req(string phone = "+91 98765 43210") => new("haircut", 1, Slot10, "Asha", phone);

    [Fact]
    public async Task Books_an_open_slot()
    {
        var (svc, metrics) = Create();
        using var created = new MetricCollector<long>(metrics.Bookings);
        var outcome = Assert.IsType<BookOutcome.Created>(await svc.BookAsync(Req(), null, default));
        Assert.Equal("HAIRCUT", outcome.Appointment.ServiceCode);
        Assert.Equal("+919876543210", outcome.Appointment.GuestPhone);
        Assert.Equal(1, created.GetMeasurementSnapshot().EvaluateAsCounter());
    }

    [Fact]
    public async Task Second_booking_for_same_slot_is_rejected()
    {
        var (svc, _) = Create();
        await svc.BookAsync(Req(), null, default);
        Assert.IsType<BookOutcome.SlotTaken>(await svc.BookAsync(Req("+91 90000 00000"), null, default));
    }

    [Fact]
    public async Task Same_idempotency_key_replays_instead_of_double_booking()
    {
        var (svc, _) = Create();
        var first = Assert.IsType<BookOutcome.Created>(await svc.BookAsync(Req(), "key-1", default));
        var again = Assert.IsType<BookOutcome.Created>(await svc.BookAsync(Req(), "key-1", default));
        Assert.True(again.Replayed);
        Assert.Equal(first.Appointment.Id, again.Appointment.Id);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("phone-number")]
    [InlineData("")]
    public async Task Rejects_bad_phone_numbers(string phone)
    {
        var (svc, _) = Create();
        Assert.IsType<BookOutcome.Invalid>(await svc.BookAsync(Req(phone), null, default));
    }

    [Fact]
    public void Masks_phone_numbers_for_logs()
        => Assert.Equal("+91******3210", PhoneNumber.Mask("+919876543210"));

    [Fact]
    public async Task Cancelled_slot_becomes_available_again()
    {
        var (svc, _) = Create();
        var booked = Assert.IsType<BookOutcome.Created>(await svc.BookAsync(Req(), null, default));
        Assert.True(await svc.CancelAsync(booked.Appointment.Id, default));
        Assert.False(await svc.CancelAsync(booked.Appointment.Id, default));
        Assert.IsType<BookOutcome.Created>(await svc.BookAsync(Req(), null, default));
    }
}
