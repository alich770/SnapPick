using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SnapPick.API.Auth;
using SnapPick.DAL;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;
using SnapPick.Common.Interfaces;

namespace SnapPick.API.Controllers;

/// <summary>Client notifications and payment history.</summary>
[ApiController]
[Route("api")]
[Authorize(Roles = Roles.Client)]
public class ClientAccountController(AppDbContext db, ICurrentUser user) : ControllerBase
{
    [HttpGet("notifications")]
    public async Task<ActionResult<List<NotificationDto>>> Notifications() =>
        await db.Notifications.Where(n => n.ClientId == user.Id).OrderByDescending(n => n.SentAt)
            .Select(n => new NotificationDto(n.NotificationId, n.ParcelId, n.Message, n.IsRead, n.SentAt))
            .ToListAsync();

    [HttpPost("notifications/{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id)
    {
        var n = await db.Notifications.FirstOrDefaultAsync(x => x.NotificationId == id && x.ClientId == user.Id);
        if (n is null) return NotFound();
        n.IsRead = true;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("notifications/read-all")]
    public async Task<IActionResult> MarkAllRead()
    {
        await db.Notifications.Where(x => x.ClientId == user.Id && !x.IsRead).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsRead, true));
        return NoContent();
    }

    [HttpGet("payments")]
    public async Task<ActionResult<List<PaymentDto>>> Payments() =>
        await db.Payments.Where(p => p.ClientId == user.Id).OrderByDescending(p => p.CreatedAt)
            .Select(p => new PaymentDto(p.PaymentId, p.ParcelId, p.Parcel!.TrackingNumber, p.Amount, p.Method.ToString(), p.PaymentStatus.ToString(), p.CreatedAt))
            .ToListAsync();
}
