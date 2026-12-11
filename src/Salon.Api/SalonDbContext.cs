using Microsoft.EntityFrameworkCore;
using Salon.Core;

namespace Salon.Api;

public class SalonDbContext(DbContextOptions<SalonDbContext> options) : DbContext(options)
{
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<SalonService> Services => Set<SalonService>();
    public DbSet<Appointment> Appointments => Set<Appointment>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<SalonService>(e =>
        {
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Price).HasPrecision(10, 2);
            e.HasData(
                new SalonService { Code = "HAIRCUT", Name = "Haircut", DurationMinutes = 45, Price = 600 },
                new SalonService { Code = "COLOUR", Name = "Hair colour", DurationMinutes = 120, Price = 2500 },
                new SalonService { Code = "FACIAL", Name = "Facial", DurationMinutes = 60, Price = 1500 },
                new SalonService { Code = "MANI", Name = "Manicure", DurationMinutes = 30, Price = 500 });
        });
        b.Entity<Staff>().HasData(
            new Staff { Id = 1, Name = "Riya", Skills = "HAIRCUT,COLOUR" },
            new Staff { Id = 2, Name = "Kabir", Skills = "HAIRCUT,MANI", ShiftStart = new(11, 0), ShiftEnd = new(20, 0) },
            new Staff { Id = 3, Name = "Meera", Skills = "FACIAL,MANI" });
        b.Entity<Appointment>(e =>
        {
            e.Property(x => x.ServiceCode).HasMaxLength(20);
            e.Property(x => x.GuestName).HasMaxLength(80);
            e.Property(x => x.GuestPhone).HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.IdempotencyKey).HasMaxLength(64);
            e.HasIndex(x => new { x.StaffId, x.StartUtc });
            e.HasIndex(x => x.IdempotencyKey).IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");
        });
    }
}
