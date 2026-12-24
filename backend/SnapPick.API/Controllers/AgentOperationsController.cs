using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SnapPick.API.Auth;
using SnapPick.BLL.Services;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;
using SnapPick.Common.Interfaces;

namespace SnapPick.API.Controllers;

/// <summary>What a pickup point (agent) does at the counter: drop-offs, receiving from drivers, and handing parcels to recipients.</summary>
[ApiController]
[Route("api/agent")]
[Authorize(Roles = Roles.Agent)]
public class AgentOperationsController(ParcelService parcels, ICurrentUser user) : ControllerBase
{
    /// <summary>
    /// Parcels for one counter view: shelf (ready for pickup), arrived (to shelve), incoming (out for delivery),
    /// dropoffs (waiting for a driver), expiring, returns.
    /// </summary>
    [HttpGet("parcels")]
    public async Task<ActionResult<List<ParcelSummaryDto>>> Parcels([FromQuery] string view = "shelf")
    {
        var id = CurrentUser.RequireId(user);
        var soon = DateTime.UtcNow.AddDays(2);
        var q = parcels.WithDetails();
        q = view switch
        {
            "dropoffs" => q.Where(p => p.DropoffAgentId == id && p.Status == ParcelStatus.DroppedOff),
            "arrived" => q.Where(p => p.PickupAgentId == id && p.Status == ParcelStatus.ArrivedAtPickupPoint),
            "incoming" => q.Where(p => p.PickupAgentId == id && p.Status == ParcelStatus.OutForDelivery),
            "expiring" => q.Where(p => p.PickupAgentId == id && p.Status == ParcelStatus.ReadyForPickup && p.PickupDeadline < soon),
            "returns" => q.Where(p => (p.HeldAtAgentId == id && (p.Status == ParcelStatus.PickupExpired || p.Status == ParcelStatus.ReturnToSenderInitiated))
                                      || (p.DropoffAgentId == id && p.Status == ParcelStatus.ReturnedToSender)),
            _ => q.Where(p => p.PickupAgentId == id && p.Status == ParcelStatus.ReadyForPickup)
        };
        var list = await q.OrderBy(p => p.PickupDeadline).ThenByDescending(p => p.CreatedAt).ToListAsync();
        return list.Select(ParcelService.ToSummary).ToList();
    }

    /// <summary>Look up a scanned code (QR link, QR code or tracking number) and say what can be done with it here.</summary>
    [HttpPost("scan")]
    public async Task<ActionResult<ScanResultDto>> Scan(ScanRequest req)
    {
        var id = CurrentUser.RequireId(user);
        var p = await parcels.FindByCode(req.Code);
        var (action, message) = p switch
        {
            { Status: ParcelStatus.Created or ParcelStatus.LabelGenerated } when p.DropoffAgentId == id =>
                ("ReceiveDropoff", "The sender is dropping this parcel off. Check the label and accept it."),
            { Status: ParcelStatus.ArrivedAtPickupPoint } when p.PickupAgentId == id =>
                ("ReceiveFromDriver", "The driver delivered this parcel. Shelve it to make it ready for pickup."),
            { Status: ParcelStatus.ReadyForPickup } when p.PickupAgentId == id =>
                ("ConfirmPickup", "The recipient is collecting this parcel. Ask for their pickup code."),
            _ when p.DropoffAgentId != id && p.PickupAgentId != id =>
                ("None", $"This parcel doesn't belong to your point. It goes from {p.DropoffAgent?.PointName} to {p.PickupAgent?.PointName}."),
            _ => ("None", $"Nothing to do at the counter. The parcel is {ParcelService.Label(p.Status)}."),
        };
        return new ScanResultDto(ParcelService.ToSummary(p), action, message);
    }

    /// <summary>Sender hands the parcel over at the drop-off counter.</summary>
    [HttpPost("receive-dropoff")]
    public async Task<ActionResult<ParcelSummaryDto>> ReceiveDropoff(ScanRequest req)
    {
        var parcel = await parcels.FindByCode(req.Code);
        await parcels.ReceiveDropoff(parcel, CurrentUser.RequireId(user));
        return ParcelService.ToSummary(parcel);
    }

    /// <summary>The driver has delivered the parcel; the agent shelves it and the pickup deadline starts.</summary>
    [HttpPost("receive-from-driver")]
    public async Task<ActionResult<ParcelSummaryDto>> ReceiveFromDriver(ScanRequest req)
    {
        var parcel = await parcels.FindByCode(req.Code);
        await parcels.ReceiveFromDriver(parcel, CurrentUser.RequireId(user));
        return ParcelService.ToSummary(parcel);
    }

    /// <summary>Recipient collects the parcel: the agent scans it and enters the pickup code and the collector's name.</summary>
    [HttpPost("confirm-pickup")]
    public async Task<ActionResult<ParcelSummaryDto>> ConfirmPickup(PickupConfirmRequest req)
    {
        var parcel = await parcels.FindByCode(req.Code);
        await parcels.ConfirmPickup(parcel, CurrentUser.RequireId(user), req.Pin, req.RecipientName, req.Notes);
        return ParcelService.ToSummary(parcel);
    }
}
