using Microsoft.Extensions.Caching.Memory;

namespace PerfCrime.Api.Crimes;

/// <summary>
/// DE VALSTRIK.  Endpoint: GET /suspects/mystery
///
/// ─── FACILITATOR HINT (verwijder dit blok voor een "blinde" workshop) ─────────
/// Dit endpoint is opzettelijk misleidend en illustreert de talk-boodschap
/// (slide 17): "Caching is geen universele performancefix."
///
/// Wat teams zien: het endpoint haalt "reference data" op en is traag onder load.
/// De intuïtieve fix: "die reference data verandert nooit → gooi er een cache op".
///
/// Waarom caching het symptoom maskeert maar de dader NIET vangt:
///   De echte oorzaak is GetReferenceDataAsync().Result — sync-over-async, precies
///   dezelfde blocking-misdaad als verdachte 2. Onder load blokkeert elke request
///   een thread-pool thread → starvation.
///   • Een cache helpt alleen bij cache-HITS. Bij elke cache-miss (opwarmen, expiry,
///     nieuwe key, hoge concurrency op de eerste hit) blokkeert de .Result nog steeds
///     en keert de starvation terug. Het scorebord laat dan een halve verbetering zien.
///
/// De ECHTE fix (root cause): vervang '.Result' door 'await GetReferenceDataAsync()'.
///   Dan komt de thread vrij tijdens het wachten en verdwijnt de starvation volledig —
///   met of zonder cache. Caching mág daarbovenop, maar is optioneel en niet de dader.
///
/// Scoring: teams die de blocking call wegnemen scoren de "valstrik vermeden"-bonus;
/// teams die alleen cachen lossen het symptoom deels op en scoren lager.
/// ──────────────────────────────────────────────────────────────────────────────
/// </summary>
public static class MysteryCrime
{
    public static void MapMysteryCrime(this IEndpointRouteBuilder app)
    {
        app.MapGet("/suspects/mystery", (IMemoryCache cache) =>
        {
            ReferenceData data = GetReferenceDataAsync().Result;

            return Results.Ok(new { suspect = "mystery", region = data.Region, rate = data.Rate });
        });
    }

    // Simuleert het ophalen van reference data uit een trage bron (config service / DB).
    private static async Task<ReferenceData> GetReferenceDataAsync()
    {
        await Task.Delay(250);
        return new ReferenceData("eu-west", 1.21m);
    }

    private sealed record ReferenceData(string Region, decimal Rate);
}
