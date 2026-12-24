using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SnapPick.BLL.Services;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;
using SnapPick.DAL;

namespace SnapPick.API.Controllers;

/// <summary>
/// Network oversight for admins and operations managers: every parcel, returns, pickup points and capacity, and reports.
/// </summary>
[ApiController]
[Route("api/operations")]
[Authorize(Roles = Roles.Management)]
public class OperationsController(AppDbContext db, ParcelService parcels, ReportService reports) : ControllerBase
{
    /// <summary>All parcels, newest first. Filter by status and/or search by tracking number, sender or recipient.</summary>
    [HttpGet("parcels")]
    public async Task<ActionResult<List<ParcelSummaryDto>>> Parcels([FromQuery] ParcelStatus? status, [FromQuery] string? search, [FromQuery] int take = 300)
    {
        var q = parcels.WithDetails();
        if (status is not null) q = q.Where(p => p.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            q = q.Where(p => p.TrackingNumber.ToLower().Contains(s) || p.RecipientName.ToLower().Contains(s) || p.Sender!.FullName.ToLower().Contains(s));
        }
        var list = await q.OrderByDescending(p => p.CreatedAt).Take(Math.Clamp(take, 1, 1000)).ToListAsync();
        return list.Select(ParcelService.ToSummary).ToList();
    }

    /// <summary>Return-to-sender requests and their progress.</summary>
    [HttpGet("returns")]
    public async Task<ActionResult<List<ReturnDto>>> Returns() =>
        await db.ReturnRequests.OrderByDescending(r => r.CreatedAt)
            .Select(r => new ReturnDto(r.ReturnId, r.ParcelId, r.Parcel!.TrackingNumber, r.Reason, r.ReturnStatus.ToString(), r.Parcel.Status.ToString(),
                r.Parcel.Sender!.FullName, r.Parcel.DropoffAgent!.PointName, r.CreatedAt, r.ReturnedAt))
            .ToListAsync();

    /// <summary>Every pickup point, including inactive and unapproved ones, with its current load.</summary>
    [HttpGet("pickup-points")]
    public async Task<ActionResult<List<PickupPointDto>>> PickupPoints() =>
        (await db.Agents.OrderBy(a => a.City).ThenBy(a => a.PointName).ToListAsync()).Select(ReferenceDataController.ToDto).ToList();

    /// <summary>Update a pickup point's details, hours, capacity, location, or switch it on/off.</summary>
    [HttpPut("pickup-points/{id:int}")]
    public async Task<ActionResult<PickupPointDto>> UpdatePickupPoint(int id, PickupPointUpdate req)
    {
        var a = await db.Agents.FindAsync(id);
        if (a is null) return NotFound();
        if (req.MaxCapacity < a.CurrentLoad)
            return BadRequest(new ProblemDetails { Title = $"Capacity can't be lower than the {a.CurrentLoad} parcels already there." });
        (a.PointName, a.PointType, a.Address, a.City, a.ContactPerson, a.Phone, a.OpeningHours, a.MaxCapacity, a.IsActive, a.Latitude, a.Longitude) =
            (req.PointName.Trim(), req.PointType, req.Address.Trim(), req.City.Trim(), req.ContactPerson.Trim(), req.Phone.Trim(),
             req.OpeningHours.Trim(), req.MaxCapacity, req.IsActive, req.Latitude, req.Longitude);
        await db.SaveChangesAsync();
        return ReferenceDataController.ToDto(a);
    }

    /// <summary>The list of available reports.</summary>
    [HttpGet("reports")]
    public ActionResult<ReportInfoDto[]> ReportCatalog() => ReportService.Catalog;

    /// <summary>Run one report. Dates default to the last 30 days.</summary>
    [HttpGet("reports/{key}")]
    public Task<ReportDto> Report(string key, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => reports.Run(key, from, to);
}
