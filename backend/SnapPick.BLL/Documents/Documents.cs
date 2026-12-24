using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace SnapPick.BLL.Documents;

// Template Method pattern for document generation (document section 3.6):
// SnappickDocument fixes the layout (page, brand header, footer); each document fills in its own body.
public abstract class SnappickDocument : IDocument
{
    protected const string Navy = "#14213D";
    protected const string Orange = "#FF6B35";
    protected const string Muted = "#7C8595";
    protected const string Line = "#D6DAE1";

    protected abstract string Title { get; }
    protected virtual PageSize PageSize => PageSizes.A4;
    protected virtual float Margin => 36;

    public DocumentMetadata GetMetadata() => new() { Title = $"Snappick · {Title}", Author = "Snappick", Creator = "Snappick" };

    // The template method: the same skeleton for every document.
    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.Size(PageSize);
            page.Margin(Margin);
            page.DefaultTextStyle(t => t.FontSize(10).FontColor("#171A21"));
            page.Header().Element(ComposeHeader);
            page.Content().Element(ComposeContent);
            page.Footer().Element(ComposeFooter);
        });
    }

    protected virtual void ComposeHeader(IContainer c) => c.PaddingBottom(14).BorderBottom(1).BorderColor(Line).PaddingBottom(10).Row(row =>
    {
        row.ConstantItem(34).Height(28).Svg(LogoSvg).FitArea();
        row.RelativeItem().PaddingLeft(6).AlignMiddle().Text(t =>
        {
            t.Span("Snap").Bold().FontSize(16).FontColor(Navy);
            t.Span("pick").Bold().FontSize(16).FontColor(Orange);
        });
        row.RelativeItem().AlignRight().AlignMiddle().Text(Title).SemiBold().FontSize(13).FontColor(Navy);
    });

    protected abstract void ComposeContent(IContainer c);

    protected virtual void ComposeFooter(IContainer c) => c.PaddingTop(8).Row(row =>
    {
        row.RelativeItem().Text($"Generated {DateTime.UtcNow:dd MMM yyyy HH:mm} UTC · Snappick parcel network").FontSize(8).FontColor(Muted);
        row.ConstantItem(60).AlignRight().Text(t =>
        {
            t.DefaultTextStyle(s => s.FontSize(8).FontColor(Muted));
            t.CurrentPageNumber(); t.Span(" / "); t.TotalPages();
        });
    });

    public byte[] Render() => this.GeneratePdf();

    // Shared building blocks for the concrete documents.
    protected static byte[] QrPng(string value, int pixelsPerModule = 10)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(value, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(pixelsPerModule);
    }

    protected static void Field(ColumnDescriptor col, string label, string value) => col.Item().PaddingBottom(6).Column(c =>
    {
        c.Item().Text(label.ToUpperInvariant()).FontSize(7).FontColor(Muted).LetterSpacing(0.05f);
        c.Item().Text(string.IsNullOrWhiteSpace(value) ? "—" : value).FontSize(10);
    });

    protected static IContainer Box(IContainer c) => c.Border(1).BorderColor(Line).Padding(10);

    public const string LogoSvg = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="140 255 885 740"><g fill="#FF6B35"><rect x="226" y="390" width="300" height="68" rx="34"/><rect x="148" y="502" width="278" height="68" rx="34"/><rect x="258" y="611" width="172" height="68" rx="34"/></g><path d="M730 982 L507 728 A285 285 0 1 1 953 728 Z" fill="#14213D" stroke="#14213D" stroke-width="14" stroke-linejoin="round"/><circle cx="730" cy="550" r="198" fill="#fff"/><g fill="#FF6B35"><path d="M730 388 L858 458 L730 530 L603 458 Z"/><path d="M585 485 L715 557 L715 702 L585 630 Z"/><path d="M745 557 L876 485 L876 630 L745 702 Z"/></g></svg>
        """;
}

// ------------------------------------------------------------------------- shipment label

public record LabelData(
    string TrackingNumber, string QrValue, DateTime CreatedAt, string ServiceCode, string ServiceName, string SizeCode, string SizeName,
    decimal WeightKg, decimal? DeclaredValue, bool Insured, string PaymentLine, string DestinationCode, string HubCode,
    string SenderName, string SenderPhone, string SenderEmail, string DropoffPoint,
    string RecipientName, string RecipientPhone, string RecipientEmail,
    string PickupPointName, string PickupPointAddress, string PickupPointHours, int PickupDays, string SupportPhone);

// Thermal-printer style label (100 × 150 mm), laid out like a pickup-point carrier label but with a QR code.
public sealed class ShipmentLabelDocument(LabelData d) : SnappickDocument
{
    protected override string Title => "Shipping label";
    protected override PageSize PageSize => new(100, 150, Unit.Millimetre);
    protected override float Margin => 14;

    protected override void ComposeHeader(IContainer c) => c.Row(row =>
    {
        row.RelativeItem().Column(col =>
        {
            col.Item().Text("FROM").FontSize(6).FontColor(Muted);
            col.Item().Text(d.SenderName).SemiBold().FontSize(8);
            col.Item().Text(d.SenderPhone).FontSize(7);
            col.Item().Text($"Drop-off: {d.DropoffPoint}").FontSize(7);
        });
        row.ConstantItem(30).Height(24).AlignRight().Svg(LogoSvg).FitArea();
    });

    protected override void ComposeContent(IContainer c) => c.PaddingTop(6).Column(col =>
    {
        // Routing block: destination point, hub, service, parcel count.
        col.Item().Background(Navy).Padding(6).Row(r =>
        {
            r.RelativeItem().Column(x =>
            {
                x.Item().Text(d.DestinationCode).Bold().FontSize(20).FontColor(Colors.White);
                x.Item().Text($"HUB {d.HubCode}").FontSize(8).FontColor("#C4CBDB");
            });
            r.ConstantItem(60).AlignRight().Column(x =>
            {
                x.Item().AlignRight().Text(d.ServiceCode).Bold().FontSize(18).FontColor(Orange);
                x.Item().AlignRight().Text($"{d.SizeCode} · 1/1").FontSize(8).FontColor("#C4CBDB");
            });
        });

        col.Item().PaddingVertical(6).Row(r =>
        {
            r.ConstantItem(108).Height(108).Image(QrPng(d.QrValue));
            r.RelativeItem().PaddingLeft(8).Column(x =>
            {
                x.Item().Text("SHIPMENT").FontSize(6).FontColor(Muted);
                x.Item().Text(d.TrackingNumber).Bold().FontSize(15).LetterSpacing(0.04f);
                x.Item().PaddingTop(4).Text($"{d.SizeName} · {d.WeightKg:0.##} kg").FontSize(8);
                x.Item().Text(d.ServiceName).FontSize(8);
                x.Item().Text($"Booked {d.CreatedAt:dd/MM/yyyy}").FontSize(8);
                x.Item().PaddingTop(4).Background("#FFF3EE").Padding(3).Text(d.PaymentLine).SemiBold().FontSize(8).FontColor("#B54708");
            });
        });

        col.Item().Border(1.5f).BorderColor(Navy).Padding(6).Column(x =>
        {
            x.Item().Text("DELIVER TO PICKUP POINT").FontSize(6).FontColor(Muted);
            x.Item().Text(d.PickupPointName).Bold().FontSize(11);
            x.Item().Text(d.PickupPointAddress).FontSize(8);
            if (!string.IsNullOrWhiteSpace(d.PickupPointHours)) x.Item().Text($"Open: {d.PickupPointHours}").FontSize(7).FontColor(Muted);
            x.Item().PaddingTop(4).Text("RECIPIENT").FontSize(6).FontColor(Muted);
            x.Item().Text(d.RecipientName).SemiBold().FontSize(10);
            x.Item().Text($"{d.RecipientPhone} · {d.RecipientEmail}").FontSize(7);
        });

        col.Item().PaddingTop(4).Text(t =>
        {
            t.DefaultTextStyle(s => s.FontSize(6).FontColor(Muted));
            t.Span($"Held {d.PickupDays} days at the pickup point, then returned to the sender. ");
            if (d.Insured && d.DeclaredValue is decimal v) t.Span($"Insured for ${v:0.00}. ");
            t.Span($"Help: {d.SupportPhone.Replace(' ', ' ')}");
        });

        // Tear-off recipient card that goes inside the parcel.
        col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Muted);
        col.Item().PaddingTop(4).Row(r =>
        {
            r.RelativeItem().Column(x =>
            {
                x.Item().Text("RECIPIENT CARD · put inside the parcel").FontSize(6).FontColor(Muted);
                x.Item().Text($"Shipment {d.TrackingNumber}").SemiBold().FontSize(8);
                x.Item().Text($"{d.RecipientName} · {d.PickupPointName}").FontSize(7);
            });
            r.ConstantItem(36).Height(36).Image(QrPng(d.QrValue, 4));
        });
    });

    protected override void ComposeFooter(IContainer c) => c.AlignCenter().Text("Do not cover the QR code · snappick").FontSize(6).FontColor(Muted);
}

// ------------------------------------------------------------------------- proof of pickup

public record PickupProofData(
    string TrackingNumber, string RecipientName, string PickupPointName, string PickupPointAddress, string ConfirmedBy,
    DateTime ConfirmedAt, string MaskedPickupCode, string Notes, string SenderName, string ServiceName, string SizeName, decimal WeightKg,
    IReadOnlyList<(string Status, string Note, DateTime At)> History);

public sealed class PickupProofDocument(PickupProofData d) : SnappickDocument
{
    protected override string Title => "Proof of pickup";

    protected override void ComposeContent(IContainer c) => c.Column(col =>
    {
        col.Spacing(14);
        col.Item().Background("#ECFDF3").Padding(12).Row(r =>
        {
            r.RelativeItem().Column(x =>
            {
                x.Item().Text("Parcel collected").Bold().FontSize(14).FontColor("#067647");
                x.Item().Text($"{d.TrackingNumber} was handed to {d.RecipientName} on {d.ConfirmedAt:dd MMM yyyy 'at' HH:mm} UTC.").FontSize(10);
            });
        });
        col.Item().Row(r =>
        {
            r.RelativeItem().Element(Box).Column(x =>
            {
                Field(x, "Shipment number", d.TrackingNumber);
                Field(x, "Recipient", d.RecipientName);
                Field(x, "Pickup code", d.MaskedPickupCode);
                Field(x, "Confirmed by", d.ConfirmedBy);
            });
            r.ConstantItem(14);
            r.RelativeItem().Element(Box).Column(x =>
            {
                Field(x, "Pickup point", $"{d.PickupPointName}, {d.PickupPointAddress}");
                Field(x, "Date and time", $"{d.ConfirmedAt:dd MMM yyyy HH:mm} UTC");
                Field(x, "Sender", d.SenderName);
                Field(x, "Parcel", $"{d.SizeName} · {d.WeightKg:0.##} kg · {d.ServiceName}");
            });
        });
        if (!string.IsNullOrWhiteSpace(d.Notes)) col.Item().Element(Box).Column(x => Field(x, "Notes", d.Notes));
        col.Item().Text("Journey").SemiBold().FontSize(11).FontColor(Navy);
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.ConstantColumn(120); cd.ConstantColumn(130); cd.RelativeColumn(); });
            t.Header(h =>
            {
                foreach (var head in new[] { "Date", "Status", "Details" })
                    h.Cell().BorderBottom(1).BorderColor(Line).PaddingBottom(4).Text(head).FontSize(8).FontColor(Muted);
            });
            foreach (var (status, note, at) in d.History)
            {
                t.Cell().PaddingVertical(3).Text($"{at:dd MMM yyyy HH:mm}").FontSize(9);
                t.Cell().PaddingVertical(3).Text(status).FontSize(9).SemiBold();
                t.Cell().PaddingVertical(3).Text(note).FontSize(9);
            }
        });
    });
}

// ------------------------------------------------------------------------- return report

public record ReturnReportData(
    string TrackingNumber, string Reason, string Status, DateTime RequestedAt, DateTime? ReturnedAt,
    string SenderName, string SenderPhone, string DropoffPoint, string RecipientName, string PickupPoint,
    IReadOnlyList<(string Status, string Note, DateTime At)> History, IReadOnlyList<(string Type, string Description, string Resolution)> Exceptions);

public sealed class ReturnReportDocument(ReturnReportData d) : SnappickDocument
{
    protected override string Title => "Return report";

    protected override void ComposeContent(IContainer c) => c.Column(col =>
    {
        col.Spacing(14);
        col.Item().Background("#FFFAEB").Padding(12).Column(x =>
        {
            x.Item().Text($"Return to sender · {d.Status}").Bold().FontSize(14).FontColor("#B54708");
            x.Item().Text($"Reason: {d.Reason}").FontSize(10);
        });
        col.Item().Row(r =>
        {
            r.RelativeItem().Element(Box).Column(x =>
            {
                Field(x, "Shipment number", d.TrackingNumber);
                Field(x, "Return requested", $"{d.RequestedAt:dd MMM yyyy HH:mm} UTC");
                Field(x, "Returned", d.ReturnedAt is DateTime rt ? $"{rt:dd MMM yyyy HH:mm} UTC" : "In progress");
            });
            r.ConstantItem(14);
            r.RelativeItem().Element(Box).Column(x =>
            {
                Field(x, "Sender", $"{d.SenderName} · {d.SenderPhone}");
                Field(x, "Return to", d.DropoffPoint);
                Field(x, "Original recipient", $"{d.RecipientName} at {d.PickupPoint}");
            });
        });
        if (d.Exceptions.Count > 0)
        {
            col.Item().Text("Exceptions").SemiBold().FontSize(11).FontColor(Navy);
            foreach (var (type, desc, res) in d.Exceptions)
                col.Item().Element(Box).Text($"{type}: {desc}{(string.IsNullOrEmpty(res) ? "" : $" — resolved: {res}")}").FontSize(9);
        }
        col.Item().Text("Movement history").SemiBold().FontSize(11).FontColor(Navy);
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.ConstantColumn(120); cd.ConstantColumn(150); cd.RelativeColumn(); });
            foreach (var (status, note, at) in d.History)
            {
                t.Cell().BorderBottom(0.5f).BorderColor(Line).PaddingVertical(3).Text($"{at:dd MMM yyyy HH:mm}").FontSize(9);
                t.Cell().BorderBottom(0.5f).BorderColor(Line).PaddingVertical(3).Text(status).FontSize(9).SemiBold();
                t.Cell().BorderBottom(0.5f).BorderColor(Line).PaddingVertical(3).Text(note).FontSize(9);
            }
        });
    });
}
