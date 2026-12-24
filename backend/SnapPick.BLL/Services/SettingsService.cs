using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SnapPick.Common.Entities;
using SnapPick.DAL;

namespace SnapPick.BLL.Services;

// System settings stored in the system_settings table (editable by admins), with safe defaults.
public class SettingsService(AppDbContext db)
{
    public const string PickupDaysShop = "PickupDays.Shop";
    public const string PickupDaysBranch = "PickupDays.Branch";
    public const string PickupDaysLocker = "PickupDays.Locker";
    public const string ReminderDaysBeforeExpiry = "Notifications.ReminderDaysBeforeExpiry";
    public const string CompanyName = "Company.Name";
    public const string SupportPhone = "Company.SupportPhone";

    public static readonly IReadOnlyList<(string Key, string Value, string Description)> Defaults =
    [
        (PickupDaysShop, "14", "Days a parcel waits at a partner shop before it expires"),
        (PickupDaysBranch, "14", "Days a parcel waits at a branch before it expires"),
        (PickupDaysLocker, "7", "Days a parcel waits in a locker before it expires"),
        (ReminderDaysBeforeExpiry, "2", "Send a pickup reminder this many days before the deadline"),
        (CompanyName, "Snappick", "Name printed on labels and documents"),
        (SupportPhone, "+961 1 000 000", "Support phone printed on labels"),
    ];

    // Settings holding a number of days (validated when admins edit them).
    public static bool IsNumeric(string key) => key.StartsWith("PickupDays.") || key == ReminderDaysBeforeExpiry;

    public async Task<string> Get(string key)
    {
        var stored = await db.SystemSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key);
        return stored?.Value ?? Defaults.FirstOrDefault(d => d.Key == key).Value ?? "";
    }

    public async Task<int> GetInt(string key) =>
        int.TryParse(await Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

    public async Task<int> PickupDays(PointType type) => await GetInt(type switch
    {
        PointType.Locker => PickupDaysLocker,
        PointType.Branch => PickupDaysBranch,
        _ => PickupDaysShop,
    });

    /// <summary>Adds any missing default settings (run at startup).</summary>
    public static async Task EnsureDefaults(AppDbContext db)
    {
        var existing = await db.SystemSettings.Select(s => s.Key).ToListAsync();
        foreach (var d in Defaults.Where(d => !existing.Contains(d.Key)))
            db.SystemSettings.Add(new SystemSetting { Key = d.Key, Value = d.Value, Description = d.Description });
        await db.SaveChangesAsync();
    }
}
