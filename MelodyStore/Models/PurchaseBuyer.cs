namespace MelodyStore.Models;

public sealed record PurchaseBuyer(string Email, IReadOnlySet<int> CheckoutOrderIds)
{
    public bool Owns(Order order)
    {
        // Заказ аккаунта принадлежит только этому аккаунту: общая cookie
        // браузера не должна открывать его после входа под другой почтой.
        if (!string.IsNullOrWhiteSpace(order.AccountEmail))
        {
            return !string.IsNullOrWhiteSpace(Email) &&
                Email.Equals(order.AccountEmail.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // Совместимость со старыми заказами, оформленными до обязательного входа.
        return CheckoutOrderIds.Contains(order.Id) ||
            (!string.IsNullOrWhiteSpace(Email) &&
             Email.Equals(order.Email.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}
