using QRCoder;
using KarshResto.Shared.Models;

namespace KarshResto.Shared.Services;

public sealed class UpiQrCodeService
{
    public UpiPaymentRequest BuildPaymentRequest(RestaurantOrder order, AppConfig config)
    {
        var amount = decimal.Round(order.TotalAmount, 2);
        var note = Uri.EscapeDataString($"Bill {order.OrderNumber}");
        var payee = Uri.EscapeDataString(config.UpiPayeeName);
        var upiId = Uri.EscapeDataString(config.UpiId);
        var uri = $"upi://pay?pa={upiId}&pn={payee}&am={amount:0.00}&cu=INR&tn={note}";

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(uri, QRCodeGenerator.ECCLevel.Q);
        var svg = new SvgQRCode(data).GetGraphic(6, "#1d1d1b", "#ffffff", true);

        return new UpiPaymentRequest
        {
            OrderId = order.Id,
            OrderNumber = order.OrderNumber,
            Amount = amount,
            UpiId = config.UpiId,
            PayeeName = config.UpiPayeeName,
            UpiUri = uri,
            QrSvg = svg
        };
    }
}
