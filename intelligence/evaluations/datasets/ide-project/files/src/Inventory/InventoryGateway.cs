namespace Shop.Inventory;

// Fronteira com o sistema de armazém. Outros módulos nunca falam com o armazém direto: passam por aqui.
public sealed class InventoryGateway(HttpClient warehouse)
{
    public bool TryHold(string sku, int quantity, TimeSpan holdFor)
    {
        var response = warehouse.PostAsync($"stock/{sku}/hold?qty={quantity}&minutes={holdFor.TotalMinutes}", null).GetAwaiter().GetResult();
        return response.IsSuccessStatusCode;
    }

    public void Release(string sku, int quantity) =>
        warehouse.DeleteAsync($"stock/{sku}/hold?qty={quantity}").GetAwaiter().GetResult();
}
