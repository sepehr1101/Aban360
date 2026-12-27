using System.Text.RegularExpressions;

namespace Aban360.NotificationPool.Application.Features.Sms;

public static class SmsRecipient
{
    public static string? Normalize(string? mobile)
    {
        string number = new((mobile ?? "").Where(c => !char.IsWhiteSpace(c)).Select(c => c switch
        {
            >= '۰' and <= '۹' => (char)('0' + c - '۰'),
            >= '٠' and <= '٩' => (char)('0' + c - '٠'),
            _ => c
        }).ToArray());
        if (number.StartsWith("+989", StringComparison.Ordinal))
            number = number[1..];
        if (number.Length == 10 && number.StartsWith('9'))
            number = "0" + number;
        return IsValid(number) ? number : null;
    }

    private static bool IsValid(string number) => Regex.IsMatch(number, @"\A(?:0|98)9[0-9]{9}\z");

    public static string Mask(string? number) =>
        number != null && IsValid(number) ? number[..3] + new string('*', number.Length - 5) + number[^2..] : "***";
}
