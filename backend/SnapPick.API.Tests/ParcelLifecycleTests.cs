using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SnapPick.API.Tests;

// End-to-end workflow through the HTTP API, as each role would do it from the website.
[Collection(ApiCollection.Name)]
public class ParcelLifecycleTests(ApiFactory api)
{
    private async Task<int> PointId(string name)
    {
        var points = await api.CreateClient().GetJson("/api/pickup-points");
        return points.EnumerateArray().First(p => p.GetProperty("pointName").GetString() == name).GetProperty("agentId").GetInt32();
    }

    private async Task<int> SizeId(string code)
    {
        var sizes = await api.CreateClient().GetJson("/api/parcel-sizes");
        return sizes.EnumerateArray().First(s => s.GetProperty("code").GetString() == code).GetProperty("parcelSizeId").GetInt32();
    }

    private async Task<JsonElement> Book(HttpClient client, string service = "STD", string recipientEmail = "lea@snappick.test",
        string dropoff = "Hamra shop #12", string pickup = "Achrafieh relay #9") =>
        await client.PostJson("/api/parcels", new
        {
            recipientName = "Lea Khoury", recipientPhone = "+961 71 000 002", recipientEmail,
            dropoffAgentId = await PointId(dropoff), pickupAgentId = await PointId(pickup),
            parcelSizeId = await SizeId("M"), serviceTypeId = await api.ServiceId(service), weightKg = 2.5m,
            declaredValue = 100m, insured = true, paymentMethod = "Card"
        });

