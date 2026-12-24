using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;
using SnapPick.DAL;

namespace SnapPick.API.Controllers;

/// <summary>Public lookup data: pickup points, parcel sizes, service types with pricing, sorting centers.</summary>
[ApiController]
[Route("api")]
[AllowAnonymous]
public class ReferenceDataController(AppDbContext db) : ControllerBase
{
    /// <summary>Pickup points accepting parcels. Filter by city, name or address.</summary>
    [HttpGet("pickup-points")]
    public async Task<ActionResult<List<PickupPointDto>>> PickupPoints([FromQuery] string? search)
    {
        var q = db.Agents.Where(a => a.IsApproved && a.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            q = q.Where(a => a.City.ToLower().Contains(s) || a.PointName.ToLower().Contains(s) || a.Address.ToLower().Contains(s));
        }
        return (await q.OrderBy(a => a.City).ThenBy(a => a.PointName).ToListAsync()).Select(ToDto).ToList();
    }

    [HttpGet("parcel-sizes")]
    public async Task<ActionResult<List<ParcelSizeDto>>> ParcelSizes() =>
        (await db.ParcelSizes.Where(s => s.IsActive).OrderBy(s => s.BasePrice).ToListAsync()).Select(ToDto).ToList();

    /// <summary>Service types that can be booked right now (set up by admins) and their pricing.</summary>
    [HttpGet("service-types")]
    public async Task<ActionResult<List<PricingRuleDto>>> ServiceTypes() =>
        (await db.PricingRules.Where(r => r.IsActive).ToListAsync()).OrderBy(r => r.PricingModel).ThenBy(r => r.DisplayName).Select(ToDto).ToList();

    /// <summary>Approved sorting centers (used by the driver sign-up form and hub transfers).</summary>
    [HttpGet("sorting-centers")]
    public async Task<ActionResult<List<SortingCenterDto>>> SortingCenters() =>
        await db.SortingCenters.Where(s => s.IsApproved).OrderBy(s => s.CenterName)
            .Select(s => new SortingCenterDto(s.SortingCenterId, s.CenterName, s.City, s.Address, s.DailyCapacity, s.Latitude, s.Longitude))
            .ToListAsync();

    internal static PickupPointDto ToDto(Agent a) => new(a.AgentId, a.PointName, a.PointType.ToString(), a.Address, a.City, a.MaxCapacity,
        a.CurrentLoad, a.Latitude, a.Longitude, a.ContactPerson, a.Phone, a.OpeningHours, a.IsActive && a.IsApproved);

    internal static ParcelSizeDto ToDto(ParcelSize s) => new(s.ParcelSizeId, s.Code, s.Name, s.SizeLabel, s.MaxWeightKg, s.BasePrice, s.IsActive);

    internal static PricingRuleDto ToDto(PricingRule r) => new(r.PricingRuleId, r.Code, r.PricingModel.ToString(), r.DisplayName, r.Description,
        r.PriceMultiplier, r.PerKgRate, r.InsuranceRatePercent, r.MinInsuranceFee, r.DeliveryDays, r.IsActive);
}
