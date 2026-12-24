using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SnapPick.API.Auth;
using SnapPick.BLL.Services;
using SnapPick.DAL;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;

namespace SnapPick.API.Controllers;

/// <summary>Sign up (clients and partners) and log in for every role. Staff accounts (admins, operations managers) are created by admins.</summary>
[ApiController]
[Route("api/auth")]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
public class AuthController(AppDbContext db, TokenService tokens, NotificationService notifications, ILogger<AuthController> logger) : ControllerBase
{
    private const string PendingMessage = "Account created. An admin needs to approve it before you can log in.";

    [HttpPost("signup/client")]
    public async Task<ActionResult<SignupResult>> SignupClient(ClientSignup req)
    {
        if (await EmailUsedAnywhere(req.Email)) return EmailConflict();
        var client = new Client { FullName = req.FullName, Email = Normalize(req.Email), Phone = req.Phone, PasswordHash = Hash(req.Password) };
        db.Clients.Add(client);
        await db.SaveChangesAsync();

        // Someone who received parcels before having an account gets that history: every parcel sent to this email
        // is linked to the new account, so it shows up (with its tracking history and pickup code) under My shipments.
        var earlier = await db.Parcels.Where(p => p.RecipientId == null && p.RecipientEmail == client.Email).ToListAsync();
        foreach (var p in earlier) p.RecipientId = client.ClientId;
        notifications.Welcome(client, earlier.Count);
        await db.SaveChangesAsync();

        logger.LogInformation("Client {ClientId} signed up; {Count} earlier parcel(s) linked", client.ClientId, earlier.Count);
        var auth = Issue(client.ClientId, Roles.Client, client.FullName, client.Email);
        var message = earlier.Count == 0 ? "Account created."
            : $"Account created. We found {earlier.Count} parcel{(earlier.Count == 1 ? "" : "s")} already sent to you.";
        return Ok(new SignupResult(message, false, auth));
    }

    [HttpPost("signup/agent")]
    public async Task<ActionResult<SignupResult>> SignupAgent(AgentSignup req)
    {
        if (await EmailUsedAnywhere(req.Email)) return EmailConflict();
        var agent = new Agent
        {
            PointName = req.PointName, PointType = req.PointType, Address = req.Address, City = req.City,
            MaxCapacity = req.MaxCapacity, Latitude = req.Latitude, Longitude = req.Longitude,
            ContactPerson = req.ContactPerson.Trim(), Phone = req.Phone.Trim(), OpeningHours = req.OpeningHours.Trim(),
            Email = Normalize(req.Email), PasswordHash = Hash(req.Password)
        };
        db.Agents.Add(agent);
        await db.SaveChangesAsync();
        logger.LogInformation("Agent {AgentId} signed up, pending approval", agent.AgentId);
        return Ok(new SignupResult(PendingMessage, true, null));
    }

    [HttpPost("signup/driver")]
    public async Task<ActionResult<SignupResult>> SignupDriver(DriverSignup req)
    {
        if (await EmailUsedAnywhere(req.Email)) return EmailConflict();
        if (await db.Drivers.AnyAsync(d => d.LicenseNumber == req.LicenseNumber))
            return Conflict(new ProblemDetails { Title = "That license number is already registered." });
        if (!await db.SortingCenters.AnyAsync(s => s.SortingCenterId == req.SortingCenterId && s.IsApproved))
            return BadRequest(new ProblemDetails { Title = "Choose a valid sorting center." });
        var driver = new Driver
        {
            FullName = req.FullName, Phone = req.Phone, LicenseNumber = req.LicenseNumber, VehiclePlate = req.VehiclePlate,
            SortingCenterId = req.SortingCenterId, Email = Normalize(req.Email), PasswordHash = Hash(req.Password)
        };
        db.Drivers.Add(driver);
        await db.SaveChangesAsync();
        logger.LogInformation("Driver {DriverId} signed up, pending approval", driver.DriverId);
        return Ok(new SignupResult(PendingMessage, true, null));
    }

