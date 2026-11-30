using System.Text.RegularExpressions;

namespace MelodyStore.Models;

public static class InputRules
{
    public const string PersonName = @"^[\p{L}\p{M}]+(?:[ -][\p{L}\p{M}]+)*$";
    public const string AddressNumber = @"^[\p{L}0-9][\p{L}0-9 ,.-]*$";
    public const string Email = @"^[A-Za-z0-9.!#$%&'*+/=?^_`{|}~-]+@(?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z]{2,63}$";

    public static bool ValidEmail(string value) =>
        value.Length <= 254 && !value.Contains("..") && Regex.IsMatch(value, Email);
}
