using System.Diagnostics;
using PerfCrime.Api.Crimes;

namespace PerfCrime.Api;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Eigen metrics (Meter/Counter/Histogram) — zichtbaar in dotnet-counters onder "PerfCrime".
        builder.Services.AddSingleton<PerfCrimeMetrics>();

        // Nodig voor de valstrik (teams die willen cachen).
        builder.Services.AddMemoryCache();

        var app = builder.Build();

        // ── Timing-middleware: meet elke request en publiceert 'm op de PerfCrime-meter ──
        app.Use(async (context, next) =>
        {
            long start = Stopwatch.GetTimestamp();
            try
            {
                await next();
            }
            finally
            {
                double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                var metrics = context.RequestServices.GetRequiredService<PerfCrimeMetrics>();
                string suspect = SuspectLabel(context.Request.Path);
                metrics.Record(suspect, ms);
            }
        });

        // ── Neutrale endpoints ──────────────────────────────────────────────────────────

        // Liveness/health — handig om te checken dat de app leeft zonder een misdaad te triggeren.
        app.MapGet("/healthz", () => Results.Ok(new { status = "alive" }));

        // "Normaal gedrag" (slide 12: GET /work). Snel en gezond, zodat je in dotnet-counters
        // ziet hoe een gezonde baseline eruitziet vóórdat je een verdachte onder load zet.
        app.MapGet("/work", async () =>
        {
            await Task.Delay(5);
            return Results.Ok(new { status = "ok", note = "healthy baseline endpoint" });
        });

        // Overzicht van alle crime scenes.
        app.MapGet("/", () => Results.Ok(new
        {
            name = "PerfCrime API — The Slow Detective",
            message = "Performanceproblemen zijn geen mening. Het zijn meetproblemen.",
            suspects = new[]
            {
                "GET /suspects/cpu",
                "GET /suspects/threadpool",
                "GET /suspects/memory",
                "GET /suspects/database",
                "GET /suspects/mystery"
            },
            formatA = "GET /case/{id}  (genummerd mystery endpoint — diagnose zelf welke verdachte)",
            neutral = new[] { "GET /work", "GET /healthz" },
            scoreboard = "GET /scoreboard  (live scorebord in de browser)"
        }));

        // ── Scorebord ────────────────────────────────────────────────────────────────────
        // Het scorebord is één standalone HTML-bestand (scoreboard/scoreboard.html) dat je ook
        // los kunt dubbelklikken. We serveren datzelfde bestand hier zodat het als échte URL
        // bereikbaar is (http://localhost:5080/scoreboard) — betrouwbaarder dan een lokaal
        // file:// pad en werkt ook via WSL/remote. Eén bron, geen kopie.
        string? scoreboardFile = ScoreboardPath.Locate(app.Environment.ContentRootPath);
        app.MapGet("/scoreboard", () => scoreboardFile is not null && File.Exists(scoreboardFile)
            ? Results.File(scoreboardFile, "text/html; charset=utf-8")
            : Results.NotFound(new { error = "scoreboard.html niet gevonden naast de repo." }));

        // ── De vier verdachten + de valstrik ─────────────────────────────────────────────
        app.MapCpuCrime();
        app.MapThreadPoolCrime();
        app.MapMemoryCrime();
        app.MapDatabaseCrime();
        app.MapMysteryCrime();

        // ── Format A: genummerde "mystery endpoints" ─────────────────────────────────────
        // Elk casenummer stuurt intern door naar één verdachte. De mapping staat in
        // FACILITATOR.md, niet hier zichtbaar voor deelnemers die alleen de URL krijgen.
        app.MapGet("/case/{id:int}", (int id) =>
        {
            string? target = CaseRouting.Map.GetValueOrDefault(id);
            if (target is null)
            {
                return Results.NotFound(new { error = $"Onbekende case {id}. Beschikbaar: 1..{CaseRouting.Map.Count}." });
            }

            // 307: dezelfde methode/GET, transparant voor load- en benchmark-tools.
            return Results.Redirect($"/suspects/{target}", permanent: false, preserveMethod: true);
        });

        app.Run();
    }

    // Normaliseert een pad naar een korte label voor de metrics-tag.
    private static string SuspectLabel(PathString path)
    {
        string p = path.Value ?? "/";
        if (p.StartsWith("/suspects/", StringComparison.OrdinalIgnoreCase))
        {
            return p["/suspects/".Length..].Trim('/').ToLowerInvariant();
        }

        if (p.StartsWith("/case/", StringComparison.OrdinalIgnoreCase))
        {
            return "case";
        }

        return p.Trim('/').ToLowerInvariant() is { Length: > 0 } label ? label : "root";
    }
}

// Zoekt scoreboard/scoreboard.html op door vanaf de content-root omhoog te lopen
// tot de solution-root. Zo werkt het ongeacht of je via 'dotnet run' of de VS Code
// launch (met een andere cwd) start.
internal static class ScoreboardPath
{
    public static string? Locate(string contentRoot)
    {
        for (var dir = new DirectoryInfo(contentRoot); dir is not null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "scoreboard", "scoreboard.html");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }
        return null;
    }
}

// De case→verdachte mapping voor Format A. Bewust hier onderaan en verder
// gedocumenteerd in FACILITATOR.md.
internal static class CaseRouting
{
    public static readonly IReadOnlyDictionary<int, string> Map = new Dictionary<int, string>
    {
        [1] = "memory",
        [2] = "database",
        [3] = "cpu",
        [4] = "mystery",
        [5] = "threadpool",
    };
}
