using System.Globalization;

namespace FabricaWebRender.Helpers;

internal static class DateRangeFilter
{
    internal static bool TryParse(
        string? startText,
        string? endText,
        out DateOnly? start,
        out DateOnly? end,
        out string? error)
    {
        start = Parse(startText);
        end = Parse(endText);
        error = null;

        if (!string.IsNullOrWhiteSpace(startText) && start is null)
        {
            error = "A data inicial é inválida.";
        }
        else if (!string.IsNullOrWhiteSpace(endText) && end is null)
        {
            error = "A data final é inválida.";
        }
        else if (start.HasValue && end.HasValue && start > end)
        {
            error = "A data final deve ser igual ou posterior à data inicial.";
        }

        return error is null;
    }

    internal static bool Contains(DateOnly? value, DateOnly? start, DateOnly? end)
    {
        if (!start.HasValue && !end.HasValue)
        {
            return true;
        }

        return value.HasValue &&
            (!start.HasValue || value.Value >= start.Value) &&
            (!end.HasValue || value.Value <= end.Value);
    }

    private static DateOnly? Parse(string? value)
    {
        return DateOnly.TryParseExact(
            value,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out DateOnly date)
            ? date
            : null;
    }
}
