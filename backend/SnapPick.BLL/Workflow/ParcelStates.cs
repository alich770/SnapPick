using SnapPick.Common.Entities;

namespace SnapPick.BLL.Workflow;

// State pattern for the parcel lifecycle (document section 3.5).
// Each status is a state object that knows which statuses may follow it and what is allowed in it.
public abstract class ParcelState
{
    public abstract ParcelStatus Status { get; }
    public abstract IReadOnlySet<ParcelStatus> Next { get; }
    public virtual bool CanCancel => false;
    public virtual bool CanBePickedUp => false;
    // Damaged / lost can be reported while the parcel is inside the network.
    public virtual bool CanReportIncident => false;
    public virtual bool IsFinal => Next.Count == 0;

    public bool CanMoveTo(ParcelStatus next) => Next.Contains(next);

    protected static readonly HashSet<ParcelStatus> Incidents = [ParcelStatus.Damaged, ParcelStatus.Lost];
    protected static IReadOnlySet<ParcelStatus> With(params ParcelStatus[] s) => new HashSet<ParcelStatus>(s);
    protected static IReadOnlySet<ParcelStatus> WithIncidents(params ParcelStatus[] s) => new HashSet<ParcelStatus>(s.Concat(Incidents));
}

public sealed class CreatedState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.Created;
    public override IReadOnlySet<ParcelStatus> Next { get; } = With(ParcelStatus.LabelGenerated, ParcelStatus.Cancelled);
    public override bool CanCancel => true;
}

public sealed class LabelGeneratedState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.LabelGenerated;
    public override IReadOnlySet<ParcelStatus> Next { get; } = With(ParcelStatus.DroppedOff, ParcelStatus.Cancelled);
    public override bool CanCancel => true;
}

public sealed class DroppedOffState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.DroppedOff;
    public override IReadOnlySet<ParcelStatus> Next { get; } = WithIncidents(ParcelStatus.CollectedByDriver);
    public override bool CanReportIncident => true;
}

public sealed class CollectedByDriverState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.CollectedByDriver;
    public override IReadOnlySet<ParcelStatus> Next { get; } = WithIncidents(ParcelStatus.AtSortingHub);
    public override bool CanReportIncident => true;
}

// Between hubs, or on the way back to the sender.
public sealed class InTransitState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.InTransit;
    public override IReadOnlySet<ParcelStatus> Next { get; } = WithIncidents(ParcelStatus.AtSortingHub, ParcelStatus.ReturnedToSender);
    public override bool CanReportIncident => true;
}

public sealed class AtSortingHubState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.AtSortingHub;
    public override IReadOnlySet<ParcelStatus> Next { get; } =
        WithIncidents(ParcelStatus.InTransit, ParcelStatus.OutForDelivery, ParcelStatus.ReturnToSenderInitiated);
    public override bool CanReportIncident => true;
}

public sealed class OutForDeliveryState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.OutForDelivery;
    // Back to the hub when a delivery fails.
    public override IReadOnlySet<ParcelStatus> Next { get; } = WithIncidents(ParcelStatus.ArrivedAtPickupPoint, ParcelStatus.AtSortingHub);
    public override bool CanReportIncident => true;
}

public sealed class ArrivedAtPickupPointState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.ArrivedAtPickupPoint;
    public override IReadOnlySet<ParcelStatus> Next { get; } = WithIncidents(ParcelStatus.ReadyForPickup, ParcelStatus.ReturnToSenderInitiated);
    public override bool CanReportIncident => true;
}

public sealed class ReadyForPickupState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.ReadyForPickup;
    public override IReadOnlySet<ParcelStatus> Next { get; } = WithIncidents(ParcelStatus.PickedUp, ParcelStatus.PickupExpired);
    public override bool CanBePickedUp => true;
    public override bool CanReportIncident => true;
}

public sealed class PickedUpState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.PickedUp;
    public override IReadOnlySet<ParcelStatus> Next { get; } = With();
}

public sealed class PickupExpiredState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.PickupExpired;
    public override IReadOnlySet<ParcelStatus> Next { get; } = With(ParcelStatus.ReturnToSenderInitiated);
}

public sealed class ReturnToSenderInitiatedState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.ReturnToSenderInitiated;
    public override IReadOnlySet<ParcelStatus> Next { get; } = WithIncidents(ParcelStatus.InTransit);
    public override bool CanReportIncident => true;
}

public sealed class ReturnedToSenderState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.ReturnedToSender;
    public override IReadOnlySet<ParcelStatus> Next { get; } = With();
}

public sealed class CancelledState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.Cancelled;
    public override IReadOnlySet<ParcelStatus> Next { get; } = With();
}

// Incident states: an operations manager resolves them (resume, return to sender, or close as lost).
public sealed class DamagedState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.Damaged;
    public override IReadOnlySet<ParcelStatus> Next { get; } = With(ParcelStatus.ReturnToSenderInitiated, ParcelStatus.Lost);
}

public sealed class LostState : ParcelState
{
    public override ParcelStatus Status => ParcelStatus.Lost;
    public override IReadOnlySet<ParcelStatus> Next { get; } = With();
}

public static class ParcelStates
{
    private static readonly Dictionary<ParcelStatus, ParcelState> All = new ParcelState[]
    {
        new CreatedState(), new LabelGeneratedState(), new DroppedOffState(), new CollectedByDriverState(),
        new InTransitState(), new AtSortingHubState(), new OutForDeliveryState(), new ArrivedAtPickupPointState(),
        new ReadyForPickupState(), new PickedUpState(), new PickupExpiredState(), new ReturnToSenderInitiatedState(),
        new ReturnedToSenderState(), new CancelledState(), new DamagedState(), new LostState(),
    }.ToDictionary(s => s.Status);

    public static ParcelState For(ParcelStatus status) => All[status];
}
