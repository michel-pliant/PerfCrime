using System.Diagnostics.Metrics;

namespace PerfCrime.Api;

/// <summary>
/// Eigen metrics via <see cref="System.Diagnostics.Metrics"/> (Meter + Counter + Histogram),
/// zoals de talk in sectie 8 ("Van demo naar productie") aanraadt.
///
/// Deze meter is zichtbaar in dotnet-counters met:
///   dotnet-counters monitor --process-id &lt;PID&gt; --counters PerfCrime
///
/// Zo zie je request-rate en request-duur per verdachte live oplopen wanneer de
/// load-generator erop los gaat — de "rookmelder" uit de talk.
/// </summary>
public sealed class PerfCrimeMetrics
{
    public const string MeterName = "PerfCrime";

    private readonly Counter<long> _requests;
    private readonly Histogram<double> _duration;

    public PerfCrimeMetrics(IMeterFactory meterFactory)
    {
        Meter meter = meterFactory.Create(MeterName);

        _requests = meter.CreateCounter<long>(
            "perfcrime.requests",
            unit: "{request}",
            description: "Aantal afgehandelde requests per verdachte.");

        _duration = meter.CreateHistogram<double>(
            "perfcrime.request.duration",
            unit: "ms",
            description: "Requestduur per verdachte (ms).");
    }

    public void Record(string suspect, double elapsedMs)
    {
        var tag = new KeyValuePair<string, object?>("suspect", suspect);
        _requests.Add(1, tag);
        _duration.Record(elapsedMs, tag);
    }
}
