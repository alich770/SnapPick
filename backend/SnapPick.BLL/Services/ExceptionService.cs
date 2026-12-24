using Microsoft.EntityFrameworkCore;
using SnapPick.BLL.Workflow;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;
using SnapPick.Common.Exceptions;
using SnapPick.Common.Interfaces;
using SnapPick.DAL;

namespace SnapPick.BLL.Services;

// Exception management (section 3.13): drivers, agents, and managers report problems;
// operations managers review and resolve them.
public class ExceptionService(AppDbContext db, ParcelService parcels, NotificationService notify, ICurrentUser user)
{
    /// <summary>Records an exception. Damaged and lost reports also change the parcel status.</summary>
    public Task<ParcelException> Report(Parcel parcel, ExceptionType type, string description, bool changeStatus = true)
    {
        var ex = new ParcelException
        {
            ParcelId = parcel.ParcelId, ExceptionType = type, Description = description.Trim(),
            Status = ExceptionStatus.Open, PreviousStatus = parcel.Status
        };
        db.ParcelExceptions.Add(ex);

        if (changeStatus && type is ExceptionType.Damaged or ExceptionType.Lost)
        {
            if (!ParcelStates.For(parcel.Status).CanReportIncident)
                throw new BusinessException($"A parcel that is {ParcelService.Label(parcel.Status)} can't be reported {type.ToString().ToLowerInvariant()}.");
            var next = type == ExceptionType.Damaged ? ParcelStatus.Damaged : ParcelStatus.Lost;
            parcels.Transition(parcel, next, $"Reported {type.ToString().ToLowerInvariant()}: {ex.Description}");
            notify.Notify(parcel, type == ExceptionType.Damaged ? NotificationEvent.Damaged : NotificationEvent.Lost, ex.Description);
        }
        return Task.FromResult(ex);
    }

    public async Task<ParcelException> Resolve(int exceptionId, ResolveExceptionRequest req)
    {
        var ex = await db.ParcelExceptions.FindAsync(exceptionId) ?? throw new BusinessException("Exception not found.", 404);
        if (ex.Status == ExceptionStatus.Resolved) throw new BusinessException("This exception is already resolved.");
        var parcel = await parcels.WithDetails().FirstAsync(p => p.ParcelId == ex.ParcelId);

        switch (req.Resolution)
        {
            case ExceptionResolution.Resumed:
                // Put an incident parcel back where it was (e.g. damage was cosmetic, lost parcel was found).
                if (parcel.Status is ParcelStatus.Damaged or ParcelStatus.Lost)
                {
                    if (ex.PreviousStatus is not ParcelStatus previous) throw new BusinessException("The previous status isn't known; return it to the sender instead.");
                    parcels.Restore(parcel, previous, $"Resumed after review: {req.Notes}");
                }
                break;
            case ExceptionResolution.ReturnToSender:
                if (parcel.Status is ParcelStatus.PickedUp or ParcelStatus.ReturnedToSender or ParcelStatus.Cancelled or ParcelStatus.ReturnToSenderInitiated)
                    throw new BusinessException("This parcel can't be returned from its current status.");
                if (parcel.Status is ParcelStatus.Lost) throw new BusinessException("A lost parcel can't be returned. Resume it if it was found.");
                // Some states need a hop through an allowed transition first.
                if (parcel.Status == ParcelStatus.ReadyForPickup) parcels.Transition(parcel, ParcelStatus.PickupExpired, "Removed from the shelf for return");
                if (!ParcelStates.For(parcel.Status).CanMoveTo(ParcelStatus.ReturnToSenderInitiated))
                    parcels.Restore(parcel, ParcelStatus.AtSortingHub, "Moved to the hub for return");
                parcels.StartReturn(parcel, req.Notes);
                break;
            case ExceptionResolution.ClosedAsLost:
                if (parcel.Status != ParcelStatus.Lost) parcels.Restore(parcel, ParcelStatus.Lost, $"Closed as lost: {req.Notes}");
                var payment = await db.Payments.FirstOrDefaultAsync(p => p.ParcelId == parcel.ParcelId && p.PaymentStatus == PaymentStatus.Paid);
                if (payment is not null) payment.PaymentStatus = PaymentStatus.Refunded;
                break;
        }

        ex.Status = ExceptionStatus.Resolved;
        ex.Resolution = req.Resolution;
        ex.ResolutionNotes = req.Notes.Trim();
        ex.ResolvedAt = DateTime.UtcNow;
        ex.ResolvedBy = $"{user.Name} ({user.Role})";
        await db.SaveChangesAsync();
        return ex;
    }

    public IQueryable<ExceptionDto> Query(System.Linq.Expressions.Expression<Func<ParcelException, bool>>? filter = null) =>
        from e in db.ParcelExceptions.Where(filter ?? (_ => true))
        join p in db.Parcels on e.ParcelId equals p.ParcelId
        orderby e.Status, e.CreatedAt descending
        select new ExceptionDto(e.ExceptionId, p.ParcelId, p.TrackingNumber, e.ExceptionType.ToString(), e.Description, e.Status.ToString(),
            e.CreatedBy ?? "System", e.CreatedAt, e.Resolution.HasValue ? e.Resolution.ToString() : null, e.ResolvedBy, e.ResolvedAt,
            e.ResolutionNotes, p.Status.ToString());
}
