using Microsoft.EntityFrameworkCore;
using SnapPick.BLL.Services;
using SnapPick.Common.Entities;
using SnapPick.Common.Exceptions;
using SnapPick.DAL;

namespace SnapPick.BLL.Documents;

// Builds the data for each document and renders it to PDF.
public class DocumentService(AppDbContext db, ParcelService parcels, SettingsService settings, JourneyService journeys, IConfiguration config)
{
    /// <summary>What the label's QR code encodes: a tracking link that also carries the label code for scanners.</summary>
    public string QrValue(Parcel p, ParcelCode code) =>
        $"{(config["App:PublicUrl"] ?? "http://localhost:3000").TrimEnd('/')}/track/{p.TrackingNumber}?c={Uri.EscapeDataString(code.QrCode)}";

    public async Task<byte[]> ShipmentLabel(int parcelId)
    {
        var p = await parcels.WithDetails().Include(x => x.Codes).FirstOrDefaultAsync(x => x.ParcelId == parcelId)
            ?? throw new BusinessException("Parcel not found.", 404);
        var code = p.Codes.First();
        var hub = (await journeys.Build(p)).Stops.FirstOrDefault(s => s.Kind == "SortingCenter");
        var payment = await db.Payments.FirstOrDefaultAsync(x => x.ParcelId == p.ParcelId);
        var pickup = p.PickupAgent!;

        var data = new LabelData(
            p.TrackingNumber, QrValue(p, code), p.CreatedAt,
            p.Service!.Code, p.Service.DisplayName, p.ParcelSize!.Code, p.ParcelSize.Name,
            p.WeightKg, p.DeclaredValue, p.Insured,
            payment is { Method: PaymentMethod.Cash, PaymentStatus: PaymentStatus.Pending } ? $"TO COLLECT AT DROP-OFF: ${p.Price:0.00}" : $"PAID ${p.Price:0.00}",
            $"P-{pickup.AgentId:0000}", hub is null ? "—" : HubCode(hub.Name),
            p.Sender!.FullName, p.Sender.Phone, p.Sender.Email, p.DropoffAgent!.PointName,
            p.RecipientName, p.RecipientPhone, p.RecipientEmail,
            pickup.PointName, $"{pickup.Address}, {pickup.City}", pickup.OpeningHours, await settings.PickupDays(pickup.PointType),
            await settings.Get(SettingsService.SupportPhone));
        return new ShipmentLabelDocument(data).Render();
    }

    public async Task<byte[]> PickupProof(int parcelId)
    {
        var p = await parcels.WithDetails().Include(x => x.History).FirstOrDefaultAsync(x => x.ParcelId == parcelId)
            ?? throw new BusinessException("Parcel not found.", 404);
        var proof = await db.ProofOfDelivery.Where(x => x.ParcelId == parcelId && x.ProofType == ProofType.PinCode)
            .OrderByDescending(x => x.PodId).FirstOrDefaultAsync()
            ?? throw new BusinessException("This parcel hasn't been collected yet, so there's no proof of pickup.", 404);
        var agent = await db.Agents.FindAsync(proof.AgentId);
        var masked = proof.PickupCode.Length >= 2 ? new string('•', proof.PickupCode.Length - 2) + proof.PickupCode[^2..] : "verified";

        return new PickupProofDocument(new PickupProofData(
            p.TrackingNumber, proof.RecipientName, agent?.PointName ?? "", agent is null ? "" : $"{agent.Address}, {agent.City}",
            $"{agent?.PointName} (agent)", proof.ConfirmedAt, masked, proof.Notes, p.Sender!.FullName,
            p.Service!.DisplayName, p.ParcelSize!.Name, p.WeightKg, History(p))).Render();
    }

    public async Task<byte[]> ReturnReport(int parcelId)
    {
        var p = await parcels.WithDetails().Include(x => x.History).FirstOrDefaultAsync(x => x.ParcelId == parcelId)
            ?? throw new BusinessException("Parcel not found.", 404);
        var ret = await db.ReturnRequests.Where(r => r.ParcelId == parcelId).OrderByDescending(r => r.ReturnId).FirstOrDefaultAsync()
            ?? throw new BusinessException("This parcel has no return.", 404);
        var exceptions = await db.ParcelExceptions.Where(e => e.ParcelId == parcelId).OrderBy(e => e.CreatedAt)
            .Select(e => new { e.ExceptionType, e.Description, e.Resolution, e.ResolutionNotes }).ToListAsync();

        return new ReturnReportDocument(new ReturnReportData(
            p.TrackingNumber, ret.Reason, ret.ReturnStatus.ToString(), ret.CreatedAt, ret.ReturnedAt,
            p.Sender!.FullName, p.Sender.Phone, $"{p.DropoffAgent!.PointName}, {p.DropoffAgent.Address}",
            p.RecipientName, p.PickupAgent!.PointName, History(p),
            exceptions.Select(e => (e.ExceptionType.ToString(), e.Description, e.Resolution is null ? "" : $"{e.Resolution} {e.ResolutionNotes}".Trim())).ToList()
        )).Render();
    }

    private static List<(string, string, DateTime)> History(Parcel p) =>
        p.History.OrderBy(h => h.CreatedAt).Select(h => (Pretty(h.Status), h.LocationNote, h.CreatedAt)).ToList();

    private static string Pretty(ParcelStatus s)
    {
        var l = ParcelService.Label(s);
        return char.ToUpperInvariant(l[0]) + l[1..];
    }

    private static string HubCode(string hubName) =>
        new string(hubName.Where(char.IsLetter).Take(3).ToArray()).ToUpperInvariant() + "-HUB";
}
