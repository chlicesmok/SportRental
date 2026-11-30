using System.ComponentModel.DataAnnotations;
using MelodyStore.Models;

namespace MelodyStore.Models;

public sealed class Order
{
    public int Id { get; set; }
    public string Number { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string AccountEmail { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string MiddleName { get; set; } = string.Empty;
    public string Street { get; set; } = string.Empty;
    public string House { get; set; } = string.Empty;
    public string Apartment { get; set; } = string.Empty;
    public string Comment { get; set; } = string.Empty;
    public string PaymentMethodLabel => PaymentMethod switch
    {
        "sbp" => "Система быстрых платежей",
        "bank_card" => "Банковская карта",
        "cash" => "При получении",
        "yookassa" => "ЮKassa",
        _ => "Не указан"
    };
    public string PaymentLast4 { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = "yookassa";
    public string ReceiptNumber { get; set; } = string.Empty;
    public string Status { get; set; } = "Ожидает оплаты";
    public decimal Total { get; set; }
    public decimal Subtotal { get; set; }
    public int BonusSpent { get; set; }
    public int BonusEarned { get; set; }
    public bool IsPaid { get; set; }
    public bool LoyaltyProcessed { get; set; }
    public bool CancellationProcessed { get; set; }
    public List<OrderStatusEvent> StatusHistory { get; set; } = new();
    public List<OrderItem> Items { get; set; } = new();
}
