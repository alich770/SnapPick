using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SnapPick.BLL.Services;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;
using SnapPick.Common.Exceptions;
using SnapPick.DAL;

namespace SnapPick.API.Controllers;

/// <summary>Admin tools: accounts and approvals, staff, pricing, parcel sizes, system settings, and the audit trail.</summary>
[ApiController]
[Route("api/admin")]
[Authorize(Roles = Roles.Admin)]
public class AdminController(AppDbContext db) : ControllerBase
{
    // ---------------------------------------------------------------- accounts

    /// <summary>All accounts of a role. Role = Client, Agent, Driver, SortingCenter or Admin (staff).</summary>
    [HttpGet("users")]
    public async Task<ActionResult<List<AccountDto>>> Users([FromQuery] string role = Roles.Client, [FromQuery] bool pendingOnly = false) =>
        (await AccountsOfRole(role)).Where(a => !pendingOnly || !a.Approved).ToList();

    /// <summary>Every account waiting for approval, across all roles.</summary>
    [HttpGet("pending")]
    public async Task<ActionResult<List<AccountDto>>> Pending()
    {
        var result = new List<AccountDto>();
        foreach (var role in new[] { Roles.Agent, Roles.Driver, Roles.SortingCenter, Roles.Admin })
            result.AddRange((await AccountsOfRole(role)).Where(a => !a.Approved));
        return result.OrderBy(a => a.CreatedAt).ToList();
    }

    [HttpPost("users/{role}/{id:int}/approve")]
    public Task<IActionResult> Approve(string role, int id) => SetApproved(role, id, true);

    /// <summary>Block an account (sets it back to unapproved so it can't log in).</summary>
    [HttpPost("users/{role}/{id:int}/block")]
    public Task<IActionResult> Block(string role, int id) => SetApproved(role, id, false);

