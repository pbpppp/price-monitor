using PriceMonitor.Models;

namespace PriceMonitor.Services;

public static class ScheduleCalculator
{
    public const int MinIntervalMinutes = 1;
    public const int MaxIntervalMinutes = 10080;

    public static bool IsValidInterval(int minutes) =>
        minutes is >= MinIntervalMinutes and <= MaxIntervalMinutes;

    public static void ApplySettings(ScheduleSettings settings, bool enabled, int intervalMinutes, DateTime now)
    {
        if (!IsValidInterval(intervalMinutes))
        {
            throw new ArgumentOutOfRangeException(nameof(intervalMinutes), "Интервал должен быть от 1 до 10080 минут.");
        }

        var intervalChanged = settings.IntervalMinutes != intervalMinutes;
        settings.Enabled = enabled;
        settings.IntervalMinutes = intervalMinutes;
        settings.UpdatedAt = now;

        if (!enabled)
        {
            settings.NextRunAt = null;
            return;
        }

        if (intervalChanged || !settings.NextRunAt.HasValue || settings.NextRunAt.Value <= now)
        {
            settings.NextRunAt = now.AddMinutes(intervalMinutes);
        }
    }

    public static DateTime? NextAfterRun(DateTime now, int intervalMinutes) =>
        now.AddMinutes(intervalMinutes);
}
