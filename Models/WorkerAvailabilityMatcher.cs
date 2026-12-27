using System.Globalization;
using System.Text.RegularExpressions;

namespace HomeEase.Models;

public static class WorkerAvailabilityMatcher
{
    private const string DayPattern =
        @"monday|mon|tuesday|tues|tue|wednesday|wed|thursday|thurs|thur|thu|friday|fri|saturday|sat|sunday|sun";

    private static readonly Regex DayTokenRegex = new(
        $@"\b(?<day>{DayPattern})\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex DayRangeRegex = new(
        $@"\b(?<start>{DayPattern})\s*(?:-|to)\s*(?<end>{DayPattern})\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TimeRangeRegex = new(
        @"(?<!\d)(?<startHour>\d{1,2})(?::(?<startMinute>\d{2}))?\s*(?<startMeridiem>am|pm)?\s*(?:-|to|–)\s*(?<endHour>\d{1,2})(?::(?<endMinute>\d{2}))?\s*(?<endMeridiem>am|pm)?(?!\d)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool Matches(
        string? workerAvailability,
        IReadOnlyCollection<string> selectedDays,
        TimeOnly? selectedTime)
    {
        if (selectedDays.Count == 0 && selectedTime == null)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(workerAvailability))
        {
            return false;
        }

        var availableDays = GetAvailableDays(workerAvailability);
        if (selectedDays.Count > 0
            && !selectedDays.Any(day => TryGetDayIndex(day, out var dayIndex) && availableDays.Contains(dayIndex)))
        {
            return false;
        }

        return selectedTime == null || IsAvailableAt(workerAvailability, selectedTime.Value);
    }

    public static bool ValidateDescription(string? workerAvailability, out string error)
    {
        if (string.IsNullOrWhiteSpace(workerAvailability))
        {
            error = "Describe at least one day when customers can request your services.";
            return false;
        }

        if (GetAvailableDays(workerAvailability).Count == 0)
        {
            error = "Include weekdays, weekends, specific days, or 24/7 availability.";
            return false;
        }

        var timeRanges = TimeRangeRegex.Matches(workerAvailability);
        if (timeRanges.Count == 0 && workerAvailability.Any(char.IsDigit)
            && !workerAvailability.Contains("24/7", StringComparison.OrdinalIgnoreCase))
        {
            error = "Use a valid time range such as 9 AM to 5 PM, or remove the time.";
            return false;
        }

        if (timeRanges.Cast<Match>().Any(range => !TryGetTimeRange(range, out _, out _)))
        {
            error = "One or more time ranges are invalid. Use times such as 9 AM to 5 PM.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static HashSet<int> GetAvailableDays(string availability)
    {
        var days = new HashSet<int>();
        if (availability.Contains("24/7", StringComparison.OrdinalIgnoreCase)
            || availability.Contains("every day", StringComparison.OrdinalIgnoreCase)
            || availability.Contains("daily", StringComparison.OrdinalIgnoreCase))
        {
            days.UnionWith(Enumerable.Range(0, 7));
        }
        if (availability.Contains("weekday", StringComparison.OrdinalIgnoreCase)
            || availability.Contains("workday", StringComparison.OrdinalIgnoreCase))
        {
            days.UnionWith(Enumerable.Range(0, 5));
        }
        if (availability.Contains("weekend", StringComparison.OrdinalIgnoreCase))
        {
            days.Add(5);
            days.Add(6);
        }

        foreach (Match range in DayRangeRegex.Matches(availability))
        {
            if (TryGetDayIndex(range.Groups["start"].Value, out var startDay)
                && TryGetDayIndex(range.Groups["end"].Value, out var endDay))
            {
                for (var day = startDay; ; day = (day + 1) % 7)
                {
                    days.Add(day);
                    if (day == endDay)
                    {
                        break;
                    }
                }
            }
        }

        foreach (Match match in DayTokenRegex.Matches(availability))
        {
            if (TryGetDayIndex(match.Groups["day"].Value, out var day))
            {
                days.Add(day);
            }
        }

        return days;
    }

    private static bool IsAvailableAt(string availability, TimeOnly selectedTime)
    {
        if (availability.Contains("24/7", StringComparison.OrdinalIgnoreCase)
            || availability.Contains("any time", StringComparison.OrdinalIgnoreCase)
            || availability.Contains("all day", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (Match range in TimeRangeRegex.Matches(availability))
        {
            if (!TryGetTimeRange(range, out var startMinutes, out var endMinutes))
            {
                continue;
            }

            var requestedMinutes = selectedTime.Hour * 60 + selectedTime.Minute;
            if (endMinutes >= 24 * 60)
            {
                if (requestedMinutes >= startMinutes || requestedMinutes <= endMinutes - 24 * 60)
                {
                    return true;
                }
            }
            else if (requestedMinutes >= startMinutes && requestedMinutes <= endMinutes)
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryGetTimeRange(Match range, out int startMinutes, out int endMinutes)
    {
        startMinutes = 0;
        endMinutes = 0;
        if (!int.TryParse(range.Groups["startHour"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var startHour)
            || !int.TryParse(range.Groups["endHour"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var endHour))
        {
            return false;
        }

        var startMeridiem = range.Groups["startMeridiem"].Value.ToLowerInvariant();
        var endMeridiem = range.Groups["endMeridiem"].Value.ToLowerInvariant();
        if (startMeridiem.Length == 0 && endMeridiem.Length > 0)
        {
            startMeridiem = endMeridiem == "pm" && startHour > endHour ? "am" : endMeridiem;
        }
        if (endMeridiem.Length == 0 && startMeridiem.Length > 0)
        {
            endMeridiem = startMeridiem;
        }

        if (!TryGetMinutes(range, "start", startHour, startMeridiem, out startMinutes)
            || !TryGetMinutes(range, "end", endHour, endMeridiem, out endMinutes))
        {
            return false;
        }

        if (endMinutes <= startMinutes)
        {
            endMinutes += startMeridiem.Length == 0 && endMeridiem.Length == 0 && startHour < 12
                ? 12 * 60
                : 24 * 60;
        }

        return true;
    }

    private static bool TryGetMinutes(Match range, string prefix, int hour, string meridiem, out int minutes)
    {
        minutes = 0;
        var minuteText = range.Groups[$"{prefix}Minute"].Value;
        var minute = minuteText.Length == 0
            ? 0
            : int.Parse(minuteText, NumberStyles.None, CultureInfo.InvariantCulture);
        if (minute > 59)
        {
            return false;
        }

        if (meridiem.Length > 0)
        {
            if (hour is < 1 or > 12)
            {
                return false;
            }
            hour %= 12;
            if (meridiem == "pm")
            {
                hour += 12;
            }
        }
        else if (hour > 23)
        {
            return false;
        }

        minutes = hour * 60 + minute;
        return true;
    }

    private static bool TryGetDayIndex(string day, out int dayIndex)
    {
        var prefix = day.Length >= 3 ? day[..3].ToLowerInvariant() : day.ToLowerInvariant();
        dayIndex = prefix switch
        {
            "mon" => 0,
            "tue" => 1,
            "wed" => 2,
            "thu" => 3,
            "fri" => 4,
            "sat" => 5,
            "sun" => 6,
            _ => -1
        };
        return dayIndex >= 0;
    }
}
