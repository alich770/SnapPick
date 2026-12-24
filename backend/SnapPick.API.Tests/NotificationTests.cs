using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SnapPick.BLL.Notifications;
using SnapPick.DAL;

namespace SnapPick.API.Tests;

// Notification channels (strategy pattern), email delivery, and history for recipients who sign up later.
[Collection(ApiCollection.Name)]
public class NotificationTests(ApiFactory api)
{
    private static string NewEmail() => $"guest-{Guid.NewGuid():N}"[..20] + "@example.com";

    private async Task<JsonElement> Book(HttpClient client, string recipientEmail)
    {
        var points = await api.CreateClient().GetJson("/api/pickup-points");
        int Point(string name) => points.EnumerateArray().First(p => p.GetProperty("pointName").GetString() == name).GetProperty("agentId").GetInt32();
        var sizes = await api.CreateClient().GetJson("/api/parcel-sizes");
        return await client.PostJson("/api/parcels", new
        {
            recipientName = "Nour Saleh", recipientPhone = "+961 70 123 456", recipientEmail,
            dropoffAgentId = Point("Hamra shop #12"), pickupAgentId = Point("Achrafieh relay #9"),
            parcelSizeId = sizes[0].GetProperty("parcelSizeId").GetInt32(), serviceTypeId = await api.ServiceId("STD"), weightKg = 1m,
            declaredValue = (decimal?)null, insured = false, paymentMethod = "Card"
        });
    }

    private T Db<T>(Func<AppDbContext, T> query)
    {
        using var scope = api.Services.CreateScope();
        return query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    [Fact]
    public async Task Recipient_without_an_account_is_emailed_and_gets_the_pickup_code_by_email()
    {
        var client = await api.LoginAs("Client", "client@snappick.test");
        var agent = await api.LoginAs("Agent", "agent@snappick.test");
        var pickupAgent = await api.LoginAs("Agent", "achrafieh@snappick.test");
        var hub = await api.LoginAs("SortingCenter", "hub@snappick.test");
        var driver = await api.LoginAs("Driver", "driver@snappick.test");
        var email = NewEmail();

        var parcel = await Book(client, email);
        var id = parcel.GetProperty("parcel").GetProperty("parcelId").GetInt32();
        var tracking = parcel.GetProperty("parcel").GetProperty("trackingNumber").GetString()!;

        // Booking: both people get an email; only the sender (who has an account) gets an in-app notification.
        var booked = Db(db => db.EmailMessages.Where(m => m.ParcelId == id).ToList());
        Assert.Contains(booked, m => m.ToAddress == "client@snappick.test" && m.EventName == "ShipmentCreated");
        Assert.Contains(booked, m => m.ToAddress == email && m.EventName == "ShipmentCreated" && m.HtmlBody.Contains($"/track/{tracking}"));
        Assert.Equal(1, Db(db => db.Notifications.Count(n => n.ParcelId == id)));

        // Move it to the shelf at the pickup point.
        await agent.PostJson("/api/agent/receive-dropoff", new { code = tracking });
        foreach (var task in new[] { "Collection", "Delivery" })
        {
            var t = await hub.PostJson("/api/transfers", new { parcelId = id, driverId = 1, taskType = task });
            await driver.PostJson($"/api/transfers/{t.GetProperty("transferId").GetInt32()}/start");
            await driver.PostJson($"/api/transfers/{t.GetProperty("transferId").GetInt32()}/complete", new { condition = "Good", notes = "" });
        }
        await pickupAgent.PostJson("/api/agent/receive-from-driver", new { code = tracking });

        // The "ready" email carries the real pickup code, and the outbox delivers it.
        var pin = Db(db => db.ParcelCodes.Single(c => c.ParcelId == id).PickupPin);
        await api.DrainOutbox();
        var ready = api.Emails.Sent.Single(m => m.ToAddress == email && m.EventName == "ReadyForPickup");
        Assert.Contains(pin, ready.HtmlBody);
        Assert.Contains(pin, ready.TextBody);
        Assert.Equal("Sent", Db(db => db.EmailMessages.Single(m => m.ParcelId == id && m.ToAddress == email && m.EventName == "ReadyForPickup").Status.ToString()));
        // The sender is told it's ready, but never sees the code.
        Assert.DoesNotContain(pin, api.Emails.Sent.Single(m => m.ParcelId == id && m.ToAddress == "client@snappick.test" && m.EventName == "ReadyForPickup").HtmlBody);
    }

    [Fact]
    public async Task Recipient_who_signs_up_later_gets_the_history_of_parcels_sent_to_them()
    {
        var sender = await api.LoginAs("Client", "client@snappick.test");
        var email = NewEmail();
        var first = await Book(sender, email);
        var second = await Book(sender, email);

        var res = await api.CreateClient().PostAsJsonAsync("/api/auth/signup/client",
            new { fullName = "Nour Saleh", email, phone = "+961 70 123 456", password = ApiFactory.Password });
        var signup = await res.Json();
        Assert.Contains("2 parcels", signup.GetProperty("message").GetString());

        var me = await api.LoginAs("Client", email);
        var received = await me.GetJson("/api/parcels/mine?direction=received");
        var ids = received.EnumerateArray().Select(p => p.GetProperty("parcelId").GetInt32()).ToList();
        Assert.Contains(first.GetProperty("parcel").GetProperty("parcelId").GetInt32(), ids);
        Assert.Contains(second.GetProperty("parcel").GetProperty("parcelId").GetInt32(), ids);

        // Full detail and history are available to them now, and they got a welcome message mentioning the parcels.
        var detail = await me.GetJson($"/api/parcels/{first.GetProperty("parcel").GetProperty("parcelId").GetInt32()}");
        Assert.NotEmpty(detail.GetProperty("history").EnumerateArray());
        var notes = await me.GetJson("/api/notifications");
        Assert.Contains(notes.EnumerateArray(), n => n.GetProperty("message").GetString()!.Contains("We found 2 parcels"));
    }

    [Fact]
    public void Each_channel_strategy_decides_who_it_can_reach()
    {
        var on = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Enabled"] = "true" }).Build();
        var off = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Enabled"] = "false" }).Build();
        var member = new NotificationRecipient("Lea", "lea@example.com", 7);
        var guest = new NotificationRecipient("Nour", "nour@example.com", null);
        var noEmail = new NotificationRecipient("Sami", "not-an-email", 9);

        INotificationChannel inApp = new InAppNotificationChannel(null!);
        INotificationChannel email = new EmailNotificationChannel(null!, null!, on);
        INotificationChannel emailOff = new EmailNotificationChannel(null!, null!, off);

        Assert.True(inApp.CanDeliver(member));
        Assert.False(inApp.CanDeliver(guest));
        Assert.True(email.CanDeliver(guest));
        Assert.False(email.CanDeliver(noEmail));
        Assert.False(emailOff.CanDeliver(member));
    }
}
