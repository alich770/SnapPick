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

/// <summary>
/// Parcel movements. Sorting centers schedule tasks for their own drivers; operations managers can use any driver.
/// Collection (drop-off point -> hub), HubTransfer (hub -> hub), Delivery (hub -> pickup point),
/// Return (pickup point or hub -> sender's drop-off point).
/// </summary>
[ApiController]
[Route("api/transfers")]
public class TransfersController(AppDbContext db, TransferService transfers, ParcelService parcels, ICurrentUser user) : ControllerBase
{
    private const string Planners = Roles.SortingCenter + "," + Roles.Management;

    /// <summary>Parcels waiting for a movement task (dropped off, at a hub, or waiting to be returned).</summary>
    [Authorize(Roles = Planners)]
    [HttpGet("queue")]
    public async Task<ActionResult<List<ParcelSummaryDto>>> Queue()
    {
        var waiting = new[] { ParcelStatus.DroppedOff, ParcelStatus.AtSortingHub, ParcelStatus.ReturnToSenderInitiated };
        var list = await parcels.WithDetails()
            .Where(p => waiting.Contains(p.Status))
            .Where(p => !db.Transfers.Any(t => t.ParcelId == p.ParcelId && TransferService.Open.Contains(t.TaskStatus)))
            .OrderBy(p => p.CreatedAt)
            .ToListAsync();
        return list.Select(ParcelService.ToSummary).ToList();
    }

    /// <summary>Drivers who can be assigned: the hub's own drivers, or every driver for operations managers.</summary>
    [Authorize(Roles = Planners)]
    [HttpGet("drivers")]
    public async Task<ActionResult<List<DriverDto>>> Drivers()
    {
        var q = db.Drivers.Where(d => d.IsApproved);
        if (user.Role == Roles.SortingCenter) q = q.Where(d => d.SortingCenterId == user.Id);
        return await q.OrderBy(d => d.FullName)
            .Select(d => new DriverDto(d.DriverId, d.FullName, d.Phone, d.VehiclePlate, d.SortingCenterId, d.SortingCenter!.CenterName))
            .ToListAsync();
    }

    [Authorize(Roles = Planners)]
    [HttpPost]
    public async Task<ActionResult<TransferDto>> Create(CreateTransferRequest req)
    {
        var anyHub = user.IsManagement;
        var t = await transfers.Create(anyHub ? 0 : CurrentUser.RequireId(user), req, anyHub);
        return (await transfers.Load(x => x.TransferId == t.TransferId)).Single();
    }

    /// <summary>Drivers see their own tasks, sorting centers their hub's tasks, operations managers every task.</summary>
    [Authorize(Roles = Roles.Driver + "," + Planners)]
    [HttpGet]
    public async Task<ActionResult<List<TransferDto>>> List([FromQuery] bool openOnly = true)
    {
        var id = CurrentUser.RequireId(user);
        var role = user.Role;
        return await transfers.Load(t =>
            (role == Roles.Driver ? t.DriverId == id : role == Roles.SortingCenter ? t.SortingCenterId == id : true)
            && (!openOnly || TransferService.Open.Contains(t.TaskStatus)));
    }

    /// <summary>Driver picks the parcel up (collection, departure, out for delivery, or return).</summary>
    [Authorize(Roles = Roles.Driver)]
    [HttpPost("{id:int}/start")]
    public async Task<ActionResult<TransferDto>> Start(int id)
    {
        await transfers.Start(id, CurrentUser.RequireId(user));
        return (await transfers.Load(t => t.TransferId == id)).Single();
    }

    /// <summary>Driver hands the parcel over at the destination, recording its condition and any notes.</summary>
    [Authorize(Roles = Roles.Driver)]
    [HttpPost("{id:int}/complete")]
    public async Task<ActionResult<TransferDto>> Complete(int id, CompleteTransferRequest? req)
    {
        await transfers.Complete(id, CurrentUser.RequireId(user), req ?? new CompleteTransferRequest());
        return (await transfers.Load(t => t.TransferId == id)).Single();
    }

    /// <summary>The movement couldn't be completed (e.g. shop closed). A failed delivery goes back to the hub.</summary>
    [Authorize(Roles = Roles.Driver)]
    [HttpPost("{id:int}/fail")]
    public async Task<ActionResult<TransferDto>> Fail(int id, FailTransferRequest req)
    {
        await transfers.Fail(id, CurrentUser.RequireId(user), req.Reason);
        return (await transfers.Load(t => t.TransferId == id)).Single();
    }
}