    [HttpPost("signup/sorting-center")]
    public async Task<ActionResult<SignupResult>> SignupSortingCenter(SortingCenterSignup req)
    {
        if (await EmailUsedAnywhere(req.Email)) return EmailConflict();
        var center = new SortingCenter
        {
            CenterName = req.CenterName, City = req.City, Address = req.Address, DailyCapacity = req.DailyCapacity,
            Latitude = req.Latitude, Longitude = req.Longitude,
            Email = Normalize(req.Email), PasswordHash = Hash(req.Password)
        };
        db.SortingCenters.Add(center);
        await db.SaveChangesAsync();
        logger.LogInformation("Sorting center {SortingCenterId} signed up, pending approval", center.SortingCenterId);
        return Ok(new SignupResult(PendingMessage, true, null));
    }

    /// <summary>
    /// Log in with email and password; the account type is found automatically. Staff (admins, operations managers)
    /// log in at /admin/login, which sends Role = Admin. A Role can still be given to pick one account explicitly.
    /// </summary>
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest req)
    {
        var email = Normalize(req.Email);
        var staff = req.Role is Roles.Admin or Roles.OperationsManager;
        bool Wants(string role) => string.IsNullOrEmpty(req.Role) || req.Role == role;

        var candidates = new List<(string Role, int Id, string Name, IAccount Account)>();
        if (staff)
        {
            if (await db.Admins.FirstOrDefaultAsync(x => x.Email == email) is { } ad) candidates.Add((StaffRole(ad), ad.AdminId, ad.FullName, ad));
        }
        else
        {
            if (Wants(Roles.Client) && await db.Clients.FirstOrDefaultAsync(x => x.Email == email) is { } c) candidates.Add((Roles.Client, c.ClientId, c.FullName, c));
            if (Wants(Roles.Agent) && await db.Agents.FirstOrDefaultAsync(x => x.Email == email) is { } a) candidates.Add((Roles.Agent, a.AgentId, a.PointName, a));
            if (Wants(Roles.Driver) && await db.Drivers.FirstOrDefaultAsync(x => x.Email == email) is { } d) candidates.Add((Roles.Driver, d.DriverId, d.FullName, d));
            if (Wants(Roles.SortingCenter) && await db.SortingCenters.FirstOrDefaultAsync(x => x.Email == email) is { } s) candidates.Add((Roles.SortingCenter, s.SortingCenterId, s.CenterName, s));
        }

        var matches = candidates.Where(c => BCrypt.Net.BCrypt.Verify(req.Password, c.Account.PasswordHash)).ToList();
        if (matches.Count == 0)
        {
            logger.LogWarning("Failed login for {Email}", email);
            return Unauthorized(new ProblemDetails { Title = "Wrong email or password." });
        }
        // Accounts created before emails were unique across account types: let the person choose.
        if (matches.Count > 1)
        {
            var problem = new ProblemDetails { Status = 409, Title = "This email has more than one account. Choose which one to open." };
            problem.Extensions["choices"] = matches.Select(m => new AccountChoice(m.Role, m.Name)).ToList();
            return Conflict(problem);
        }

        var f = matches[0];
        if (!f.Account.IsApproved)
            return StatusCode(403, new ProblemDetails { Title = "Your account is waiting for admin approval." });

        logger.LogInformation("{Role} {Id} logged in", f.Role, f.Id);
        return Ok(Issue(f.Id, f.Role, f.Name, email));
    }

    [Authorize]
    [HttpGet("me")]
    public ActionResult<object> Me() => Ok(new
    {
        Id = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
        Role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value,
        Name = User.Identity?.Name
    });

    private AuthResponse Issue(int id, string role, string name, string email) =>
        new(tokens.Create(id, role, name, email), id, role, name, email);

    public static string StaffRole(Admin a) => a.Role == AdminRole.OperationsManager ? Roles.OperationsManager : Roles.Admin;

    private static string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password);

    private static string Normalize(string email) => email.Trim().ToLowerInvariant();

    // One email = one account across every account type, so log-in can tell which account it is.
    private async Task<bool> EmailUsedAnywhere(string rawEmail)
    {
        var email = Normalize(rawEmail);
        return await db.Clients.AnyAsync(x => x.Email == email) || await db.Agents.AnyAsync(x => x.Email == email)
            || await db.Drivers.AnyAsync(x => x.Email == email) || await db.SortingCenters.AnyAsync(x => x.Email == email)
            || await db.Admins.AnyAsync(x => x.Email == email);
    }

    private ConflictObjectResult EmailConflict() =>
        Conflict(new ProblemDetails { Title = "An account with that email already exists." });
}
