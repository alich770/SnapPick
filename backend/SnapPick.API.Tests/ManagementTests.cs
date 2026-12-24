using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SnapPick.API.Tests;

// Log-in without choosing an account type, service types and sizes managed by admins, and full pickup points.
[Collection(ApiCollection.Name)]
public class ManagementTests(ApiFactory api)
{
    private async Task<HttpResponseMessage> Login(string email, string? role = null) =>
        await api.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password = ApiFactory.Password, role });

    [Theory]
    [InlineData("client@snappick.test", "Client")]
    [InlineData("agent@snappick.test", "Agent")]
    [InlineData("driver@snappick.test", "Driver")]
    [InlineData("hub@snappick.test", "SortingCenter")]
    public async Task Login_finds_the_account_type_from_the_email(string email, string expectedRole)
    {
        var auth = await (await Login(email)).Json();
        Assert.Equal(expectedRole, auth.GetProperty("role").GetString());
    }

    [Fact]
    public async Task Staff_accounts_only_open_from_the_staff_login_page()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login("admin@snappick.test")).StatusCode);
        var admin = await (await Login("admin@snappick.test", "Admin")).Json();
        Assert.Equal("Admin", admin.GetProperty("role").GetString());
        var ops = await (await Login("ops@snappick.test", "Admin")).Json();
        Assert.Equal("OperationsManager", ops.GetProperty("role").GetString());
    }

    [Fact]
    public async Task An_email_can_only_be_used_by_one_account_type()
    {
        var res = await api.CreateClient().PostAsJsonAsync("/api/auth/signup/client",
            new { fullName = "Copy Cat", email = "agent@snappick.test", phone = "+961 70 000 000", password = ApiFactory.Password });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task Admin_adds_edits_switches_off_and_removes_service_types()
    {
        var admin = await api.LoginAs("Admin", "admin@snappick.test");
        var client = await api.LoginAs("Client", "client@snappick.test");
        var body = new
        {
            code = "SDY", pricingModel = "Express", displayName = "Same day", description = "Delivered to the pickup point today",
            priceMultiplier = 2.0m, perKgRate = 1m, insuranceRatePercent = 2m, minInsuranceFee = 1m, deliveryDays = 0, isActive = true
        };
        var created = await admin.PostJson("/api/admin/service-types", body);
        var id = created.GetProperty("pricingRuleId").GetInt32();
        Assert.Contains((await api.CreateClient().GetJson("/api/service-types")).EnumerateArray(), s => s.GetProperty("code").GetString() == "SDY");

        // Customers can book it, priced by the strategy it was given.
        var sizes = await api.CreateClient().GetJson("/api/parcel-sizes");
        var quote = await api.CreateClient().PostJson("/api/parcels/quote",
            new { parcelSizeId = sizes[0].GetProperty("parcelSizeId").GetInt32(), serviceTypeId = id, weightKg = 1m, declaredValue = (decimal?)null, insured = false });
        Assert.Equal("Same day", quote.GetProperty("serviceName").GetString());

        var points = await api.CreateClient().GetJson("/api/pickup-points");
        int Point(string name) => points.EnumerateArray().First(p => p.GetProperty("pointName").GetString() == name).GetProperty("agentId").GetInt32();
        var parcel = await client.PostJson("/api/parcels", new
        {
            recipientName = "Lea Khoury", recipientPhone = "+961 71 000 002", recipientEmail = "lea@snappick.test",
            dropoffAgentId = Point("Hamra shop #12"), pickupAgentId = Point("Jounieh shop #4"),
            parcelSizeId = sizes[0].GetProperty("parcelSizeId").GetInt32(), serviceTypeId = id, weightKg = 1m,
            declaredValue = (decimal?)null, insured = false, paymentMethod = "Card"
        });
        Assert.Equal("Same day", parcel.GetProperty("parcel").GetProperty("serviceType").GetString());

        // Edit it; it can't be deleted once used, but it can be switched off.
        var edited = await (await admin.PutAsJsonAsync($"/api/admin/service-types/{id}", body with { displayName = "Same-day express", isActive = false })).Json();
        Assert.False(edited.GetProperty("isActive").GetBoolean());
        Assert.DoesNotContain((await api.CreateClient().GetJson("/api/service-types")).EnumerateArray(), s => s.GetProperty("code").GetString() == "SDY");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/admin/service-types/{id}")).StatusCode);

        // An unused one is removed completely.
        var spare = await admin.PostJson("/api/admin/service-types", body with { code = "TMP", displayName = "Temporary" });
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/service-types/{spare.GetProperty("pricingRuleId").GetInt32()}")).StatusCode);
        Assert.DoesNotContain((await admin.GetJson("/api/admin/service-types")).EnumerateArray(), s => s.GetProperty("code").GetString() == "TMP");
    }

    [Fact]
    public async Task Admin_removes_unused_parcel_sizes_but_only_switches_off_used_ones()
    {
        var admin = await api.LoginAs("Admin", "admin@snappick.test");
        var size = await admin.PostJson("/api/admin/parcel-sizes", new { code = "XS", name = "Envelope", sizeLabel = "XS · up to 30x20x2 cm", maxWeightKg = 0.5m, basePrice = 2m });
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/parcel-sizes/{size.GetProperty("parcelSizeId").GetInt32()}")).StatusCode);

        var used = (await admin.GetJson("/api/admin/parcel-sizes")).EnumerateArray().First(s => s.GetProperty("usedBy").GetInt32() > 0);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/admin/parcel-sizes/{used.GetProperty("parcelSizeId").GetInt32()}")).StatusCode);
    }

    [Fact]
    public async Task A_full_pickup_point_takes_no_more_bookings_drop_offs_or_deliveries()
    {
        var client = await api.LoginAs("Client", "client@snappick.test");
        var ops = await api.LoginAs("OperationsManager", "ops@snappick.test");
        var hamra = await api.LoginAs("Agent", "agent@snappick.test");
        var byblosAgent = await api.LoginAs("Agent", "byblos@snappick.test");
        var hub = await api.LoginAs("SortingCenter", "hub@snappick.test");
        var driver = await api.LoginAs("Driver", "driver@snappick.test");

        var points = await ops.GetJson("/api/operations/pickup-points");
        JsonElement P(string name) => points.EnumerateArray().First(p => p.GetProperty("pointName").GetString() == name);
        var byblos = P("Byblos shop #3");
        var byblosId = byblos.GetProperty("agentId").GetInt32();
        var hamraId = P("Hamra shop #12").GetProperty("agentId").GetInt32();
        var originalCapacity = byblos.GetProperty("maxCapacity").GetInt32();
        var sizes = await api.CreateClient().GetJson("/api/parcel-sizes");
        var std = await api.ServiceId("STD");
        async Task<HttpResponseMessage> TryBook(int from, int to) => await client.PostAsJsonAsync("/api/parcels", new
        {
            recipientName = "Lea Khoury", recipientPhone = "+961 71 000 002", recipientEmail = "lea@snappick.test",
            dropoffAgentId = from, pickupAgentId = to, parcelSizeId = sizes[0].GetProperty("parcelSizeId").GetInt32(), serviceTypeId = std,
            weightKg = 1m, declaredValue = (decimal?)null, insured = false, paymentMethod = "Card"
        }, ApiFactory.Json);
        async Task SetCapacity(int capacity) => await (await ops.PutAsJsonAsync($"/api/operations/pickup-points/{byblosId}", new
        {
            pointName = byblos.GetProperty("pointName").GetString(), pointType = byblos.GetProperty("pointType").GetString(),
            address = byblos.GetProperty("address").GetString(), city = byblos.GetProperty("city").GetString(),
            contactPerson = byblos.GetProperty("contactPerson").GetString(), phone = byblos.GetProperty("phone").GetString(),
            openingHours = byblos.GetProperty("openingHours").GetString(), maxCapacity = capacity, isActive = true,
            latitude = byblos.GetProperty("latitude").GetDouble(), longitude = byblos.GetProperty("longitude").GetDouble()
        }, ApiFactory.Json)).Json();
        async Task<int> ToHub(JsonElement parcel)
        {
            var id = parcel.GetProperty("parcel").GetProperty("parcelId").GetInt32();
            await hamra.PostJson("/api/agent/receive-dropoff", new { code = parcel.GetProperty("parcel").GetProperty("trackingNumber").GetString() });
            var t = await hub.PostJson("/api/transfers", new { parcelId = id, driverId = 1, taskType = "Collection" });
            await driver.PostJson($"/api/transfers/{t.GetProperty("transferId").GetInt32()}/start");
            await driver.PostJson($"/api/transfers/{t.GetProperty("transferId").GetInt32()}/complete", new { condition = "Good", notes = "" });
            return id;
        }

        // Two parcels for Byblos and one booked to be dropped off there, while it still has room.
        var a = await (await TryBook(hamraId, byblosId)).Json();
        var b = await (await TryBook(hamraId, byblosId)).Json();
        var fromByblos = await (await TryBook(byblosId, hamraId)).Json();
        var aId = await ToHub(a);
        var bId = await ToHub(b);

        try
        {
            // Room for exactly one parcel.
            await SetCapacity(1);
            var delivery = await hub.PostJson("/api/transfers", new { parcelId = aId, driverId = 1, taskType = "Delivery" });

            // That one delivery fills the point: no second delivery can be planned there.
            var second = await hub.PostAsJsonAsync("/api/transfers", new { parcelId = bId, driverId = 1, taskType = "Delivery" }, ApiFactory.Json);
            Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
            Assert.Contains("is full", await second.ErrorTitle());

            await driver.PostJson($"/api/transfers/{delivery.GetProperty("transferId").GetInt32()}/start");
            await driver.PostJson($"/api/transfers/{delivery.GetProperty("transferId").GetInt32()}/complete", new { condition = "Good", notes = "" });

            // Now its shelf is full: new bookings to or from it are refused, and so is a drop-off at its counter.
            var booking = await TryBook(hamraId, byblosId);
            Assert.Equal(HttpStatusCode.BadRequest, booking.StatusCode);
            Assert.Contains("is full", await booking.ErrorTitle());
            var dropoff = await byblosAgent.PostAsJsonAsync("/api/agent/receive-dropoff",
                new { code = fromByblos.GetProperty("parcel").GetProperty("trackingNumber").GetString() });
            Assert.Equal(HttpStatusCode.BadRequest, dropoff.StatusCode);
            Assert.Contains("full", await dropoff.ErrorTitle());
        }
        finally
        {
            await SetCapacity(Math.Max(originalCapacity, 10));
        }
    }
}
