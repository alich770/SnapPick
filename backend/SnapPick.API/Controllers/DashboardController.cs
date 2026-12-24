using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SnapPick.API.Auth;
using SnapPick.BLL.Services;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;
using SnapPick.Common.Interfaces;
using SnapPick.DAL;

namespace SnapPick.API.Controllers;

/// <summary>The four headline numbers each role sees on their home screen after logging in.</summary>
[ApiController]
[Route("api/dashboard")]
[Authorize]
public class DashboardController(AppDbContext db, ICurrentUser user) : ControllerBase
{
    private static readonly ParcelStatus[] Moving =
        [ParcelStatus.DroppedOff, ParcelStatus.CollectedByDriver, ParcelStatus.InTransit, ParcelStatus.AtSortingHub, ParcelStatus.OutForDelivery, ParcelStatus.ArrivedAtPickupPoint];

    [HttpGet]
    public async Task<ActionResult<DashboardDto>> Get()
    {
        var id = CurrentUser.RequireId(user);
        var now = DateTime.UtcNow;
        var today = now.Date;
        var monthStart = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var openTask = TransferService.Open;

        switch (user.Role)
        {
            case Roles.Client:
            {
                var c = await db.Clients.FindAsync(id);
                var mine = db.Parcels.Where(p => p.SenderId == id || p.RecipientId == id);
                var spent = await db.Payments.Where(p => p.ClientId == id && p.PaymentStatus == PaymentStatus.Paid && p.CreatedAt >= monthStart).SumAsync(p => (decimal?)p.Amount) ?? 0;
                return new DashboardDto($"Welcome back, {c!.FullName.Split(' ')[0]}", "Track and send your parcels",
                [
                    new("In transit", (await mine.CountAsync(p => Moving.Contains(p.Status))).ToString()),
                    new("Ready for pickup", (await mine.CountAsync(p => p.RecipientId == id && p.Status == ParcelStatus.ReadyForPickup)).ToString()),
                    new("Delivered", (await mine.CountAsync(p => p.Status == ParcelStatus.PickedUp)).ToString()),
                    new("Spent this month", $"${spent:0.##}")
                ]);
            }
            case Roles.Agent:
            {
                var a = await db.Agents.FindAsync(id);
                var type = a!.PointType switch { PointType.Locker => "Locker", PointType.Branch => "Branch", _ => "Partner shop" };
                return new DashboardDto(a.PointName, $"{type} · {a.Address} · Capacity {a.CurrentLoad} / {a.MaxCapacity}",
                [
                    new("On shelf", (await db.Parcels.CountAsync(p => p.PickupAgentId == id && p.Status == ParcelStatus.ReadyForPickup)).ToString()),
                    new("To shelve / arriving", (await db.Parcels.CountAsync(p => p.PickupAgentId == id && (p.Status == ParcelStatus.ArrivedAtPickupPoint || p.Status == ParcelStatus.OutForDelivery))).ToString()),
                    new("Picked up today", (await db.ParcelStatusHistory.CountAsync(h => h.Status == ParcelStatus.PickedUp && h.CreatedAt >= today && db.Parcels.Any(p => p.ParcelId == h.ParcelId && p.PickupAgentId == id))).ToString()),
                    new("Expiring soon", (await db.Parcels.CountAsync(p => p.PickupAgentId == id && p.Status == ParcelStatus.ReadyForPickup && p.PickupDeadline < now.AddDays(2))).ToString())
                ]);
            }
            case Roles.Driver:
            {
                var d = await db.Drivers.Include(x => x.SortingCenter).FirstAsync(x => x.DriverId == id);
                var tasks = db.Transfers.Where(t => t.DriverId == id);
                return new DashboardDto($"Hi, {d.FullName.Split(' ')[0]}", $"Vehicle {d.VehiclePlate} · {d.SortingCenter!.CenterName}",
                [
                    new("Open tasks", (await tasks.CountAsync(t => openTask.Contains(t.TaskStatus))).ToString()),
                    new("To collect", (await tasks.CountAsync(t => openTask.Contains(t.TaskStatus) && t.TaskType == TaskType.Collection)).ToString()),
                    new("To deliver", (await tasks.CountAsync(t => openTask.Contains(t.TaskStatus) && t.TaskType == TaskType.Delivery)).ToString()),
                    new("Completed today", (await tasks.CountAsync(t => t.TaskStatus == TransferTaskStatus.Completed && t.DeliveredAt >= today)).ToString())
                ]);
            }
            case Roles.SortingCenter:
            {
                var s = await db.SortingCenters.FindAsync(id);
                var mine = db.Transfers.Where(t => t.SortingCenterId == id);
                return new DashboardDto(s!.CenterName, $"{s.City} · Daily capacity {s.DailyCapacity}",
                [
                    new("At the hub", (await db.Parcels.CountAsync(p => p.Status == ParcelStatus.AtSortingHub)).ToString()),
                    new("Waiting collection", (await db.Parcels.CountAsync(p => p.Status == ParcelStatus.DroppedOff)).ToString()),
                    new("Open tasks", (await mine.CountAsync(t => openTask.Contains(t.TaskStatus))).ToString()),
                    new("Returns", (await db.Parcels.CountAsync(p => p.Status == ParcelStatus.ReturnToSenderInitiated)).ToString())
                ]);
            }
            case Roles.OperationsManager:
            {
                return new DashboardDto("Operations", $"Network status · {now:dddd d MMMM}",
                [
                    new("Moving now", (await db.Parcels.CountAsync(p => Moving.Contains(p.Status))).ToString()),
                    new("Open exceptions", (await db.ParcelExceptions.CountAsync(e => e.Status == ExceptionStatus.Open)).ToString()),
                    new("Returns in progress", (await db.Parcels.CountAsync(p => p.Status == ParcelStatus.ReturnToSenderInitiated || (p.Status == ParcelStatus.InTransit && db.ReturnRequests.Any(r => r.ParcelId == p.ParcelId && r.ReturnStatus != ReturnStatus.Returned)))).ToString()),
                    new("Points full", (await db.Agents.CountAsync(a => a.IsApproved && a.IsActive && a.CurrentLoad >= a.MaxCapacity)).ToString())
                ]);
            }
            case Roles.Admin:
            {
                var revenue = await db.Payments.Where(p => p.PaymentStatus == PaymentStatus.Paid && p.CreatedAt >= monthStart).SumAsync(p => (decimal?)p.Amount) ?? 0;
                var pending = await db.Agents.CountAsync(x => !x.IsApproved) + await db.Drivers.CountAsync(x => !x.IsApproved)
                    + await db.SortingCenters.CountAsync(x => !x.IsApproved) + await db.Admins.CountAsync(x => !x.IsApproved);
                return new DashboardDto("System overview", $"All regions · {today:MMMM yyyy}",
                [
                    new("Parcels today", (await db.Parcels.CountAsync(p => p.CreatedAt >= today)).ToString()),
                    new("Revenue (month)", $"${revenue:0.##}"),
                    new("Pickup points", (await db.Agents.CountAsync(a => a.IsApproved && a.IsActive)).ToString()),
                    new("Pending approvals", pending.ToString())
                ]);
            }
            default:
                return Forbid();
        }
    }
}
