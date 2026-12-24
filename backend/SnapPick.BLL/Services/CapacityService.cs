using SnapPick.Common.Entities;
using SnapPick.Common.Exceptions;
using SnapPick.DAL;

namespace SnapPick.BLL.Services;

// Pickup-point capacity rules (sections 3.3 and 3.8): load goes up when a parcel arrives at a point
// and down when it leaves or is collected. A full point can't accept new parcels.
// Changes are audited through the agents table.
public class CapacityService(AppDbContext db)
{
    public static bool IsFull(Agent point) => point.CurrentLoad >= point.MaxCapacity;

    /// <summary>Checks a point can be chosen for a new shipment.</summary>
    public static void EnsureSelectable(Agent point, string role)
    {
        if (!point.IsApproved || !point.IsActive)
            throw new BusinessException($"{point.PointName} isn't accepting parcels right now. Choose another {role}.");
        if (IsFull(point))
            throw new BusinessException($"{point.PointName} is full right now. Choose another {role}.");
    }

    /// <summary>The parcel physically arrives at a point.</summary>
    public async Task Arrive(Parcel parcel, int agentId)
    {
        var point = await db.Agents.FindAsync(agentId) ?? throw new BusinessException("Pickup point not found.", 404);
        if (IsFull(point))
            throw new BusinessException($"{point.PointName} is full ({point.CurrentLoad}/{point.MaxCapacity}). It can't accept this parcel.");
        point.CurrentLoad++;
        parcel.HeldAtAgentId = agentId;
    }

    /// <summary>The parcel leaves the point holding it (collected by a driver or by the recipient).</summary>
    public async Task Leave(Parcel parcel)
    {
        if (parcel.HeldAtAgentId is not int agentId) return;
        var point = await db.Agents.FindAsync(agentId);
        if (point is not null && point.CurrentLoad > 0) point.CurrentLoad--;
        parcel.HeldAtAgentId = null;
    }
}
