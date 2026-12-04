namespace POS.Domain.Orders.Enums;
public enum PaymentMethod
{
    Cash = 0,
    MoMo = 1,
    // Read-only historical provider; no runtime integration.
    VietQR = 2,
    Card = 3,
    Points = 4,
    BankTransfer = 5
}
