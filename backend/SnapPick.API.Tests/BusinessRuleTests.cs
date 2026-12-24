using SnapPick.BLL.Pricing;
using SnapPick.BLL.Workflow;
using SnapPick.Common.Entities;

namespace SnapPick.API.Tests;

// Pure business rules (no database): pricing strategies and the parcel state machine.
public class BusinessRuleTests
{
    private static readonly ParcelSize Medium = new() { Code = "M", Name = "Medium", MaxWeightKg = 5, BasePrice = 5m };

    private static PricingRule Rule(PricingModel model, decimal multiplier, decimal perKg) => new()
    {
        Code = model.ToString()[..3].ToUpperInvariant(), PricingModel = model, DisplayName = model.ToString(), PriceMultiplier = multiplier, PerKgRate = perKg,
        InsuranceRatePercent = 2m, MinInsuranceFee = 1m, DeliveryDays = 3
    };

    [Fact]
    public void Standard_charges_weight_above_one_kg()
    {
        var q = new StandardPricing().Calculate(new PricingInput(Medium, 3m, null, false, Rule(PricingModel.Standard, 1m, 0.5m)));
        Assert.Equal(5m, q.BasePrice);
        Assert.Equal(1m, q.WeightCharge);
        Assert.Equal(6m, q.Total);
    }

    [Fact]
    public void Economy_includes_the_first_two_kg()
    {
        var q = new EconomyPricing().Calculate(new PricingInput(Medium, 2m, null, false, Rule(PricingModel.Economy, 0.8m, 0.4m)));
        Assert.Equal(0m, q.WeightCharge);
        Assert.Equal(4m, q.Total);
    }

    [Fact]
    public void Express_never_costs_less_than_its_minimum()
    {
        var tiny = new ParcelSize { Code = "S", Name = "Small", MaxWeightKg = 2, BasePrice = 1m };
        var q = new ExpressPricing().Calculate(new PricingInput(tiny, 0.5m, null, false, Rule(PricingModel.Express, 1.6m, 0.75m)));
        Assert.Equal(6m, q.Total);
    }

    [Fact]
    public void Insurance_uses_the_minimum_fee_for_low_values()
    {
        var q = new StandardPricing().Calculate(new PricingInput(Medium, 1m, 10m, true, Rule(PricingModel.Standard, 1m, 0.5m)));
        Assert.Equal(1m, q.Insurance);
    }

    [Theory]
    [InlineData(ParcelStatus.LabelGenerated, ParcelStatus.DroppedOff, true)]
    [InlineData(ParcelStatus.LabelGenerated, ParcelStatus.PickedUp, false)]
    [InlineData(ParcelStatus.ReadyForPickup, ParcelStatus.PickedUp, true)]
    [InlineData(ParcelStatus.PickedUp, ParcelStatus.Cancelled, false)]
    [InlineData(ParcelStatus.DroppedOff, ParcelStatus.Cancelled, false)]
    [InlineData(ParcelStatus.ReadyForPickup, ParcelStatus.PickupExpired, true)]
    [InlineData(ParcelStatus.PickupExpired, ParcelStatus.ReturnToSenderInitiated, true)]
    [InlineData(ParcelStatus.OutForDelivery, ParcelStatus.Damaged, true)]
    public void State_machine_allows_only_valid_transitions(ParcelStatus from, ParcelStatus to, bool allowed) =>
        Assert.Equal(allowed, ParcelStates.For(from).CanMoveTo(to));

    [Fact]
    public void Only_unshipped_parcels_can_be_cancelled()
    {
        Assert.True(ParcelStates.For(ParcelStatus.LabelGenerated).CanCancel);
        Assert.False(ParcelStates.For(ParcelStatus.DroppedOff).CanCancel);
        Assert.True(ParcelStates.For(ParcelStatus.ReadyForPickup).CanBePickedUp);
        Assert.False(ParcelStates.For(ParcelStatus.ArrivedAtPickupPoint).CanBePickedUp);
    }
}
