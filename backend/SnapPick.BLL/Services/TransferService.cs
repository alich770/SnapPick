using Microsoft.EntityFrameworkCore;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;
using SnapPick.Common.Exceptions;
using SnapPick.DAL;

namespace SnapPick.BLL.Services;

// Driver collection and transfer workflow (section 3.9). Tracks driver, from/to, collected/delivered time, notes, condition.
public class TransferService(AppDbContext db, ParcelService parcels, CapacityService capacity, ExceptionService exceptions,
    NotificationService notify)
{
    public static readonly TransferTaskStatus[] Open = [TransferTaskStatus.Scheduled, TransferTaskStatus.InProgress];

    // Which parcel statuses each task type can start from.
    private static readonly Dictionary<TaskType, ParcelStatus[]> StartsFrom = new()
    {
        [TaskType.Collection] = [ParcelStatus.DroppedOff],
        [TaskType.HubTransfer] = [ParcelStatus.AtSortingHub],
        [TaskType.Delivery] = [ParcelStatus.AtSortingHub],
        [TaskType.Return] = [ParcelStatus.ReturnToSenderInitiated],
    };

    public static TaskType? SuggestedTask(ParcelStatus status) => status switch
    {
        ParcelStatus.DroppedOff => TaskType.Collection,
        ParcelStatus.AtSortingHub => TaskType.Delivery,
        ParcelStatus.ReturnToSenderInitiated => TaskType.Return,
        _ => null,
    };

    public async Task<Transfer> Create(int sortingCenterId, CreateTransferRequest req, bool anyHubDriver)
    {
        var parcel = await db.Parcels.FindAsync(req.ParcelId) ?? throw new BusinessException("Parcel not found.", 404);
        var driver = await db.Drivers.FirstOrDefaultAsync(d => d.DriverId == req.DriverId && d.IsApproved)
            ?? throw new BusinessException("Choose an approved driver.");
        if (!anyHubDriver && driver.SortingCenterId != sortingCenterId)
            throw new BusinessException("Choose one of your own drivers.");
        if (await db.Transfers.AnyAsync(t => t.ParcelId == parcel.ParcelId && Open.Contains(t.TaskStatus)))
            throw new BusinessException("This parcel already has an open task.");
        if (!StartsFrom[req.TaskType].Contains(parcel.Status))
            throw new BusinessException($"A {req.TaskType} task can't be created for a parcel that is {ParcelService.Label(parcel.Status)}.");
        if (req.TaskType == TaskType.HubTransfer)
        {
            if (req.ToSortingCenterId is not int to || to == driver.SortingCenterId || !await db.SortingCenters.AnyAsync(s => s.SortingCenterId == to && s.IsApproved))
                throw new BusinessException("Choose a different destination hub for a hub transfer.");
        }
        if (req.TaskType == TaskType.Delivery)
        {
            // A full pickup point can't take more parcels: count what's on its shelf plus deliveries already heading there.
            var point = await db.Agents.FindAsync(parcel.PickupAgentId) ?? throw new BusinessException("Pickup point not found.", 404);
            var incoming = await db.Transfers.CountAsync(t => t.TaskType == TaskType.Delivery && Open.Contains(t.TaskStatus)
                                                              && t.Parcel!.PickupAgentId == point.AgentId);
            if (point.CurrentLoad + incoming >= point.MaxCapacity)
                throw new BusinessException($"{point.PointName} is full ({point.CurrentLoad} on the shelf, {incoming} on the way, room for {point.MaxCapacity}). " +
                                            "Keep the parcel at the hub until parcels are collected there.");
        }

        var transfer = new Transfer
        {
            ParcelId = parcel.ParcelId, SortingCenterId = driver.SortingCenterId, DriverId = driver.DriverId, TaskType = req.TaskType,
            ToSortingCenterId = req.TaskType == TaskType.HubTransfer ? req.ToSortingCenterId : null,
            TaskStatus = TransferTaskStatus.Scheduled, ScheduledAt = req.ScheduledAt ?? DateTime.UtcNow
        };
        db.Transfers.Add(transfer);
        await db.SaveChangesAsync();
        return transfer;
    }

    public async Task Start(int transferId, int driverId)
    {
        var (t, parcel) = await DriverTask(transferId, driverId, TransferTaskStatus.Scheduled);
        switch (t.TaskType)
        {
            case TaskType.Collection:
                await capacity.Leave(parcel);
                parcels.Transition(parcel, ParcelStatus.CollectedByDriver, $"Collected from {parcel.DropoffAgent!.PointName} by {t.Driver!.FullName}",
                    $"With driver {t.Driver.FullName}, heading to {t.SortingCenter!.CenterName}");
                break;
            case TaskType.HubTransfer:
                parcels.Transition(parcel, ParcelStatus.InTransit, $"Left {t.SortingCenter!.CenterName} for {t.ToSortingCenter!.CenterName}",
                    $"In transit to {t.ToSortingCenter.CenterName}");
                break;
            case TaskType.Delivery:
                parcels.Transition(parcel, ParcelStatus.OutForDelivery, $"Out for delivery to {parcel.PickupAgent!.PointName}",
                    $"With driver {t.Driver!.FullName}, heading to {parcel.PickupAgent.PointName}");
                break;
            case TaskType.Return:
                await capacity.Leave(parcel);
                parcels.Transition(parcel, ParcelStatus.InTransit, "On its way back to the sender",
                    $"With driver {t.Driver!.FullName}, returning to {parcel.DropoffAgent!.PointName}");
                break;
        }
        t.TaskStatus = TransferTaskStatus.InProgress;
        t.PickedUpAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task Complete(int transferId, int driverId, CompleteTransferRequest req)
    {
        var (t, parcel) = await DriverTask(transferId, driverId, TransferTaskStatus.InProgress);
        t.Condition = req.Condition;
        t.Notes = req.Notes.Trim();
        t.DeliveredAt = DateTime.UtcNow;

        if (req.Condition == ParcelCondition.Damaged)
        {
            // A damaged parcel stops here and goes to the operations team.
            t.TaskStatus = TransferTaskStatus.Failed;
            await exceptions.Report(parcel, ExceptionType.Damaged, string.IsNullOrWhiteSpace(t.Notes) ? $"Damaged during {t.TaskType.ToString().ToLowerInvariant()}" : t.Notes);
            await db.SaveChangesAsync();
            return;
        }

        switch (t.TaskType)
        {
            case TaskType.Collection:
                parcels.Transition(parcel, ParcelStatus.AtSortingHub, $"Arrived at {t.SortingCenter!.CenterName}", $"At {t.SortingCenter.CenterName}");
                break;
            case TaskType.HubTransfer:
                parcels.Transition(parcel, ParcelStatus.AtSortingHub, $"Arrived at {t.ToSortingCenter!.CenterName}", $"At {t.ToSortingCenter.CenterName}");
                break;
            case TaskType.Delivery:
                await capacity.Arrive(parcel, parcel.PickupAgentId);
                parcels.Transition(parcel, ParcelStatus.ArrivedAtPickupPoint, $"Delivered to {parcel.PickupAgent!.PointName} by {t.Driver!.FullName}",
                    $"At {parcel.PickupAgent.PointName}, being shelved");
                db.ProofOfDelivery.Add(new ProofOfDelivery
                {
                    ParcelId = parcel.ParcelId, DriverId = t.DriverId, AgentId = parcel.PickupAgentId, ProofType = ProofType.QrScan,
                    ProofUrl = $"delivered-by-driver:{t.DriverId}", Notes = t.Notes, ConfirmedAt = DateTime.UtcNow
                });
                notify.Notify(parcel, NotificationEvent.ArrivedAtPickupPoint);
                break;
            case TaskType.Return:
                parcels.Transition(parcel, ParcelStatus.ReturnedToSender, $"Returned to {parcel.DropoffAgent!.PointName} for the sender",
                    $"Back at {parcel.DropoffAgent.PointName}");
                var ret = await db.ReturnRequests.Where(r => r.ParcelId == parcel.ParcelId && r.ReturnStatus != ReturnStatus.Returned)
                    .OrderByDescending(r => r.ReturnId).FirstOrDefaultAsync();
                if (ret is not null) { ret.ReturnStatus = ReturnStatus.Returned; ret.ReturnedAt = DateTime.UtcNow; }
                notify.Notify(parcel, NotificationEvent.ReturnedToSender);
                break;
        }
        t.TaskStatus = TransferTaskStatus.Completed;
        await db.SaveChangesAsync();
    }

    /// <summary>Failed movement (e.g. shop closed): a failed delivery goes back to the hub; the reason is kept.</summary>
    public async Task Fail(int transferId, int driverId, string reason)
    {
        var (t, parcel) = await DriverTask(transferId, driverId, TransferTaskStatus.InProgress);
        t.Notes = reason.Trim();
        t.TaskStatus = TransferTaskStatus.Failed;
        switch (t.TaskType)
        {
            case TaskType.Delivery:
                parcels.Transition(parcel, ParcelStatus.AtSortingHub, $"Delivery failed: {t.Notes}", $"Back at {t.SortingCenter!.CenterName}");
                await exceptions.Report(parcel, ExceptionType.DriverDelay, $"Delivery to {parcel.PickupAgent!.PointName} failed: {t.Notes}", changeStatus: false);
                break;
            default:
                db.ParcelStatusHistory.Add(new ParcelStatusHistory { ParcelId = parcel.ParcelId, Status = parcel.Status, LocationNote = $"{t.TaskType} failed: {t.Notes}" });
                await exceptions.Report(parcel, ExceptionType.DriverDelay, $"{t.TaskType} failed: {t.Notes}", changeStatus: false);
                break;
        }
        await db.SaveChangesAsync();
    }

    private async Task<(Transfer, Parcel)> DriverTask(int id, int driverId, TransferTaskStatus expected)
    {
        var t = await db.Transfers.Include(x => x.SortingCenter).Include(x => x.ToSortingCenter).Include(x => x.Driver)
            .FirstOrDefaultAsync(x => x.TransferId == id) ?? throw new BusinessException("Task not found.", 404);
        if (t.DriverId != driverId) throw new BusinessException("This task belongs to another driver.", 403);
        if (t.TaskStatus != expected) throw new BusinessException($"This task is already {t.TaskStatus}.");
        var parcel = await parcels.WithDetails().FirstAsync(p => p.ParcelId == t.ParcelId);
        return (t, parcel);
    }

    public async Task<List<TransferDto>> Load(System.Linq.Expressions.Expression<Func<Transfer, bool>> filter)
    {
        var rows = await db.Transfers
            .Include(t => t.Driver).Include(t => t.SortingCenter).Include(t => t.ToSortingCenter)
            .Include(t => t.Parcel!).ThenInclude(p => p.DropoffAgent)
            .Include(t => t.Parcel!).ThenInclude(p => p.PickupAgent)
            .Where(filter).OrderBy(t => t.ScheduledAt).ToListAsync();

        return rows.Select(t =>
        {
            var p = t.Parcel!;
            var hub = t.SortingCenter!.CenterName;
            var (from, to) = t.TaskType switch
            {
                TaskType.Collection => (Point(p.DropoffAgent!), hub),
                TaskType.HubTransfer => (hub, t.ToSortingCenter?.CenterName ?? "Destination hub"),
                TaskType.Delivery => (hub, Point(p.PickupAgent!)),
                _ => (p.HeldAtAgentId == p.PickupAgentId ? Point(p.PickupAgent!) : hub, Point(p.DropoffAgent!)),
            };
            return new TransferDto(t.TransferId, p.ParcelId, p.TrackingNumber, t.TaskType.ToString(), t.TaskStatus.ToString(),
                t.Driver!.FullName, from, to, t.ScheduledAt, t.PickedUpAt, t.DeliveredAt, t.Condition.ToString(), t.Notes);
        }).ToList();

        static string Point(Agent a) => $"{a.PointName}, {a.Address}";
    }
}
