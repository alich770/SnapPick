using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;
using SnapPick.Common.Exceptions;
using SnapPick.DAL;

namespace SnapPick.BLL.Services;

// Reports and dashboards (section 3.14). Every report returns the same table shape so the UI can show and export any of them.
public class ReportService(AppDbContext db)
{
    public static readonly ReportInfoDto[] Catalog =
    [
        new("parcels-by-status", "Parcels by status", "How many parcels are in each step of the workflow."),
        new("daily-shipments", "Daily shipments", "Shipments booked, collected, and revenue per day."),
        new("revenue-by-service", "Revenue by service type", "Paid revenue and volume for each service type."),
        new("capacity", "Pickup point capacity", "Current load against maximum capacity for every point."),
        new("point-performance", "Pickup point performance", "Drop-offs, arrivals, collections, and expiries per point."),
        new("driver-activity", "Driver activity", "Movements completed and failed per driver."),
        new("expired", "Expired parcels", "Parcels that weren't collected before their deadline."),
        new("returned", "Returned parcels", "Return-to-sender requests and their progress."),
        new("damaged-lost", "Damaged and lost parcels", "Damage and loss reports and how they were resolved."),
        new("customer-history", "Customer shipment history", "Shipments and spending per customer."),
        new("financial", "Financial report", "Paid revenue, refunds, and cash still to collect, per month."),
    ];

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static string Money(decimal v) => v.ToString("0.00", Inv);
    private static string Date(DateTime? d) => d?.ToString("yyyy-MM-dd HH:mm", Inv) ?? "";

    public async Task<ReportDto> Run(string key, DateTime? from, DateTime? to)
    {
        var info = Catalog.FirstOrDefault(c => c.Key == key) ?? throw new BusinessException("Unknown report.", 404);
        var start = from?.ToUniversalTime() ?? DateTime.UtcNow.AddDays(-30);
        var end = to?.ToUniversalTime() ?? DateTime.UtcNow.AddDays(1);
        var (cols, rows, totals) = key switch
        {
            "parcels-by-status" => await ParcelsByStatus(),
            "daily-shipments" => await DailyShipments(start, end),
            "revenue-by-service" => await RevenueByService(start, end),
            "capacity" => await Capacity(),
            "point-performance" => await PointPerformance(start, end),
            "driver-activity" => await DriverActivity(start, end),
            "expired" => await Expired(start, end),
            "returned" => await Returned(start, end),
            "damaged-lost" => await DamagedLost(start, end),
            "customer-history" => await CustomerHistory(),
            _ => await Financial(),
        };
        return new ReportDto(info.Key, info.Title, info.Description, cols, rows, totals);
    }

