namespace PerfCrime.Api.Crimes;

/// <summary>
/// VERDACHTE 3 — Memory pressure / allocatie-storm.  Endpoint: GET /suspects/memory
///
/// ─── FACILITATOR HINT (verwijder dit blok voor een "blinde" workshop) ─────────
/// De misdaad: een loop die met naïeve string-concatenatie (+=) telkens een nieuwe,
/// steeds grotere string alloceert. Elke += kopieert de hele buffer opnieuw → O(n²)
/// aan tijdelijke allocaties die de GC meteen weer moet opruimen.
///
/// Symptoom in dotnet-counters:  Allocation Rate hoog, Gen 0 GC Count loopt hard op,
/// GC Heap Size schommelt/stijgt, CPU deels bezet met GC.
/// Patroon uit de talk (slide 14): "Allocaties hoog + veel GC → memory pressure / object churn".
///
/// De echte fix: StringBuilder (of string.Create / gepoolde buffers) — één buffer die
/// meegroeit i.p.v. bij elke rij de hele string opnieuw kopiëren.
/// ──────────────────────────────────────────────────────────────────────────────
/// </summary>
public static class MemoryCrime
{
    public static void MapMemoryCrime(this IEndpointRouteBuilder app)
    {
        app.MapGet("/suspects/memory", (int? rows) =>
        {
            int count = rows ?? 3_000;
            long chars = BuildReportTheWastefulWay(count);
            return Results.Ok(new { suspect = "memory", rows = count, reportLength = chars });
        });
    }

    private static long BuildReportTheWastefulWay(int rows)
    {
        string report = string.Empty;

        for (int i = 0; i < rows; i++)
        {
            report += $"row {i}: {new string('x', 200)}\n"; // <-- had StringBuilder moeten zijn
        }

        return report.Length;
    }
}
