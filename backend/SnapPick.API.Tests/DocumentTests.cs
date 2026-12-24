using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using SnapPick.BLL.Documents;

namespace SnapPick.API.Tests;

// Each PDF renders, including with long names and addresses (the label must stay on one 100 x 150 mm page).
public class DocumentTests
{
    static DocumentTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.EnableDebugging = true;
    }

    private const string Qr = "https://snappick.example/track/SP12345678?c=SP-0123456789abcdef0123456789abcdef";

    private static LabelData Label(string name = "Rami Haddad", string address = "Hamra street, Beirut") => new(
        "SP12345678", Qr, DateTime.UtcNow, "EXP", "Express", "M", "Medium", 2.5m, 120m, true, "PAID $9.40", "P-0002", "BEY",
        name, "+961 71 000 001", "client@snappick.test", "Hamra shop #12",
        name, "+961 71 000 002", "lea.khoury.long.email.address@snappick.test",
        "Achrafieh relay #9", address, "Mon-Sat 09:00-19:00", 14, "+961 1 000 000");

    private static void AssertPdf(byte[] pdf) => Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));

    [Fact]
    public void Shipping_label_renders() => AssertPdf(new ShipmentLabelDocument(Label()).Render());

    [Fact]
    public void Shipping_label_fits_one_page_with_long_text()
    {
        var doc = new ShipmentLabelDocument(Label(
            "Mohammad Abdel-Rahman Al-Khatib El-Husseini",
            "Building 14, 3rd floor, Rue Abdel Aziz, near the Ministry of Tourism, Hamra, Beirut"));
        AssertPdf(doc.Render());
        // A carrier label must never spill onto a second page.
        var pages = doc.GenerateImages(new ImageGenerationSettings { RasterDpi = 150 }).ToList();
        Assert.Single(pages);
        if (Environment.GetEnvironmentVariable("SNAPPICK_SAVE_LABEL") is { Length: > 0 } path) File.WriteAllBytes(path, pages[0]);
    }

    [Fact]
    public void Pickup_proof_renders() => AssertPdf(new PickupProofDocument(new PickupProofData(
        "SP12345678", "Lea Khoury", "Achrafieh relay #9", "Sassine square, Beirut", "Achrafieh relay #9",
        DateTime.UtcNow, "••••42", "Checked ID", "Rami Haddad", "Standard", "Medium", 2.5m,
        [("Created", "Shipment created online", DateTime.UtcNow), ("PickedUp", "Collected", DateTime.UtcNow)])).Render());

    [Fact]
    public void Return_report_renders() => AssertPdf(new ReturnReportDocument(new ReturnReportData(
        "SP12345678", "Not collected before the deadline", "Returned", DateTime.UtcNow, DateTime.UtcNow,
        "Rami Haddad", "+961 71 000 001", "Hamra shop #12", "Lea Khoury", "Achrafieh relay #9",
        [("PickupExpired", "Deadline passed", DateTime.UtcNow)], [("RecipientDidNotCollect", "Not collected", "ReturnToSender")])).Render());
}
