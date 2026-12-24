using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using SnapPick.Common.Entities;

namespace SnapPick.DAL;

// Creates the first admin in a fresh production database from configuration
// (Bootstrap__AdminEmail / Bootstrap__AdminPassword), since admins can't sign up publicly.
public static class BootstrapAdmin
{
    public static async Task EnsureAsync(AppDbContext db, IConfiguration config, ILogger logger)
    {
        var email = config["Bootstrap:AdminEmail"]?.Trim().ToLowerInvariant();
        var password = config["Bootstrap:AdminPassword"];
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password)) return;
        if (await db.Admins.AnyAsync()) return;
        if (password.Length < 12)
        {
            logger.LogError("Bootstrap admin not created: Bootstrap:AdminPassword must be at least 12 characters");
            return;
        }
        db.Admins.Add(new Admin
        {
            FullName = config["Bootstrap:AdminName"] ?? "Administrator", Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password), Role = AdminRole.SuperAdmin, IsApproved = true
        });
        await db.SaveChangesAsync();
        logger.LogInformation("Bootstrap admin {Email} created", email);
    }
}
