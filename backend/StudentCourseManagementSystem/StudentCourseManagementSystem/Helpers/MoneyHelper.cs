namespace StudentCourseManagementSystem.Helpers;

public static class MoneyHelper
{
    public static bool IsValidDiscountPercent(decimal discountPercent)
    {
        if (discountPercent < 0m || discountPercent > 100m)
        {
            return false;
        }

        return decimal.Round(discountPercent, 2) == discountPercent;
    }

    // Spec: total discount = totalFee * discountPercent / 100, rounded to whole Taka.
    // Exact .5 must round UP (e.g. 87.5 -> 88, 86.5 -> 87).
    public static long CalculateDiscount(long totalFee, decimal discountPercent)
    {
        decimal rawDiscount = totalFee * discountPercent / 100m;
        return (long)Math.Round(rawDiscount, 0, MidpointRounding.AwayFromZero);
    }

    // 10-digit receipt number: 3-digit branch code + 7-digit sequential number (e.g. 0010000001).
    public static string FormatReceiptNumber(string branchCode, long sequenceNumber)
    {
        return $"{branchCode}{sequenceNumber:D7}";
    }
}
