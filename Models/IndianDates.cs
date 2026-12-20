using System;
using System.Globalization;

namespace RetailERP.Models;

public static class IndianDates
{
    public const string Format = "dd-MM-yyyy";
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    public static CultureInfo Culture()
    {
        var culture = new CultureInfo("en-IN", false);
        culture.DateTimeFormat.ShortDatePattern = Format;
        culture.DateTimeFormat.DateSeparator = "-";
        return culture;
    }
    public static string Display(string iso) =>
        DateTime.TryParseExact(iso, "yyyy-MM-dd", Invariant, DateTimeStyles.None, out var d)
            ? d.ToString(Format, Invariant) : iso;
    public static string Timestamp(string utc) =>
        DateTime.TryParseExact(utc, "yyyy-MM-dd HH:mm:ss", Invariant, DateTimeStyles.None, out var d)
            ? d.AddMinutes(330).ToString("dd-MM-yyyy hh:mm tt", Invariant) + " IST" : utc;
    public static DateTime Parse(string text) =>
        DateTime.TryParseExact(text, Format, Invariant, DateTimeStyles.None, out var d)
            ? d : throw new FormatException("Enter a valid date in DD-MM-YYYY format, for example 31-12-2026.");
    public static string Store(string text, bool csv = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        return Parse(csv ? Display(text) : text).ToString("yyyy-MM-dd", Invariant);
    }
}
