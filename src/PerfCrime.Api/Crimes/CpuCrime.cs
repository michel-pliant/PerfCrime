namespace PerfCrime.Api.Crimes;

/// <summary>
/// VERDACHTE 1 — CPU-bound werk.  Endpoint: GET /suspects/cpu
///
/// ─── FACILITATOR HINT (verwijder dit blok voor een "blinde" workshop) ─────────
/// De misdaad: een naïeve priemgetal-telling die élk getal deelt door álle
/// kleinere getallen (O(n²)). Puur synchroon, puur CPU.
///
/// Symptoom in dotnet-counters:  CPU Usage → ~100%, Request Rate laag,
/// Thread Pool Queue blijft laag, Allocation Rate laag.
/// Patroon uit de talk (slide 14): "CPU hoog + request rate laag → CPU-bound code".
///
/// De echte fix: efficiënter algoritme (alleen tot sqrt(n) delen, of een zeef).
/// ──────────────────────────────────────────────────────────────────────────────
/// </summary>
public static class CpuCrime
{
    public static void MapCpuCrime(this IEndpointRouteBuilder app)
    {
        app.MapGet("/suspects/cpu", (int? limit) =>
        {
            int upTo = limit ?? 30_000;
            int primes = CountPrimesTheHardWay(upTo);
            return Results.Ok(new { suspect = "cpu", limit = upTo, primesFound = primes });
        });
    }

    private static int CountPrimesTheHardWay(int upTo)
    {
        int count = 0;
        for (int n = 2; n < upTo; n++)
        {
            bool isPrime = true;
            for (int d = 2; d < n ; d++) // <-- had 'd * d <= n' moeten zijn
            {
                if (n % d == 0)
                {
                    isPrime = false;
                    break;
                }
            }

            if (isPrime)
            {
                count++;
            }
        }

        return count;
    }
}
