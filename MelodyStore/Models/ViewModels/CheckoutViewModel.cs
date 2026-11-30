using System.ComponentModel.DataAnnotations;

namespace MelodyStore.Models;

public sealed class CheckoutViewModel
{
    [Required(ErrorMessage = "Укажите фамилию."), StringLength(80, MinimumLength = 2, ErrorMessage = "Фамилия: от 2 до 80 символов.")]
    [RegularExpression(InputRules.PersonName, ErrorMessage = "Фамилия: только буквы, пробел и дефис.")]
    public string LastName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите имя."), StringLength(80, MinimumLength = 2, ErrorMessage = "Имя: от 2 до 80 символов.")]
    [RegularExpression(InputRules.PersonName, ErrorMessage = "Имя: только буквы, пробел и дефис.")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите отчество или «Нет», если его нет."), StringLength(80, ErrorMessage = "Отчество должно быть короче 80 символов.")]
    [RegularExpression(InputRules.PersonName, ErrorMessage = "Отчество: только буквы, пробел и дефис.")]
    public string MiddleName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите email для чека."), EmailAddress(ErrorMessage = "Введите корректный email для чека."), StringLength(254, ErrorMessage = "Email должен быть короче 254 символов.")]
    [RegularExpression(InputRules.Email, ErrorMessage = "Укажите полный email, например name@example.ru.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите телефон."), RegularExpression(@"^\+7 \([0-9]{3}\) [0-9]{3}-[0-9]{2}-[0-9]{2}$", ErrorMessage = "Введите телефон в формате +7 (999) 123-45-67.")]
    public string Phone { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите город."), StringLength(100, ErrorMessage = "Название города должно быть короче 100 символов.")]
    public string City { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите улицу."), StringLength(150, ErrorMessage = "Название улицы должно быть короче 150 символов.")]
    public string Street { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите дом и корпус, если он есть."), StringLength(40, ErrorMessage = "Номер дома должен быть короче 40 символов.")]
    [RegularExpression(InputRules.AddressNumber, ErrorMessage = "Дом: буквы, цифры, пробел, запятая, точка или дефис.")]
    public string House { get; set; } = string.Empty;

    [Required(ErrorMessage = "Укажите квартиру/офис или «Частный дом»."), StringLength(40, ErrorMessage = "Номер квартиры/офиса должен быть короче 40 символов.")]
    [RegularExpression(InputRules.AddressNumber, ErrorMessage = "Квартира/офис: буквы, цифры, пробел, запятая, точка или дефис.")]
    public string Apartment { get; set; } = string.Empty;

    [StringLength(1000, ErrorMessage = "Комментарий должен быть короче 1000 символов.")]
    public string? Comment { get; set; }

    public string CartJson { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = "yookassa";

    [Range(0, int.MaxValue, ErrorMessage = "Количество баллов не может быть отрицательным.")]
    public int BonusToSpend { get; set; }

    public int BonusBalance { get; set; }
}