    private async Task<(List<string>, List<List<string>>, List<MetricDto>)> ParcelsByStatus()
    {
        var data = await db.Parcels.GroupBy(p => p.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        var total = data.Sum(d => d.Count);
        return (["Status", "Parcels", "Share"],
            data.OrderByDescending(d => d.Count).Select(d => new List<string> { ParcelService.Label(d.Key), d.Count.ToString(), total == 0 ? "0%" : $"{d.Count * 100 / total}%" }).ToList(),
            [new("Total parcels", total.ToString())]);
    }

    private async Task<(List<string>, List<List<string>>, List<MetricDto>)> DailyShipments(DateTime start, DateTime end)
    {
        var parcels = await db.Parcels.Where(p => p.CreatedAt >= start && p.CreatedAt < end).Select(p => new { p.CreatedAt, p.Price, p.Status }).ToListAsync();
        var collected = await db.ParcelStatusHistory.Where(h => h.Status == ParcelStatus.PickedUp && h.CreatedAt >= start && h.CreatedAt < end).Select(h => h.CreatedAt).ToListAsync();
        var days = parcels.Select(p => p.CreatedAt.Date).Concat(collected.Select(c => c.Date)).Distinct().OrderByDescending(d => d);
        var rows = days.Select(d => new List<string>
        {
            d.ToString("yyyy-MM-dd", Inv),
            parcels.Count(p => p.CreatedAt.Date == d).ToString(),
            collected.Count(c => c.Date == d).ToString(),
            Money(parcels.Where(p => p.CreatedAt.Date == d && p.Status != ParcelStatus.Cancelled).Sum(p => p.Price)),
        }).ToList();
        return (["Day", "Booked", "Collected by recipients", "Booked value ($)"], rows,
            [new("Booked", parcels.Count.ToString()), new("Collected", collected.Count.ToString())]);
    }

    private async Task<(List<string>, List<List<string>>, List<MetricDto>)> RevenueByService(DateTime start, DateTime end)
    {
        var data = await (from pay in db.Payments
                          join p in db.Parcels on pay.ParcelId equals p.ParcelId
                          where pay.PaymentStatus == PaymentStatus.Paid && pay.CreatedAt >= start && pay.CreatedAt < end
                          group pay by p.Service!.DisplayName into g
                          select new { g.Key, Count = g.Count(), Revenue = g.Sum(x => x.Amount) }).ToListAsync();
        return (["Service type", "Paid parcels", "Revenue ($)", "Average ($)"],
            data.OrderByDescending(d => d.Revenue).Select(d => new List<string> { d.Key, d.Count.ToString(), Money(d.Revenue), Money(d.Revenue / Math.Max(1, d.Count)) }).ToList(),
            [new("Revenue", "$" + Money(data.Sum(d => d.Revenue)))]);
    }

    private async Task<(List<string>, List<List<string>>, List<MetricDto>)> Capacity()
    {
        var points = await db.Agents.Where(a => a.IsApproved).OrderByDescending(a => (double)a.CurrentLoad / a.MaxCapacity).ToListAsync();
        return (["Pickup point", "Type", "City", "Load", "Capacity", "Used", "Status"],
            points.Select(a => new List<string> { a.PointName, a.PointType.ToString(), a.City, a.CurrentLoad.ToString(), a.MaxCapacity.ToString(),
                $"{a.CurrentLoad * 100 / Math.Max(1, a.MaxCapacity)}%", !a.IsActive ? "Inactive" : a.CurrentLoad >= a.MaxCapacity ? "Full" : "Active" }).ToList(),
            [new("Points", points.Count.ToString()), new("Full", points.Count(a => a.CurrentLoad >= a.MaxCapacity).ToString())]);
    }

    private async Task<(List<string>, List<List<string>>, List<MetricDto>)> PointPerformance(DateTime start, DateTime end)
    {
        var points = await db.Agents.Where(a => a.IsApproved).OrderBy(a => a.PointName).ToListAsync();
        var hist = await (from h in db.ParcelStatusHistory
                          join p in db.Parcels on h.ParcelId equals p.ParcelId
                          where h.CreatedAt >= start && h.CreatedAt < end
                                && (h.Status == ParcelStatus.DroppedOff || h.Status == ParcelStatus.ArrivedAtPickupPoint || h.Status == ParcelStatus.PickedUp || h.Status == ParcelStatus.PickupExpired)
                          select new { h.Status, p.DropoffAgentId, p.PickupAgentId }).ToListAsync();
        return (["Pickup point", "Drop-offs received", "Arrivals", "Collected", "Expired", "Collection rate"],
            points.Select(a =>
            {
                var collected = hist.Count(h => h.Status == ParcelStatus.PickedUp && h.PickupAgentId == a.AgentId);
                var expired = hist.Count(h => h.Status == ParcelStatus.PickupExpired && h.PickupAgentId == a.AgentId);
                return new List<string> { a.PointName, hist.Count(h => h.Status == ParcelStatus.DroppedOff && h.DropoffAgentId == a.AgentId).ToString(),
                    hist.Count(h => h.Status == ParcelStatus.ArrivedAtPickupPoint && h.PickupAgentId == a.AgentId).ToString(),
                    collected.ToString(), expired.ToString(), collected + expired == 0 ? "—" : $"{collected * 100 / (collected + expired)}%" };
            }).ToList(), []);
    }

    private async Task<(List<string>, List<List<string>>, List<MetricDto>)> DriverActivity(DateTime start, DateTime end)
    {
        var drivers = await db.Drivers.Include(d => d.SortingCenter).Where(d => d.IsApproved).ToListAsync();
        var tasks = await db.Transfers.Where(t => t.CreatedAt >= start && t.CreatedAt < end).Select(t => new { t.DriverId, t.TaskType, t.TaskStatus, t.Condition }).ToListAsync();
        return (["Driver", "Hub", "Collections", "Hub transfers", "Deliveries", "Returns", "Completed", "Failed", "Damage reports"],
            drivers.Select(d =>
            {
                var mine = tasks.Where(t => t.DriverId == d.DriverId).ToList();
                var done = mine.Where(t => t.TaskStatus == TransferTaskStatus.Completed).ToList();
                return new List<string> { d.FullName, d.SortingCenter?.CenterName ?? "",
                    done.Count(t => t.TaskType == TaskType.Collection).ToString(), done.Count(t => t.TaskType == TaskType.HubTransfer).ToString(),
                    done.Count(t => t.TaskType == TaskType.Delivery).ToString(), done.Count(t => t.TaskType == TaskType.Return).ToString(),
                    done.Count.ToString(), mine.Count(t => t.TaskStatus == TransferTaskStatus.Failed).ToString(),
                    mine.Count(t => t.Condition == ParcelCondition.Damaged).ToString() };
            }).OrderByDescending(r => int.Parse(r[6])).ToList(),
            [new("Movements", tasks.Count.ToString())]);
    }

    private async Task<(List<string>, List<List<string>>, List<MetricDto>)> Expired(DateTime start, DateTime end)
    {
        var rows = await (from h in db.ParcelStatusHistory
                          join p in db.Parcels on h.ParcelId equals p.ParcelId
                          where h.Status == ParcelStatus.PickupExpired && h.CreatedAt >= start && h.CreatedAt < end
                          orderby h.CreatedAt descending
                          select new { p.TrackingNumber, Point = p.PickupAgent!.PointName, p.PickupDeadline, h.CreatedAt, p.RecipientName, Sender = p.Sender!.FullName, p.Status }).ToListAsync();
        return (["Shipment", "Pickup point", "Deadline", "Expired at", "Recipient", "Sender", "Now"],
            rows.Select(r => new List<string> { r.TrackingNumber, r.Point, Date(r.PickupDeadline), Date(r.CreatedAt), r.RecipientName, r.Sender, ParcelService.Label(r.Status) }).ToList(),
            [new("Expired", rows.Count.ToString())]);
    }

    private async Task<(List<string>, List<List<string>>, List<MetricDto>)> Returned(DateTime start, DateTime end)
    {
        var rows = await db.ReturnRequests.Where(r => r.CreatedAt >= start && r.CreatedAt < end).OrderByDescending(r => r.CreatedAt)
            .Select(r => new { r.Parcel!.TrackingNumber, r.Reason, r.ReturnStatus, r.CreatedAt, r.ReturnedAt, Sender = r.Parcel.Sender!.FullName }).ToListAsync();
        return (["Shipment", "Reason", "Status", "Requested", "Returned", "Sender"],
            rows.Select(r => new List<string> { r.TrackingNumber, r.Reason, r.ReturnStatus.ToString(), Date(r.CreatedAt), Date(r.ReturnedAt), r.Sender }).ToList(),
            [new("Returns", rows.Count.ToString()), new("Completed", rows.Count(r => r.ReturnStatus == ReturnStatus.Returned).ToString())]);
    }

    private async Task<(List<string>, List<List<string>>, List<MetricDto>)> DamagedLost(DateTime start, DateTime end)
    {
        var rows = await db.ParcelExceptions.Where(e => (e.ExceptionType == ExceptionType.Damaged || e.ExceptionType == ExceptionType.Lost) && e.CreatedAt >= start && e.CreatedAt < end)
            .OrderByDescending(e => e.CreatedAt)
            .Select(e => new { e.Parcel!.TrackingNumber, e.ExceptionType, e.Description, e.CreatedAt, e.CreatedBy, e.Status, e.Resolution, e.ResolutionNotes }).ToListAsync();
        return (["Shipment", "Type", "Description", "Reported", "Reported by", "Status", "Resolution"],
            rows.Select(r => new List<string> { r.TrackingNumber, r.ExceptionType.ToString(), r.Description, Date(r.CreatedAt), r.CreatedBy ?? "System",
                r.Status.ToString(), r.Resolution is null ? "" : $"{r.Resolution}: {r.ResolutionNotes}" }).ToList(),
            [new("Damaged", rows.Count(r => r.ExceptionType == ExceptionType.Damaged).ToString()), new("Lost", rows.Count(r => r.ExceptionType == ExceptionType.Lost).ToString())]);
    }

    private async Task<(List<string>, List<List<string>>, List<MetricDto>)> CustomerHistory()
    {
        var clients = await db.Clients.OrderBy(c => c.FullName).Select(c => new
        {
            c.FullName, c.Email,
            Sent = db.Parcels.Count(p => p.SenderId == c.ClientId),
            Received = db.Parcels.Count(p => p.RecipientId == c.ClientId),
            Spent = db.Payments.Where(p => p.ClientId == c.ClientId && p.PaymentStatus == PaymentStatus.Paid).Sum(p => (decimal?)p.Amount) ?? 0,
            Last = db.Parcels.Where(p => p.SenderId == c.ClientId).Max(p => (DateTime?)p.CreatedAt),
        }).ToListAsync();
        return (["Customer", "Email", "Sent", "Received", "Spent ($)", "Last shipment"],
            clients.Select(c => new List<string> { c.FullName, c.Email, c.Sent.ToString(), c.Received.ToString(), Money(c.Spent), Date(c.Last) }).ToList(),
            [new("Customers", clients.Count.ToString())]);
    }

    private async Task<(List<string>, List<List<string>>, List<MetricDto>)> Financial()
    {
        var pays = await db.Payments.Select(p => new { p.CreatedAt, p.Amount, p.PaymentStatus }).ToListAsync();
        var months = pays.GroupBy(p => p.CreatedAt.ToString("yyyy-MM", Inv)).OrderByDescending(g => g.Key);
        var rows = months.Select(g =>
        {
            var paid = g.Where(p => p.PaymentStatus == PaymentStatus.Paid).Sum(p => p.Amount);
            var refunded = g.Where(p => p.PaymentStatus == PaymentStatus.Refunded).Sum(p => p.Amount);
            var pending = g.Where(p => p.PaymentStatus == PaymentStatus.Pending).Sum(p => p.Amount);
            return new List<string> { g.Key, g.Count(p => p.PaymentStatus == PaymentStatus.Paid).ToString(), Money(paid), Money(refunded), Money(pending), Money(paid - refunded) };
        }).ToList();
        var totalPaid = pays.Where(p => p.PaymentStatus == PaymentStatus.Paid).Sum(p => p.Amount);
        return (["Month", "Paid parcels", "Revenue ($)", "Refunded ($)", "Cash to collect ($)", "Net ($)"], rows,
            [new("Revenue", "$" + Money(totalPaid)), new("Cash to collect", "$" + Money(pays.Where(p => p.PaymentStatus == PaymentStatus.Pending).Sum(p => p.Amount)))]);
    }
}