    [Fact]
    public async Task Parcel_goes_from_booking_to_pickup_with_qr_scans_drivers_and_pin()
    {
        var client = await api.LoginAs("Client", "client@snappick.test");
        var agent = await api.LoginAs("Agent", "agent@snappick.test");          // Hamra: drop-off point
        var pickupAgent = await api.LoginAs("Agent", "achrafieh@snappick.test"); // Achrafieh: pickup point
        var hub = await api.LoginAs("SortingCenter", "hub@snappick.test");
        var driver = await api.LoginAs("Driver", "driver@snappick.test");
        var recipient = await api.LoginAs("Client", "lea@snappick.test");

        // Book: label generated straight away, QR encodes a tracking link.
        var created = await Book(client);
        var parcelId = created.GetProperty("parcel").GetProperty("parcelId").GetInt32();
        var tracking = created.GetProperty("parcel").GetProperty("trackingNumber").GetString()!;
        var qr = created.GetProperty("qrCode").GetString()!;
        Assert.Equal("LabelGenerated", created.GetProperty("parcel").GetProperty("status").GetString());
        Assert.StartsWith($"https://snappick.test/track/{tracking}?c=SP-", qr);
        Assert.True(created.GetProperty("parcel").GetProperty("price").GetDecimal() > 0);

        // Shipping label PDF.
        var label = await client.GetAsync($"/api/parcels/{parcelId}/label");
        Assert.Equal("application/pdf", label.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(await label.Content.ReadAsByteArrayAsync(), 0, 4));

        // Drop-off: the agent scans the QR link itself.
        var scan = await agent.PostJson("/api/agent/scan", new { code = qr });
        Assert.Equal("ReceiveDropoff", scan.GetProperty("nextAction").GetString());
        await agent.PostJson("/api/agent/receive-dropoff", new { code = qr });

        // Collection by a driver, then to the hub.
        var collection = await hub.PostJson("/api/transfers", new { parcelId, driverId = 1, taskType = "Collection" });
        var collectionId = collection.GetProperty("transferId").GetInt32();
        await driver.PostJson($"/api/transfers/{collectionId}/start");
        Assert.Equal("CollectedByDriver", (await Track(tracking)).GetProperty("status").GetString());
        await driver.PostJson($"/api/transfers/{collectionId}/complete", new { condition = "Good", notes = "" });
        Assert.Equal("AtSortingHub", (await Track(tracking)).GetProperty("status").GetString());

        // Delivery to the pickup point; the agent there shelves it.
        var delivery = await hub.PostJson("/api/transfers", new { parcelId, driverId = 1, taskType = "Delivery" });
        var deliveryId = delivery.GetProperty("transferId").GetInt32();
        await driver.PostJson($"/api/transfers/{deliveryId}/start");
        var moving = await Track(tracking);
        Assert.Equal("OutForDelivery", moving.GetProperty("status").GetString());
        Assert.True(moving.GetProperty("journey").GetProperty("current").GetProperty("moving").GetBoolean());
        await driver.PostJson($"/api/transfers/{deliveryId}/complete", new { condition = "Good", notes = "Left at the counter" });
        Assert.Equal("ArrivedAtPickupPoint", (await Track(tracking)).GetProperty("status").GetString());
        await pickupAgent.PostJson("/api/agent/receive-from-driver", new { code = tracking });

        // The recipient sees the PIN only once it's ready.
        var forRecipient = await recipient.GetJson($"/api/parcels/{parcelId}");
        var pin = forRecipient.GetProperty("pickupPin").GetString()!;
        Assert.Matches("^\\d{6}$", pin);
        Assert.Equal(JsonValueKind.Null, forRecipient.GetProperty("qrCode").ValueKind);

        // Wrong PIN rejected, right PIN accepted.
        var wrong = await pickupAgent.PostAsJsonAsync("/api/agent/confirm-pickup", new { code = tracking, pin = pin == "000000" ? "111111" : "000000", recipientName = "Lea Khoury" });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Contains("Wrong pickup code", await wrong.ErrorTitle());
        await pickupAgent.PostJson("/api/agent/confirm-pickup", new { code = tracking, pin, recipientName = "Lea Khoury" });

        var done = await client.GetJson($"/api/parcels/{parcelId}");
        Assert.Equal("PickedUp", done.GetProperty("parcel").GetProperty("status").GetString());
        Assert.True(done.GetProperty("hasPickupProof").GetBoolean());
        var proof = await client.GetAsync($"/api/parcels/{parcelId}/pickup-proof");
        Assert.Equal(HttpStatusCode.OK, proof.StatusCode);

        // Every step is in the history and the audit trail recorded the client's booking.
        var history = (await Track(tracking)).GetProperty("history").EnumerateArray().Select(h => h.GetProperty("status").GetString()).ToList();
        Assert.Equal(["Created", "LabelGenerated", "DroppedOff", "CollectedByDriver", "AtSortingHub", "OutForDelivery", "ArrivedAtPickupPoint", "ReadyForPickup", "PickedUp"], history);
        var admin = await api.LoginAs("Admin", "admin@snappick.test");
        var audit = await admin.GetJson("/api/admin/audit-logs?table=parcels&actorRole=Client");
        Assert.Contains(audit.EnumerateArray(), l => l.GetProperty("recordId").GetString() == parcelId.ToString());
    }

