namespace PerfCrime.Api.Crimes;

/// <summary>
/// VERDACHTE 4 — N+1 database-toegang.  Endpoint: GET /suspects/database
///
/// ─── FACILITATOR HINT (verwijder dit blok voor een "blinde" workshop) ─────────
/// De misdaad: klassieke N+1. Eerst één "query" voor de lijst met ids, daarna
/// PER item nog een aparte "query" (hier gesimuleerd met await Task.Delay).
/// De calls zijn keurig async (dus GEEN thread-pool starvation), maar ze staan
/// sequentieel achter elkaar → de totale requestduur is de som van alle delays.
///
/// Symptoom in dotnet-counters:  Request Duration hoog, CPU LAAG,
/// Thread Pool Queue laag (alles wacht netjes async op I/O).
/// Patroon uit de talk (slide 14): "CPU laag + latency hoog → wachten op I/O / dependency".
///
/// De echte fix: batchen — haal alle items in één keer op (WHERE id IN (...)),
/// of voer de per-item calls parallel uit met Task.WhenAll i.p.v. sequentieel.
/// ──────────────────────────────────────────────────────────────────────────────
/// </summary>
public static class DatabaseCrime
{
    public static void MapDatabaseCrime(this IEndpointRouteBuilder app)
    {
        app.MapGet("/suspects/database", async (int? items) =>
        {
            int count = items ?? 50;

            // "Query 1": haal de lijst met order-ids op.
            int[] orderIds = await QueryOrderIdsAsync(count);

            var orders = new List<object>(orderIds.Length);
            foreach (int id in orderIds)
            {
                orders.Add(await QueryOrderDetailAsync(id));
            }

            return Results.Ok(new { suspect = "database", itemCount = orders.Count });
        });
    }

    private static async Task<int[]> QueryOrderIdsAsync(int count)
    {
        await Task.Delay(5); // de "lijst"-query
        return Enumerable.Range(1, count).ToArray();
    }

    private static async Task<object> QueryOrderDetailAsync(int id)
    {
        await Task.Delay(10); // round-trip per item
        return new { id, total = id * 42 };
    }
}
