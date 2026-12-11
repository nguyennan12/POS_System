namespace POS.Domain.Inventory.Stock;

public sealed class InventoryStateException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