    [Fact]
    public async Task Express_costs_more_than_economy_and_insurance_is_added()
    {
        var anon = api.CreateClient();
        var size = await SizeId("M");
        async Task<JsonElement> Quote(string service, bool insured) =>
            await anon.PostJson("/api/parcels/quote", new { parcelSizeId = size, serviceTypeId = await api.ServiceId(service), weightKg = 3m, declaredValue = 200m, insured });

        var economy = await Quote("ECO", false);
        var standard = await Quote("STD", false);
        var express = await Quote("EXP", false);
        var insured = await Quote("STD", true);

        Assert.True(economy.GetProperty("total").GetDecimal() < standard.GetProperty("total").GetDecimal());
        Assert.True(express.GetProperty("total").GetDecimal() > standard.GetProperty("total").GetDecimal());
        Assert.Equal(4m, insured.GetProperty("insurance").GetDecimal()); // 2% of $200
        Assert.Equal(standard.GetProperty("total").GetDecimal() + 4m, insured.GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task Sender_can_cancel_before_drop_off_but_not_after()
    {
        var client = await api.LoginAs("Client", "client@snappick.test");
        var agent = await api.LoginAs("Agent", "agent@snappick.test");

        var first = await Book(client);
        var firstId = first.GetProperty("parcel").GetProperty("parcelId").GetInt32();
        Assert.True(first.GetProperty("canCancel").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/parcels/{firstId}/cancel", null)).StatusCode);

        var second = await Book(client);
        await agent.PostJson("/api/agent/receive-dropoff", new { code = second.GetProperty("parcel").GetProperty("trackingNumber").GetString() });
        var res = await client.PostAsync($"/api/parcels/{second.GetProperty("parcel").GetProperty("parcelId").GetInt32()}/cancel", null);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Agent_cannot_receive_a_parcel_booked_for_another_point()
    {
        var client = await api.LoginAs("Client", "client@snappick.test");
        var otherAgent = await api.LoginAs("Agent", "verdun@snappick.test");
        var parcel = await Book(client);
        var res = await otherAgent.PostAsJsonAsync("/api/agent/receive-dropoff", new { code = parcel.GetProperty("parcel").GetProperty("trackingNumber").GetString() });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Damaged_parcel_is_held_and_operations_manager_returns_it_to_sender()
    {
        var client = await api.LoginAs("Client", "client@snappick.test");
        var agent = await api.LoginAs("Agent", "agent@snappick.test");
        var hub = await api.LoginAs("SortingCenter", "hub@snappick.test");
        var driver = await api.LoginAs("Driver", "driver@snappick.test");
        var ops = await api.LoginAs("Admin", "ops@snappick.test"); // staff log in from the same page; the stored role decides

        var parcel = await Book(client);
        var id = parcel.GetProperty("parcel").GetProperty("parcelId").GetInt32();
        var tracking = parcel.GetProperty("parcel").GetProperty("trackingNumber").GetString()!;
        await agent.PostJson("/api/agent/receive-dropoff", new { code = tracking });
        var t = await hub.PostJson("/api/transfers", new { parcelId = id, driverId = 1, taskType = "Collection" });
        await driver.PostJson($"/api/transfers/{t.GetProperty("transferId").GetInt32()}/start");
        await driver.PostJson($"/api/transfers/{t.GetProperty("transferId").GetInt32()}/complete", new { condition = "Damaged", notes = "Box crushed" });
        Assert.Equal("Damaged", (await Track(tracking)).GetProperty("status").GetString());

        var open = await ops.GetJson("/api/exceptions?status=Open");
        var ex = open.EnumerateArray().First(e => e.GetProperty("parcelId").GetInt32() == id);
        await ops.PostJson($"/api/exceptions/{ex.GetProperty("exceptionId").GetInt32()}/resolve", new { resolution = "ReturnToSender", notes = "Contents broken" });
        Assert.Equal("ReturnToSenderInitiated", (await Track(tracking)).GetProperty("status").GetString());
        var returns = await ops.GetJson("/api/operations/returns");
        Assert.Contains(returns.EnumerateArray(), r => r.GetProperty("parcelId").GetInt32() == id);
    }

    [Fact]
    public async Task Roles_are_enforced()
    {
        var client = await api.LoginAs("Client", "client@snappick.test");
        var ops = await api.LoginAs("OperationsManager", "ops@snappick.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/operations/parcels")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ops.GetAsync("/api/admin/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ops.GetAsync("/api/operations/reports/capacity")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync("/api/dashboard")).StatusCode);
        // Client logins can't reach the staff table.
        var staffAsClient = await api.CreateClient().PostAsJsonAsync("/api/auth/login", new { role = "Client", email = "admin@snappick.test", password = ApiFactory.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, staffAsClient.StatusCode);
    }

    [Fact]
    public async Task Every_report_runs()
    {
        var admin = await api.LoginAs("Admin", "admin@snappick.test");
        var catalog = await admin.GetJson("/api/operations/reports");
        foreach (var r in catalog.EnumerateArray())
        {
            var report = await admin.GetJson($"/api/operations/reports/{r.GetProperty("key").GetString()}");
            Assert.NotEmpty(report.GetProperty("columns").EnumerateArray());
        }
    }

    private async Task<JsonElement> Track(string tracking) => await api.CreateClient().GetJson($"/api/parcels/track/{tracking}");
}
