using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using SnapPick.Common.Entities;

namespace SnapPick.DAL;

// Fills an empty development database with one approved account per role, pickup points, sizes and pricing.
// All demo accounts use the password in DemoPassword. Never runs outside Development.
public static class DemoSeeder
{
    public const string DemoPassword = "SnapPick123!";

    public static async Task SeedAsync(AppDbContext db, ILogger logger)
    {
        if (await db.Admins.AnyAsync()) return;

        var hash = BCrypt.Net.BCrypt.HashPassword(DemoPassword);

        db.Admins.Add(new Admin { FullName = "Super Admin", Email = "admin@snappick.test", PasswordHash = hash, Role = AdminRole.SuperAdmin, IsApproved = true });

        db.Admins.Add(new Admin { FullName = "Nadine Fares", Email = "ops@snappick.test", PasswordHash = hash, Role = AdminRole.OperationsManager, IsApproved = true });

        db.ParcelSizes.AddRange(
            new ParcelSize { Code = "S", Name = "Small", SizeLabel = "S · up to 30x20x10 cm", MaxWeightKg = 2, BasePrice = 3.50m },
            new ParcelSize { Code = "M", Name = "Medium", SizeLabel = "M · up to 40x30x20 cm", MaxWeightKg = 5, BasePrice = 5.00m },
            new ParcelSize { Code = "L", Name = "Large", SizeLabel = "L · up to 60x40x40 cm", MaxWeightKg = 15, BasePrice = 8.50m },
            new ParcelSize { Code = "XL", Name = "Extra large", SizeLabel = "XL · up to 120x60x60 cm", MaxWeightKg = 30, BasePrice = 14.00m });

        db.PricingRules.AddRange(PricingDefaults());

        var hub = new SortingCenter { CenterName = "Beirut sorting hub", City = "Beirut", Address = "Port road, Karantina", DailyCapacity = 5000, Latitude = 33.9017, Longitude = 35.5323, Email = "hub@snappick.test", PasswordHash = hash, IsApproved = true };
        db.SortingCenters.Add(hub);

        db.Agents.AddRange(
            new Agent { PointName = "Hamra shop #12", PointType = PointType.Shop, Address = "Hamra street", City = "Beirut", ContactPerson = "Georges Nassar", Phone = "+961 1 340 112", OpeningHours = "Mon-Sat 08:00-20:00", MaxCapacity = 60, Latitude = 33.8961, Longitude = 35.4823, Email = "agent@snappick.test", PasswordHash = hash, IsApproved = true },
            new Agent { PointName = "Achrafieh relay #9", PointType = PointType.Shop, Address = "Sassine square", City = "Beirut", ContactPerson = "Maya Azar", Phone = "+961 1 200 334", OpeningHours = "Mon-Sat 09:00-19:00", MaxCapacity = 40, Latitude = 33.8869, Longitude = 35.5196, Email = "achrafieh@snappick.test", PasswordHash = hash, IsApproved = true },
            new Agent { PointName = "Locker Verdun L2", PointType = PointType.Locker, Address = "Verdun street", City = "Beirut", ContactPerson = "Snappick support", Phone = "+961 1 000 000", OpeningHours = "24/7", MaxCapacity = 24, Latitude = 33.8794, Longitude = 35.4836, Email = "verdun@snappick.test", PasswordHash = hash, IsApproved = true },
            new Agent { PointName = "Jounieh shop #4", PointType = PointType.Shop, Address = "Main road", City = "Jounieh", ContactPerson = "Elie Salameh", Phone = "+961 9 640 221", OpeningHours = "Mon-Sat 08:30-19:30", MaxCapacity = 50, Latitude = 33.9808, Longitude = 35.6178, Email = "jounieh@snappick.test", PasswordHash = hash, IsApproved = true },
            new Agent { PointName = "Byblos shop #3", PointType = PointType.Shop, Address = "Old souk", City = "Byblos", ContactPerson = "Rita Khalil", Phone = "+961 9 540 876", OpeningHours = "Mon-Sun 10:00-21:00", MaxCapacity = 35, Latitude = 34.1208, Longitude = 35.6481, Email = "byblos@snappick.test", PasswordHash = hash, IsApproved = true });

        await db.SaveChangesAsync();

        db.Drivers.Add(new Driver { FullName = "Karim Saad", Phone = "+961 70 000 001", LicenseNumber = "LB-DRV-0001", VehiclePlate = "B 223145", SortingCenterId = hub.SortingCenterId, Email = "driver@snappick.test", PasswordHash = hash, IsApproved = true });
        db.Clients.AddRange(
            new Client { FullName = "Rami Haddad", Email = "client@snappick.test", Phone = "+961 71 000 001", PasswordHash = hash },
            new Client { FullName = "Lea Khoury", Email = "lea@snappick.test", Phone = "+961 71 000 002", PasswordHash = hash });

        await db.SaveChangesAsync();
        logger.LogInformation("Demo data seeded. Demo accounts use password {Password}", DemoPassword);
    }

    // Starting pricing per service type; admins can change these later.
    public static IEnumerable<PricingRule> PricingDefaults() =>
    [
        new() { Code = "STD", PricingModel = PricingModel.Standard, DisplayName = "Standard", Description = "Delivered to the pickup point in 2-3 days", PriceMultiplier = 1.00m, PerKgRate = 0.50m, InsuranceRatePercent = 2m, MinInsuranceFee = 1.00m, DeliveryDays = 3 },
        new() { Code = "EXP", PricingModel = PricingModel.Express, DisplayName = "Express", Description = "Next-day delivery to the pickup point", PriceMultiplier = 1.60m, PerKgRate = 0.75m, InsuranceRatePercent = 2m, MinInsuranceFee = 1.00m, DeliveryDays = 1 },
        new() { Code = "ECO", PricingModel = PricingModel.Economy, DisplayName = "Economy", Description = "Lowest price, delivered in 4-6 days", PriceMultiplier = 0.80m, PerKgRate = 0.40m, InsuranceRatePercent = 2m, MinInsuranceFee = 1.00m, DeliveryDays = 6 },
        new() { Code = "RET", PricingModel = PricingModel.ReturnShipment, DisplayName = "Return", Description = "Send an item back through a pickup point", PriceMultiplier = 0.70m, PerKgRate = 0m, InsuranceRatePercent = 2m, MinInsuranceFee = 1.00m, DeliveryDays = 4 },
    ];
}
