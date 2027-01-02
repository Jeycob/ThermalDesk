using ThermalDesk.Core;

namespace ThermalDesk.App;

// Pictures in the gallery show real readings. Only what is missing (no sensor,
// no history yet) is filled in, so that every layout can be judged at once.
internal static class SampleTelemetry
{
    private static readonly WidgetSource[] Sources = Enum.GetValues<WidgetSource>();
    internal static Telemetry Complete(Telemetry t)
    {
        t = t with
        {
            RenderTime = t.RenderTime ?? DateTimeOffset.Now, CpuTemperature = t.CpuTemperature ?? 58, GpuTemperature = t.GpuTemperature ?? 49, CpuLoad = t.CpuLoad ?? 34, GpuLoad = t.GpuLoad ?? 62,
            MemoryUsedPercent = t.MemoryUsedPercent ?? 46, CpuPowerWatts = t.CpuPowerWatts ?? 88, GpuPowerWatts = t.GpuPowerWatts ?? 164, EstimatedTotalPowerWatts = t.EstimatedTotalPowerWatts ?? 324
        };
        // A stale sample would cover every picture with the same warning.
        t = t with { Time = t.PresentationTime };
        if (t.History.Points.Count >= 24) return t;
        var points = new List<HistoryPoint>();
        for (int i = 180; i >= 0; i--)
        {
            var values = new double?[Sources.Length + 8]; double wave = .6 * Math.Sin(i / 17d) + .3 * Math.Sin(i / 6.3) + .1 * Math.Sin(i / 2.1);
            foreach (var source in Sources) if (WidgetLayout.NumericValue(source, t) is { } now) values[(int)source] = i == 0 ? now : Math.Max(0, now + wave * Math.Max(3, now * .12) * Math.Min(1, i / 12d));
            points.Add(new(t.PresentationTime.AddSeconds(-5 * i), values));
        }
        return t with { History = new(1, points, 20) };
    }
}
