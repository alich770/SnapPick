using Microsoft.EntityFrameworkCore;
using SnapPick.DAL;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;

namespace SnapPick.BLL.Services;

// Builds the map view of a parcel's trip: drop-off point → sorting center → pickup point,
// plus where the parcel is right now based on its status.
public class JourneyService(AppDbContext db)
{
    private static readonly ParcelStatus[] PastHub =
        [ParcelStatus.AtSortingHub, ParcelStatus.InTransit, ParcelStatus.OutForDelivery, ParcelStatus.ArrivedAtPickupPoint, ParcelStatus.ReadyForPickup,
         ParcelStatus.PickedUp, ParcelStatus.PickupExpired, ParcelStatus.ReturnToSenderInitiated, ParcelStatus.ReturnedToSender];

    private static readonly ParcelStatus[] AtPickup =
        [ParcelStatus.ArrivedAtPickupPoint, ParcelStatus.ReadyForPickup, ParcelStatus.PickedUp, ParcelStatus.PickupExpired,
         ParcelStatus.ReturnToSenderInitiated, ParcelStatus.ReturnedToSender];

    /// <summary>Requires DropoffAgent and PickupAgent to be loaded.</summary>
    public async Task<JourneyDto> Build(Parcel p)
    {
        // The hub is the sorting center that handled the parcel; before any task exists, the nearest approved hub.
        var hub = await db.Transfers.Where(t => t.ParcelId == p.ParcelId).OrderByDescending(t => t.TransferId)
                      .Select(t => t.SortingCenter).FirstOrDefaultAsync()
                  ?? await NearestHub(p.DropoffAgent!);

        var dropoff = p.DropoffAgent!;
        var pickup = p.PickupAgent!;
        var droppedOff = p.Status is not (ParcelStatus.Created or ParcelStatus.LabelGenerated or ParcelStatus.Cancelled);

        var stops = new List<JourneyStopDto>
        {
            new("DropOff", dropoff.PointName, $"{dropoff.Address}, {dropoff.City}", dropoff.Latitude, dropoff.Longitude, droppedOff),
        };
        if (hub is not null)
            stops.Add(new("SortingCenter", hub.CenterName, $"{hub.Address}, {hub.City}", hub.Latitude, hub.Longitude, PastHub.Contains(p.Status)));
        stops.Add(new("PickupPoint", pickup.PointName, $"{pickup.Address}, {pickup.City}", pickup.Latitude, pickup.Longitude, AtPickup.Contains(p.Status)));

        return new JourneyDto(stops, Current(p, dropoff, hub, pickup));
    }

    private static JourneyPositionDto? Current(Parcel parcel, Agent dropoff, SortingCenter? hub, Agent pickup)
    {
        (double, double)? D = Pos(dropoff.Latitude, dropoff.Longitude);
        (double, double)? H = hub is null ? null : Pos(hub.Latitude, hub.Longitude);
        (double, double)? P = Pos(pickup.Latitude, pickup.Longitude);

        var heldAtPickup = parcel.HeldAtAgentId == pickup.AgentId;
        return parcel.Status switch
        {
            ParcelStatus.Created or ParcelStatus.LabelGenerated => At(D, $"Waiting to be dropped off at {dropoff.PointName}"),
            ParcelStatus.Cancelled => null,
            ParcelStatus.DroppedOff => At(D, $"At {dropoff.PointName}, waiting for a driver"),
            ParcelStatus.CollectedByDriver => Between(D, H ?? P, "With a driver, on the way to the sorting hub"),
            ParcelStatus.AtSortingHub => At(H ?? D, $"At {hub?.CenterName ?? "the sorting hub"}"),
            ParcelStatus.OutForDelivery => Between(H ?? D, P, $"Out for delivery to {pickup.PointName}"),
            ParcelStatus.ArrivedAtPickupPoint => At(P, $"Arrived at {pickup.PointName}"),
            ParcelStatus.ReadyForPickup => At(P, $"Ready for pickup at {pickup.PointName}"),
            ParcelStatus.PickedUp => At(P, $"Collected at {pickup.PointName}"),
            ParcelStatus.PickupExpired => At(P, $"Pickup deadline passed at {pickup.PointName}"),
            ParcelStatus.ReturnToSenderInitiated => At(heldAtPickup ? P : H ?? P, "Waiting to be returned to the sender"),
            // In transit is either a hub-to-hub move or the return trip.
            ParcelStatus.InTransit => parcel.CurrentLocation.Contains("return", StringComparison.OrdinalIgnoreCase)
                ? Between(P, D, parcel.CurrentLocation)
                : At(H ?? D, parcel.CurrentLocation),
            ParcelStatus.ReturnedToSender => At(D, $"Returned to {dropoff.PointName}"),
            ParcelStatus.Damaged or ParcelStatus.Lost => null,
            _ => null,
        };
    }

    private async Task<SortingCenter?> NearestHub(Agent from)
    {
        var hubs = await db.SortingCenters.Where(s => s.IsApproved).ToListAsync();
        if (from.Latitude is null || from.Longitude is null) return hubs.FirstOrDefault();
        return hubs.Where(h => h.Latitude is not null && h.Longitude is not null)
                   .OrderBy(h => Math.Pow(h.Latitude!.Value - from.Latitude.Value, 2) + Math.Pow(h.Longitude!.Value - from.Longitude.Value, 2))
                   .FirstOrDefault() ?? hubs.FirstOrDefault();
    }

    private static (double, double)? Pos(double? lat, double? lng) => lat is null || lng is null ? null : (lat.Value, lng.Value);

    private static JourneyPositionDto? At((double Lat, double Lng)? p, string label) =>
        p is null ? null : new JourneyPositionDto(p.Value.Lat, p.Value.Lng, label, false);

    private static JourneyPositionDto? Between((double Lat, double Lng)? a, (double Lat, double Lng)? b, string label) =>
        a is null || b is null ? At(a ?? b, label) : new JourneyPositionDto((a.Value.Lat + b.Value.Lat) / 2, (a.Value.Lng + b.Value.Lng) / 2, label, true);
}
