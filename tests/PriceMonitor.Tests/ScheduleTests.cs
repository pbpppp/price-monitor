using PriceMonitor.Models;
using PriceMonitor.Services;

namespace PriceMonitor.Tests;

[TestFixture]
public class ScheduleTests
{
    [TestCase(0, false)]
    [TestCase(-5, false)]
    [TestCase(1, true)]
    [TestCase(360, true)]
    [TestCase(10080, true)]
    [TestCase(10081, false)]
    public void IsValidInterval_ChecksBounds(int minutes, bool expected)
    {
        Assert.That(ScheduleCalculator.IsValidInterval(minutes), Is.EqualTo(expected));
    }

    [Test]
    public void ApplySettings_EnablingSetsNextRunFromNow()
    {
        var now = new DateTime(2026, 12, 17, 19, 0, 0);
        var settings = new ScheduleSettings { Enabled = false, IntervalMinutes = 360 };

        ScheduleCalculator.ApplySettings(settings, true, 360, now);

        Assert.That(settings.Enabled, Is.True);
        Assert.That(settings.NextRunAt, Is.EqualTo(now.AddMinutes(360)));
        Assert.That(settings.UpdatedAt, Is.EqualTo(now));
    }

    [Test]
    public void ApplySettings_DisablingClearsNextRun()
    {
        var now = new DateTime(2026, 12, 17, 19, 0, 0);
        var settings = new ScheduleSettings
        {
            Enabled = true,
            IntervalMinutes = 360,
            NextRunAt = now.AddHours(2)
        };

        ScheduleCalculator.ApplySettings(settings, false, 360, now);

        Assert.That(settings.Enabled, Is.False);
        Assert.That(settings.NextRunAt, Is.Null);
    }

    [Test]
    public void ApplySettings_KeepsFutureNextRunWhenIntervalUnchanged()
    {
        var now = new DateTime(2026, 12, 17, 19, 0, 0);
        var planned = now.AddHours(3);
        var settings = new ScheduleSettings
        {
            Enabled = true,
            IntervalMinutes = 360,
            NextRunAt = planned
        };

        ScheduleCalculator.ApplySettings(settings, true, 360, now);

        Assert.That(settings.NextRunAt, Is.EqualTo(planned));
    }

    [Test]
    public void ApplySettings_ResetsNextRunWhenIntervalChanges()
    {
        var now = new DateTime(2026, 12, 17, 19, 0, 0);
        var settings = new ScheduleSettings
        {
            Enabled = true,
            IntervalMinutes = 360,
            NextRunAt = now.AddHours(3)
        };

        ScheduleCalculator.ApplySettings(settings, true, 60, now);

        Assert.That(settings.IntervalMinutes, Is.EqualTo(60));
        Assert.That(settings.NextRunAt, Is.EqualTo(now.AddMinutes(60)));
    }

    [Test]
    public void ApplySettings_ResetsExpiredNextRun()
    {
        var now = new DateTime(2026, 12, 17, 19, 0, 0);
        var settings = new ScheduleSettings
        {
            Enabled = true,
            IntervalMinutes = 60,
            NextRunAt = now.AddMinutes(-5)
        };

        ScheduleCalculator.ApplySettings(settings, true, 60, now);

        Assert.That(settings.NextRunAt, Is.EqualTo(now.AddMinutes(60)));
    }

    [Test]
    public void ApplySettings_RejectsInvalidInterval()
    {
        var settings = new ScheduleSettings();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ScheduleCalculator.ApplySettings(settings, true, 0, DateTime.Now));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ScheduleCalculator.ApplySettings(settings, true, 10081, DateTime.Now));
    }

    [Test]
    public void NextAfterRun_AddsIntervalMinutes()
    {
        var now = new DateTime(2026, 12, 17, 19, 0, 0);
        Assert.That(ScheduleCalculator.NextAfterRun(now, 90), Is.EqualTo(now.AddMinutes(90)));
    }
}
