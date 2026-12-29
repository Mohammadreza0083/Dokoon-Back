using System.Globalization;
using System.Text;
using Dokoon.Modules.Finance.Application;

namespace Dokoon.Modules.Finance.Infrastructure;

/// <summary>Writes a fixed-layout, single-page statement using the standard PDF Helvetica font.</summary>
public sealed class RestaurantInvoicePdf : IRestaurantInvoiceWriter
{
    public byte[] Write(RestaurantSettlementDto settlement)
    {
        ArgumentNullException.ThrowIfNull(settlement);
        var page = new StringBuilder("BT /F1 18 Tf 50 785 Td (Loghme Chi restaurant settlement) Tj /F1 12 Tf\n");
        AddText($"Statement: {settlement.Id}");
        AddText($"Status: {settlement.Status}");
        AddMoney("Online sales", settlement.OnlineSales);
        AddMoney("Cash sales", settlement.CashSales);
        AddMoney("Gross total", settlement.GrossTotal);
        AddMoney("Commission", settlement.CommissionAmount);
        AddMoney("Loghme Chi courier fees", settlement.LoghmechiCourierFees);
        AddMoney("Cash received by restaurant", settlement.CashReceivedByRestaurant);
        AddMoney("Courier rescue difference", settlement.CourierRescueDiff);
        AddMoney("Adjustments", settlement.Adjustments);
        AddMoney("Debt carried in", settlement.DebtCarriedIn);
        AddMoney("Online debt payments", settlement.DebtPayments);
        AddMoney("Debt carried out", settlement.DebtCarriedOut);
        AddMoney("Net", settlement.Net);
        AddMoney("Net payable", settlement.NetPayable);
        page.Append("ET\n");

        var content = page.ToString();
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            string.Create(CultureInfo.InvariantCulture, $"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}endstream"),
        };
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        foreach (var body in objects)
        {
            offsets.Add(pdf.Length);
            pdf.Append(CultureInfo.InvariantCulture, $"{offsets.Count} 0 obj\n{body}\nendobj\n");
        }

        var xref = pdf.Length;
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            pdf.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        pdf.Append(CultureInfo.InvariantCulture,
            $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());

        void AddMoney(string label, long value) => AddText(string.Create(CultureInfo.InvariantCulture, $"{label}: {value:N0} toman"));

        void AddText(string line)
        {
            var escaped = line.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal)
                .Replace(")", "\\)", StringComparison.Ordinal);
            page.Append(CultureInfo.InvariantCulture, $"0 -27 Td ({escaped}) Tj\n");
        }
    }
}
