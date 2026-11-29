using System.Globalization;
using ClosedXML.Excel;

namespace Torqd.Api.Services;

/// <summary>
/// The one place the server formats dates for people: MM/DD/YYYY with a zero-padded month and day (11/28/2026),
/// in Excel and CSV downloads. Stored values are never changed; Excel cells stay real dates, only their display format is set.
/// </summary>
public static class DateFormats
{
    public const string ExcelDay = "mm/dd/yyyy";
    public const string ExcelDateTime = "mm/dd/yyyy h:mm AM/PM";
    public const string TextDay = "MM/dd/yyyy";
    public const string TextDateTime = "MM/dd/yyyy h:mm tt";

    public static string Day(DateTime d) => d.ToString(TextDay, CultureInfo.InvariantCulture);
    public static string DateTime(DateTime d) => d.ToString(TextDateTime, CultureInfo.InvariantCulture);

    /// <summary>A calendar day key like "2026-11-24" as a date-only value (no time-zone shift).</summary>
    public static DateTime ParseDayKey(string ymd) => System.DateTime.ParseExact(ymd, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Sets the display format on every date cell of a sheet: date only for whole days, date and time otherwise.</summary>
    public static void Apply(IXLWorksheet ws)
    {
        foreach (var c in ws.CellsUsed())
            if (c.DataType == XLDataType.DateTime)
                c.Style.DateFormat.Format = c.GetDateTime().TimeOfDay == TimeSpan.Zero ? ExcelDay : ExcelDateTime;
    }
}
