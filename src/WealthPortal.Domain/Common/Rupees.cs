using System.Globalization;

namespace WealthPortal.Domain.Common;

public static class Rupees
{
    private static readonly NumberFormatInfo Indian = new()
    {
        NumberGroupSizes = [3, 2], // 12,34,567 rather than 1,234,567
        NumberGroupSeparator = ",",
    };

    public static string Format(decimal amount) => "₹" + amount.ToString("N0", Indian);
}