    /// <summary>Create a staff account: an admin or an operations manager. Staff can't sign up on the public site.</summary>
    [HttpPost("staff")]
    public async Task<ActionResult<AccountDto>> CreateStaff(CreateStaffRequest req)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        if (await db.Admins.AnyAsync(a => a.Email == email))
            return Conflict(new ProblemDetails { Title = "A staff account with that email already exists." });
        if (req.Role == AdminRole.SuperAdmin) throw new BusinessException("Super admin accounts can't be created here.");
        var admin = new Admin
        {
            FullName = req.FullName.Trim(), Email = email, PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password),
            Role = req.Role, IsApproved = true
        };
        db.Admins.Add(admin);
        await db.SaveChangesAsync();
        return StaffDto(admin);
    }

    // ---------------------------------------------------------------- parcel sizes

    /// <summary>All parcel sizes, including switched-off ones, with how many shipments use each.</summary>
    [HttpGet("parcel-sizes")]
    public async Task<ActionResult<List<ParcelSizeDto>>> Sizes()
    {
        var used = await db.Parcels.GroupBy(p => p.ParcelSizeId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        return (await db.ParcelSizes.OrderBy(s => s.BasePrice).ToListAsync())
            .Select(s => ReferenceDataController.ToDto(s) with { UsedBy = used.GetValueOrDefault(s.ParcelSizeId) }).ToList();
    }

    [HttpPost("parcel-sizes")]
    public async Task<ActionResult<ParcelSizeDto>> CreateSize(ParcelSizeRequest req)
    {
        var code = req.Code.Trim().ToUpperInvariant();
        if (await db.ParcelSizes.AnyAsync(s => s.Code == code)) throw new BusinessException($"Size {code} already exists.", 409);
        var s = new ParcelSize { Code = code, Name = req.Name.Trim(), SizeLabel = req.SizeLabel.Trim(), MaxWeightKg = req.MaxWeightKg, BasePrice = req.BasePrice, IsActive = req.IsActive };
        db.ParcelSizes.Add(s);
        await db.SaveChangesAsync();
        return ReferenceDataController.ToDto(s);
    }

    [HttpPut("parcel-sizes/{id:int}")]
    public async Task<ActionResult<ParcelSizeDto>> UpdateSize(int id, ParcelSizeRequest req)
    {
        var s = await db.ParcelSizes.FindAsync(id);
        if (s is null) return NotFound();
        var code = req.Code.Trim().ToUpperInvariant();
        if (await db.ParcelSizes.AnyAsync(x => x.Code == code && x.ParcelSizeId != id)) throw new BusinessException($"Size {code} already exists.", 409);
        if (!req.IsActive && s.IsActive && !await db.ParcelSizes.AnyAsync(x => x.IsActive && x.ParcelSizeId != id))
            throw new BusinessException("At least one parcel size must stay available.");
        (s.Code, s.Name, s.SizeLabel, s.MaxWeightKg, s.BasePrice, s.IsActive) = (code, req.Name.Trim(), req.SizeLabel.Trim(), req.MaxWeightKg, req.BasePrice, req.IsActive);
        await db.SaveChangesAsync();
        return ReferenceDataController.ToDto(s);
    }

    /// <summary>Delete a size nobody has booked. Sizes used by shipments are switched off instead, to keep their history.</summary>
    [HttpDelete("parcel-sizes/{id:int}")]
    public async Task<IActionResult> DeleteSize(int id)
    {
        var s = await db.ParcelSizes.FindAsync(id);
        if (s is null) return NotFound();
        var used = await db.Parcels.CountAsync(p => p.ParcelSizeId == id);
        if (used > 0)
            throw new BusinessException($"{s.Name} is used by {used} shipment{(used == 1 ? "" : "s")}, so it can't be deleted. Switch it off instead: it won't be offered for new shipments.", 409);
        if (s.IsActive && !await db.ParcelSizes.AnyAsync(x => x.IsActive && x.ParcelSizeId != id))
            throw new BusinessException("At least one parcel size must stay available.");
        db.ParcelSizes.Remove(s);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ---------------------------------------------------------------- service types

    /// <summary>All service types, including switched-off ones, with how many shipments use each.</summary>
    [HttpGet("service-types")]
    public async Task<ActionResult<List<PricingRuleDto>>> ServiceTypes()
    {
        var used = await db.Parcels.GroupBy(p => p.PricingRuleId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        return (await db.PricingRules.ToListAsync()).OrderBy(r => r.PricingModel).ThenBy(r => r.DisplayName)
            .Select(r => ReferenceDataController.ToDto(r) with { UsedBy = used.GetValueOrDefault(r.PricingRuleId) }).ToList();
    }

    [HttpPost("service-types")]
    public async Task<ActionResult<PricingRuleDto>> CreateServiceType(PricingRuleRequest req)
    {
        var r = new PricingRule();
        await Apply(r, req);
        db.PricingRules.Add(r);
        await db.SaveChangesAsync();
        return ReferenceDataController.ToDto(r);
    }

    [HttpPut("service-types/{id:int}")]
    public async Task<ActionResult<PricingRuleDto>> UpdateServiceType(int id, PricingRuleRequest req)
    {
        var r = await db.PricingRules.FindAsync(id);
        if (r is null) return NotFound();
        await Apply(r, req);
        await db.SaveChangesAsync();
        return ReferenceDataController.ToDto(r);
    }

    /// <summary>Delete a service type nobody has booked. Used ones are switched off instead, to keep their history.</summary>
    [HttpDelete("service-types/{id:int}")]
    public async Task<IActionResult> DeleteServiceType(int id)
    {
        var r = await db.PricingRules.FindAsync(id);
        if (r is null) return NotFound();
        var used = await db.Parcels.CountAsync(p => p.PricingRuleId == id);
        if (used > 0)
            throw new BusinessException($"{r.DisplayName} is used by {used} shipment{(used == 1 ? "" : "s")}, so it can't be deleted. Switch it off instead: it won't be offered for new shipments.", 409);
        if (r.IsActive && !await db.PricingRules.AnyAsync(x => x.IsActive && x.PricingRuleId != id))
            throw new BusinessException("At least one service type must stay available.");
        db.PricingRules.Remove(r);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private async Task Apply(PricingRule r, PricingRuleRequest req)
    {
        var code = req.Code.Trim().ToUpperInvariant();
        if (await db.PricingRules.AnyAsync(x => x.Code == code && x.PricingRuleId != r.PricingRuleId))
            throw new BusinessException($"Another service type already uses the code {code}.", 409);
        if (!req.IsActive && r.IsActive && r.PricingRuleId != 0 && !await db.PricingRules.AnyAsync(x => x.IsActive && x.PricingRuleId != r.PricingRuleId))
            throw new BusinessException("At least one service type must stay available.");
        (r.Code, r.PricingModel, r.DisplayName, r.Description, r.PriceMultiplier, r.PerKgRate, r.InsuranceRatePercent, r.MinInsuranceFee, r.DeliveryDays, r.IsActive) =
            (code, req.PricingModel, req.DisplayName.Trim(), (req.Description ?? "").Trim(), req.PriceMultiplier, req.PerKgRate, req.InsuranceRatePercent,
             req.MinInsuranceFee, req.DeliveryDays, req.IsActive);
    }

    // ---------------------------------------------------------------- settings

    [HttpGet("settings")]
    public async Task<ActionResult<List<SettingDto>>> Settings() =>
        await db.SystemSettings.OrderBy(s => s.Key).Select(s => new SettingDto(s.Key, s.Value, s.Description)).ToListAsync();

    [HttpPut("settings/{key}")]
    public async Task<ActionResult<SettingDto>> UpdateSetting(string key, SettingUpdate req)
    {
        var s = await db.SystemSettings.FindAsync(key);
        if (s is null) return NotFound();
        var value = req.Value.Trim();
        if (SettingsService.IsNumeric(key) && (!int.TryParse(value, out var n) || n < 0 || n > 365))
            throw new BusinessException("Enter a whole number of days between 0 and 365.");
        s.Value = value;
        await db.SaveChangesAsync();
        return new SettingDto(s.Key, s.Value, s.Description);
    }

    // ---------------------------------------------------------------- audit

    /// <summary>Audit trail. Filter by table and/or actor role.</summary>
    [HttpGet("audit-logs")]
    public async Task<ActionResult<List<AuditLogDto>>> AuditLogs([FromQuery] string? table, [FromQuery] string? actorRole, [FromQuery] int take = 200) =>
        await db.AuditLogs
            .Where(l => table == null || l.TableName == table)
            .Where(l => actorRole == null || l.ActorRole == actorRole)
            .OrderByDescending(l => l.CreatedAt).Take(Math.Clamp(take, 1, 1000))
            .Select(l => new AuditLogDto(l.LogId, l.ActorRole, l.ActorName, l.TableName, l.RecordId, l.Action.ToString(), l.OldValues, l.NewValues, l.CreatedAt))
            .ToListAsync();

    // ---------------------------------------------------------------- helpers

    private async Task<IActionResult> SetApproved(string role, int id, bool approved)
    {
        IAccount? account = role switch
        {
            Roles.Client => await db.Clients.FindAsync(id),
            Roles.Agent => await db.Agents.FindAsync(id),
            Roles.Driver => await db.Drivers.FindAsync(id),
            Roles.SortingCenter => await db.SortingCenters.FindAsync(id),
            Roles.Admin or Roles.OperationsManager => await db.Admins.FindAsync(id),
            _ => null
        };
        if (account is null) return NotFound();
        if (!approved && account is Admin { Role: AdminRole.SuperAdmin })
            throw new BusinessException("The super admin can't be blocked.");
        account.IsApproved = approved;
        await db.SaveChangesAsync();
        return NoContent();
    }

    private static AccountDto StaffDto(Admin x) =>
        new(AuthController.StaffRole(x), x.AdminId, x.FullName, x.Email, x.CreatedAt, x.IsApproved);

    private async Task<List<AccountDto>> AccountsOfRole(string role) => role switch
    {
        Roles.Client => await db.Clients.Select(x => new AccountDto(role, x.ClientId, x.FullName, x.Email, x.CreatedAt, x.IsApproved)).ToListAsync(),
        Roles.Agent => await db.Agents.Select(x => new AccountDto(role, x.AgentId, x.PointName + " (" + x.City + ")", x.Email, x.CreatedAt, x.IsApproved)).ToListAsync(),
        Roles.Driver => await db.Drivers.Select(x => new AccountDto(role, x.DriverId, x.FullName, x.Email, x.CreatedAt, x.IsApproved)).ToListAsync(),
        Roles.SortingCenter => await db.SortingCenters.Select(x => new AccountDto(role, x.SortingCenterId, x.CenterName, x.Email, x.CreatedAt, x.IsApproved)).ToListAsync(),
        Roles.Admin => (await db.Admins.ToListAsync()).Select(StaffDto).ToList(),
        _ => throw new BusinessException("Unknown role.")
    };
}
