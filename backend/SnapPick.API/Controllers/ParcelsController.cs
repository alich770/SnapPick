using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SnapPick.API.Auth;
using SnapPick.BLL.Documents;
using SnapPick.BLL.Pricing;
using SnapPick.BLL.Services;
using SnapPick.BLL.Workflow;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;
using SnapPick.Common.Interfaces;
using SnapPick.DAL;

namespace SnapPick.API.Controllers;

/// <summary>Shipments: quote, create, list, detail, documents, cancel, and public tracking.</summary>
[ApiController]
[Route("api/parcels")]
public class ParcelsController(
    AppDbContext db, ParcelService parcels, JourneyService journeys, PricingService pricing, DocumentService documents,
    ExceptionService exceptions, ICurrentUser user) : ControllerBase
{
    /// <summary>Price for a size, service type, weight and optional insurance. No login needed.</summary>
    [AllowAnonymous]
    [HttpPost("quote")]
    public Task<PriceQuoteDto> Quote(PriceQuoteRequest req) =>
        pricing.Quote(req.ParcelSizeId, req.ServiceTypeId, req.WeightKg, req.DeclaredValue, req.Insured);

    /// <summary>Client creates a shipment. The label (QR code) is generated immediately.</summary>
    [Authorize(Roles = Roles.Client)]
    [HttpPost]
    public async Task<ActionResult<ParcelDetailDto>> Create(CreateParcelRequest req)
    {
        var parcel = await parcels.Create(CurrentUser.RequireId(user), req);
        return CreatedAtAction(nameof(Get), new { id = parcel.ParcelId }, await Detail(parcel.ParcelId));
    }

    /// <summary>Parcels the logged-in client sent or is receiving.</summary>
    [Authorize(Roles = Roles.Client)]
    [HttpGet("mine")]
    public async Task<ActionResult<List<ParcelSummaryDto>>> Mine([FromQuery] string direction = "all")
    {
        var id = CurrentUser.RequireId(user);
        var query = parcels.WithDetails();
        query = direction switch
        {
            "sent" => query.Where(p => p.SenderId == id),
            "received" => query.Where(p => p.RecipientId == id),
            _ => query.Where(p => p.SenderId == id || p.RecipientId == id)
        };
        var list = await query.OrderByDescending(p => p.CreatedAt).ToListAsync();
        return list.Select(ParcelService.ToSummary).ToList();
    }

    /// <summary>Full parcel detail. Clients see their own parcels, agents the parcels passing through their point.</summary>
    [Authorize]
    [HttpGet("{id:int}")]
    public async Task<ActionResult<ParcelDetailDto>> Get(int id)
    {
        var parcel = await db.Parcels.FindAsync(id);
        if (parcel is null) return NotFound();
        if (!CanSee(parcel)) return Forbid();
        return await Detail(id);
    }

    /// <summary>Public tracking by tracking number (or the link printed in the label's QR code). No login needed.</summary>
    [AllowAnonymous]
    [HttpGet("track/{code}")]
    public async Task<ActionResult<TrackingDto>> Track(string code)
    {
        var parcel = await parcels.FindByCode(code);
        var history = await db.ParcelStatusHistory.Where(h => h.ParcelId == parcel.ParcelId).OrderBy(h => h.CreatedAt)
            .Select(h => new StatusHistoryDto(h.Status.ToString(), h.LocationNote, h.CreatedAt)).ToListAsync();
        return new TrackingDto(parcel.TrackingNumber, parcel.Status.ToString(), parcel.CurrentLocation,
            parcel.PickupAgent!.PointName, $"{parcel.PickupAgent.Address}, {parcel.PickupAgent.City}", parcel.PickupDeadline,
            history, await journeys.Build(parcel));
    }

    /// <summary>Sender cancels a shipment that hasn't been dropped off yet. Paid shipments are refunded.</summary>
    [Authorize(Roles = Roles.Client)]
    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id)
    {
        var parcel = await parcels.WithDetails().FirstOrDefaultAsync(p => p.ParcelId == id);
        if (parcel is null) return NotFound();
        if (parcel.SenderId != user.Id) return Forbid();
        await parcels.Cancel(parcel);
        return NoContent();
    }

    /// <summary>Printable shipping label (PDF, 100x150 mm) with the QR code.</summary>
    [Authorize]
    [HttpGet("{id:int}/label")]
    public Task<IActionResult> Label(int id) => Pdf(id, IsSenderOrStaff,
        () => documents.ShipmentLabel(id), p => $"snappick-label-{p.TrackingNumber}.pdf");

    /// <summary>Proof of pickup (PDF), available once the recipient has collected the parcel.</summary>
    [Authorize]
    [HttpGet("{id:int}/pickup-proof")]
    public Task<IActionResult> PickupProof(int id) => Pdf(id, CanSee,
        () => documents.PickupProof(id), p => $"snappick-pickup-proof-{p.TrackingNumber}.pdf");

    /// <summary>Return report (PDF) for parcels sent back to the sender.</summary>
    [Authorize]
    [HttpGet("{id:int}/return-report")]
    public Task<IActionResult> ReturnReport(int id) => Pdf(id, IsSenderOrStaff,
        () => documents.ReturnReport(id), p => $"snappick-return-{p.TrackingNumber}.pdf");

    private async Task<IActionResult> Pdf(int id, Func<Parcel, bool> allowed, Func<Task<byte[]>> render, Func<Parcel, string> name)
    {
        var parcel = await db.Parcels.FindAsync(id);
        if (parcel is null) return NotFound();
        if (!CanSee(parcel) || !allowed(parcel)) return Forbid();
        return File(await render(), "application/pdf", name(parcel));
    }

    private bool IsSenderOrStaff(Parcel p) => user.Role != Roles.Client || p.SenderId == user.Id;

    private bool CanSee(Parcel p) => user.Role switch
    {
        Roles.Client => p.SenderId == user.Id || p.RecipientId == user.Id,
        Roles.Agent => p.DropoffAgentId == user.Id || p.PickupAgentId == user.Id,
        _ => true
    };

    private async Task<ParcelDetailDto> Detail(int id)
    {
        var p = await parcels.WithDetails().Include(x => x.History).Include(x => x.Codes).FirstAsync(x => x.ParcelId == id);
        var code = p.Codes.FirstOrDefault();
        var payment = await db.Payments.Where(x => x.ParcelId == id).Select(x => x.PaymentStatus.ToString()).FirstOrDefaultAsync();

        // The QR code (a tracking link) is the label, shown to the sender and staff; the PIN is the recipient's secret.
        var isSender = IsSenderOrStaff(p);
        var isRecipient = user.Role == Roles.Client && p.RecipientId == user.Id;
        var hasProof = await db.ProofOfDelivery.AnyAsync(x => x.ParcelId == id && x.ProofType == ProofType.PinCode);
        var hasReturn = await db.ReturnRequests.AnyAsync(x => x.ParcelId == id);
        var incidents = user.Role == Roles.Client
            ? []
            : await exceptions.Query(e => e.ParcelId == id).ToListAsync();

        return new ParcelDetailDto(
            ParcelService.ToSummary(p),
            p.History.OrderBy(h => h.CreatedAt).Select(h => new StatusHistoryDto(h.Status.ToString(), h.LocationNote, h.CreatedAt)).ToList(),
            isSender && code is not null ? documents.QrValue(p, code) : null,
            isRecipient && p.Status == ParcelStatus.ReadyForPickup ? code?.PickupPin : null,
            payment,
            await journeys.Build(p),
            isSender ? p.RecipientPhone : "", isSender ? p.RecipientEmail : "", p.DeclaredValue, p.Insured,
            p.SenderId == user.Id && user.Role == Roles.Client && ParcelStates.For(p.Status).CanCancel,
            hasProof, hasReturn, incidents);
    }
}
