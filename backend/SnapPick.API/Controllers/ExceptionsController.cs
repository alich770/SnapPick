using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SnapPick.BLL.Services;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;
using SnapPick.Common.Exceptions;
using SnapPick.Common.Interfaces;
using SnapPick.DAL;

namespace SnapPick.API.Controllers;

/// <summary>Parcel exceptions: damaged, lost, wrong pickup point, not collected, point full, driver delay.</summary>
[ApiController]
[Route("api/exceptions")]
public class ExceptionsController(AppDbContext db, ExceptionService exceptions, ParcelService parcels, ICurrentUser user) : ControllerBase
{
    /// <summary>Drivers, agents, sorting centers and managers report a problem with a parcel (by its code).</summary>
    [Authorize(Roles = Roles.Driver + "," + Roles.Agent + "," + Roles.SortingCenter + "," + Roles.Management)]
    [HttpPost]
    public async Task<ActionResult<ExceptionDto>> Report(ReportExceptionRequest req)
    {
        var parcel = await parcels.FindByCode(req.Code);
        if (user.Role == Roles.Agent && parcel.DropoffAgentId != user.Id && parcel.PickupAgentId != user.Id && parcel.HeldAtAgentId != user.Id
            && req.Type != ExceptionType.WrongPickupPoint)
            throw new BusinessException("This parcel doesn't pass through your point. Report it as a wrong pickup point instead.");
        if (user.Role == Roles.Driver && !await db.Transfers.AnyAsync(t => t.ParcelId == parcel.ParcelId && t.DriverId == user.Id))
            throw new BusinessException("You can only report parcels from your own tasks.");

        var ex = await exceptions.Report(parcel, req.Type, req.Description);
        await db.SaveChangesAsync();
        return await exceptions.Query(e => e.ExceptionId == ex.ExceptionId).FirstAsync();
    }

    /// <summary>Exceptions for review. Status = Open or Resolved (default: all).</summary>
    [Authorize(Roles = Roles.Management + "," + Roles.SortingCenter)]
    [HttpGet]
    public async Task<ActionResult<List<ExceptionDto>>> List([FromQuery] ExceptionStatus? status, [FromQuery] int take = 200)
    {
        var q = exceptions.Query(status is null ? null : e => e.Status == status);
        return await q.Take(Math.Clamp(take, 1, 500)).ToListAsync();
    }

    /// <summary>Operations managers resolve an exception: resume, return to sender, close as lost, or no action.</summary>
    [Authorize(Roles = Roles.Management)]
    [HttpPost("{id:int}/resolve")]
    public async Task<ActionResult<ExceptionDto>> Resolve(int id, ResolveExceptionRequest req)
    {
        await exceptions.Resolve(id, req);
        return await exceptions.Query(e => e.ExceptionId == id).FirstAsync();
    }
}
