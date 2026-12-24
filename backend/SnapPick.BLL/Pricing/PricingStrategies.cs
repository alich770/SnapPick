using Microsoft.EntityFrameworkCore;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;
using SnapPick.Common.Exceptions;
using SnapPick.DAL;

namespace SnapPick.BLL.Pricing;

// Strategy pattern for pricing (document section 3.7). Factors: size, weight, service type, declared value.
public record PricingInput(ParcelSize Size, decimal WeightKg, decimal? DeclaredValue, bool Insured, PricingRule Rule);

public interface IPricingStrategy
{
    PricingModel Model { get; }
    PriceQuoteDto Calculate(PricingInput input);
}

// Shared calculation: size base × service multiplier, plus a per-kg charge above 1 kg, plus optional insurance.
public abstract class PricingStrategyBase : IPricingStrategy
{
    public abstract PricingModel Model { get; }

    public PriceQuoteDto Calculate(PricingInput i)
    {
        var basePrice = Round(i.Size.BasePrice * i.Rule.PriceMultiplier);
        var weight = Round(WeightCharge(i));
        var insurance = i.Insured && i.DeclaredValue is > 0
            ? Round(Math.Max(i.Rule.MinInsuranceFee, i.DeclaredValue.Value * i.Rule.InsuranceRatePercent / 100m))
            : 0m;
        var adjustment = Round(Adjustment(i, basePrice + weight));
        return new PriceQuoteDto(i.Rule.Code, i.Rule.DisplayName, basePrice, weight, adjustment, insurance,
            basePrice + weight + adjustment + insurance, i.Rule.DeliveryDays);
    }

    protected virtual decimal WeightCharge(PricingInput i) => Math.Max(0, i.WeightKg - 1m) * i.Rule.PerKgRate;

    // Service-specific surcharge or discount on top of base + weight.
    protected virtual decimal Adjustment(PricingInput i, decimal subtotal) => 0m;

    protected static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
}

public sealed class StandardPricing : PricingStrategyBase
{
    public override PricingModel Model => PricingModel.Standard;
}

// Express: faster delivery, with a minimum charge so small parcels still cover the priority handling.
public sealed class ExpressPricing : PricingStrategyBase
{
    public override PricingModel Model => PricingModel.Express;
    protected override decimal Adjustment(PricingInput i, decimal subtotal) => subtotal < 6m ? 6m - subtotal : 0m;
}

// Economy: slower delivery; the first 2 kg are included instead of the first 1 kg.
public sealed class EconomyPricing : PricingStrategyBase
{
    public override PricingModel Model => PricingModel.Economy;
    protected override decimal WeightCharge(PricingInput i) => Math.Max(0, i.WeightKg - 2m) * i.Rule.PerKgRate;
}

// Return shipment: flat price per size, no weight charge.
public sealed class ReturnShipmentPricing : PricingStrategyBase
{
    public override PricingModel Model => PricingModel.ReturnShipment;
    protected override decimal WeightCharge(PricingInput i) => 0m;
}

// Picks the strategy for a service type and loads its rule (the strategy "context").
// Service types are data (admins add and edit them); each one names the pricing model (strategy) it uses.
public class PricingService(AppDbContext db, IEnumerable<IPricingStrategy> strategies)
{
    private readonly Dictionary<PricingModel, IPricingStrategy> byModel = strategies.ToDictionary(s => s.Model);

    public async Task<PriceQuoteDto> Quote(int parcelSizeId, int serviceTypeId, decimal weightKg, decimal? declaredValue, bool insured)
    {
        var size = await db.ParcelSizes.FirstOrDefaultAsync(s => s.ParcelSizeId == parcelSizeId && s.IsActive)
            ?? throw new BusinessException("Choose a valid parcel size.");
        if (weightKg <= 0) throw new BusinessException("Enter the parcel weight.");
        if (weightKg > size.MaxWeightKg) throw new BusinessException($"{size.Name} parcels can weigh at most {size.MaxWeightKg} kg.");
        var rule = await db.PricingRules.FirstOrDefaultAsync(r => r.PricingRuleId == serviceTypeId && r.IsActive)
            ?? throw new BusinessException("That service type isn't available right now.");
        if (insured && declaredValue is not > 0) throw new BusinessException("Enter the declared value to insure the parcel.");
        return byModel[rule.PricingModel].Calculate(new PricingInput(size, weightKg, declaredValue, insured, rule));
    }
}
