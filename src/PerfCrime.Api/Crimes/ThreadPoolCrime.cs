namespace PerfCrime.Api.Crimes;

/// <summary>
/// VERDACHTE 2 — Thread-pool starvation.  Endpoint: GET /suspects/threadpool
/// Dit is de HOOFDDADER voor de live demo (slide 21: zichtbaar, verrassend, herkenbaar).
///
/// ─── FACILITATOR HINT (verwijder dit blok voor een "blinde" workshop) ─────────
/// De misdaad: sync-over-async. De handler roept async werk aan met .Result en
/// blokkeert daarmee een thread-pool thread die alleen maar zit te wáchten.
/// Onder load raken alle threads geblokkeerd; de pool groeit maar ~1-2 threads/sec,
/// dus de wachtrij loopt op en requests stapelen op.
///
/// Symptoom in dotnet-counters:  ThreadPool Queue Length loopt op, CPU LAAG,
/// Request Duration stijgt sterk naarmate de load toeneemt.
/// Patroon uit de talk (slide 14): "Thread pool queue groeit → blocking code / starvation".
///
/// De echte fix: gewoon 'await SlowDependencyAsync()' i.p.v. '.Result'. Geen extra
/// threads, geen Task.Run — de thread komt vrij tijdens het wachten.
/// ──────────────────────────────────────────────────────────────────────────────
/// </summary>
public static class ThreadPoolCrime
{
    public static void MapThreadPoolCrime(this IEndpointRouteBuilder app)
    {
        app.MapGet("/suspects/threadpool", () =>
        {
            // BLOCKING call op async werk -> houdt een thread-pool thread bezet.
            string data = SlowDependencyAsync().Result;
            return Results.Ok(new { suspect = "threadpool", data });
        });
    }

    // Simuleert een trage I/O-dependency (DB, externe API, bestand).
    private static async Task<string> SlowDependencyAsync()
    {
        await Task.Delay(250);
        return "dependency-response";
    }
}
