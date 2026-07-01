using System.Diagnostics;
using System.Text.Json;

namespace PerfCrime.Benchmark;

// ─────────────────────────────────────────────────────────────────────────────
// PerfCrime benchmark — meet p95-latency en throughput per endpoint en berekent
// de score volgens de formule uit CONTEXT.md:
//
//     Punten = (baseline_p95 - jouw_p95) / baseline_p95 × 100
//
// Workflow:
//   1) Meet de ONGEFIXTE app en sla de baseline op:
//        dotnet run -c Release --project tools/PerfCrime.Benchmark -- --save-baseline
//   2) Fix een endpoint, herstart de app, en meet opnieuw:
//        dotnet run -c Release --project tools/PerfCrime.Benchmark
//      → toont per endpoint de score t.o.v. baseline.json.
//
// Opties:
//   --url <base>          base-URL           (default http://localhost:5080)
//   --endpoint <name>     alleen dit endpoint (cpu|threadpool|memory|database|mystery)
//   -c, --concurrency N   parallelle clients — OVERSCHRIJFT de per-endpoint default voor alle
//                         endpoints (default: per-endpoint, zie hieronder)
//   -d, --duration N      meetduur in sec.   (default 8)
//   --save-baseline       schrijf resultaten naar baseline.json
//   --baseline <path>     pad naar baseline  (default baseline.json naast de exe/cwd)
//
// LET OP: elk endpoint heeft een eigen default-concurrency. Starvation-daders
// (threadpool, mystery) worden bij hoge concurrency gemeten, want anders kan de
// thread-pool tijdens het meetvenster genoeg threads bijmaken en verdwijnt het
// symptoom — dan zou een correcte async-fix ~0 punten scoren. CPU/memory-daders
// worden juist bij lagere concurrency gemeten.
// ─────────────────────────────────────────────────────────────────────────────

public class Program
{
    public static async Task<int> Main(string[] args)
    {
        string baseUrl = StrOpt(args, "--url", "http://localhost:5080").TrimEnd('/');
        bool concurrencyOverridden = args.Contains("-c") || args.Contains("--concurrency");
        int concurrencyOverride = IntOpt(args, "-c", "--concurrency", 0);
        int durationSec = IntOpt(args, "-d", "--duration", 8);
        bool saveBaseline = args.Contains("--save-baseline");
        string baselinePath = StrOpt(args, "--baseline", "baseline.json");
        string? only = StrOpt(args, "--endpoint", "");

        // Per-endpoint default-concurrency (zie de opmerking hierboven).
        var targets = new (string Name, string Path, int Conc)[]
        {
            ("cpu",        "/suspects/cpu?limit=20000",  32),
            ("threadpool", "/suspects/threadpool",      200),
            ("memory",     "/suspects/memory?rows=1500", 16),
            ("database",   "/suspects/database?items=40", 64),
            ("mystery",    "/suspects/mystery",         200),
        };
        if (!string.IsNullOrWhiteSpace(only))
        {
            targets = targets.Where(t => t.Name.Equals(only, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (targets.Length == 0)
            {
                Console.Error.WriteLine($"Onbekend endpoint '{only}'. Kies uit: cpu, threadpool, memory, database, mystery.");
                return 1;
            }
        }

        Dictionary<string, Result>? baseline = LoadBaseline(baselinePath);

        int EffectiveConc(int targetConc) => concurrencyOverridden ? concurrencyOverride : targetConc;
        int maxConc = targets.Max(t => EffectiveConc(t.Conc));

        Console.WriteLine("PerfCrime benchmark");
        Console.WriteLine($"  base-url    : {baseUrl}");
        Console.WriteLine($"  concurrency : {(concurrencyOverridden ? concurrencyOverride.ToString() : "per-endpoint (cpu 32, threadpool 200, memory 16, database 64, mystery 200)")}");
        Console.WriteLine($"  duration    : {durationSec}s per endpoint (+2s warmup)");
        Console.WriteLine($"  baseline    : {(baseline is null ? "(geen — draai met --save-baseline)" : baselinePath)}");
        Console.WriteLine();

        using var handler = new SocketsHttpHandler
        {
            MaxConnectionsPerServer = Math.Max(maxConc, 100),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(100) };

        // Snelle bereikbaarheidscheck.
        try
        {
            using var ping = await http.GetAsync($"{baseUrl}/healthz");
            ping.EnsureSuccessStatusCode();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Kan de API niet bereiken op {baseUrl} ({ex.Message}).");
            Console.Error.WriteLine("Draait de app? Start met:  dotnet run -c Release --project src/PerfCrime.Api");
            return 1;
        }

        var results = new Dictionary<string, Result>();
        foreach (var (name, path, conc) in targets)
        {
            int c = EffectiveConc(conc);
            Console.Write($"  meten: {name,-11} (c={c,3}) ... ");
            Result r = await MeasureAsync(http, $"{baseUrl}{path}", c, durationSec);
            results[name] = r;
            Console.WriteLine($"p95={r.P95Ms,8:F1} ms   throughput={r.Throughput,7:F1} req/s   (n={r.Count}, errors={r.Errors})");
        }

        Console.WriteLine();
        PrintTable(results, baseline);

        if (saveBaseline)
        {
            SaveBaseline(baselinePath, results);
            Console.WriteLine();
            Console.WriteLine($"Baseline opgeslagen in {Path.GetFullPath(baselinePath)}.");
        }

        Console.WriteLine();
        Console.WriteLine("Plak-klaar voor scoreboard.html (endpoint,p95_ms,throughput):");
        foreach (var (name, r) in results.OrderBy(kv => kv.Key))
        {
            Console.WriteLine($"  {name},{r.P95Ms:F1},{r.Throughput:F1}");
        }

        return 0;
    }

    // ── Meting ───────────────────────────────────────────────────────────────────
    static async Task<Result> MeasureAsync(HttpClient http, string url, int concurrency, int durationSec)
    {
        // Warmup (2s) — telt niet mee.
        using (var warmupCts = new CancellationTokenSource(TimeSpan.FromSeconds(2)))
        {
            var warm = Enumerable.Range(0, concurrency)
                .Select(_ => HammerAsync(http, url, warmupCts.Token, null))
                .ToArray();
            await Task.WhenAll(warm);
        }

        var latencies = new List<double>(capacity: 4096);
        var latLock = new object();
        long errors = 0;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(durationSec));
        var sw = Stopwatch.StartNew();

        async Task Worker()
        {
            var local = new List<double>(256);
            while (!cts.IsCancellationRequested)
            {
                long start = Stopwatch.GetTimestamp();
                try
                {
                    using var resp = await http.GetAsync(url, cts.Token);
                    _ = await resp.Content.ReadAsByteArrayAsync(cts.Token);
                    double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    if (resp.IsSuccessStatusCode) local.Add(ms);
                    else Interlocked.Increment(ref errors);
                }
                catch (OperationCanceledException) { break; }
                catch { Interlocked.Increment(ref errors); }
            }
            lock (latLock) latencies.AddRange(local);
        }

        var workers = Enumerable.Range(0, concurrency).Select(_ => Worker()).ToArray();
        await Task.WhenAll(workers);
        sw.Stop();

        latencies.Sort();
        return new Result
        {
            Count = latencies.Count,
            Errors = errors,
            P50Ms = Percentile(latencies, 50),
            P95Ms = Percentile(latencies, 95),
            P99Ms = Percentile(latencies, 99),
            Throughput = latencies.Count / Math.Max(sw.Elapsed.TotalSeconds, 0.001),
        };
    }

    static async Task HammerAsync(HttpClient http, string url, CancellationToken ct, object? _)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var resp = await http.GetAsync(url, ct);
                _ = await resp.Content.ReadAsByteArrayAsync(ct);
            }
            catch (OperationCanceledException) { break; }
            catch { /* warmup: negeer */ }
        }
    }

    static double Percentile(List<double> sorted, double p)
    {
        if (sorted.Count == 0) return 0;
        double rank = (p / 100.0) * (sorted.Count - 1);
        int lo = (int)Math.Floor(rank);
        int hi = (int)Math.Ceiling(rank);
        if (lo == hi) return sorted[lo];
        double frac = rank - lo;
        return sorted[lo] + (sorted[hi] - sorted[lo]) * frac;
    }

    // ── Output ─────────────────────────────────────────────────────────────────────
    static void PrintTable(Dictionary<string, Result> results, Dictionary<string, Result>? baseline)
    {
        Console.WriteLine("  endpoint      p50 (ms)    p95 (ms)    p99 (ms)   req/s     score");
        Console.WriteLine("  ─────────────────────────────────────────────────────────────────────");
        foreach (var (name, r) in results.OrderBy(kv => kv.Key))
        {
            string score = "—";
            if (baseline is not null && baseline.TryGetValue(name, out var b) && b.P95Ms > 0)
            {
                double pts = (b.P95Ms - r.P95Ms) / b.P95Ms * 100.0;
                score = $"{pts,+6:F1}";
            }
            Console.WriteLine($"  {name,-11} {r.P50Ms,9:F1}  {r.P95Ms,10:F1}  {r.P99Ms,10:F1}  {r.Throughput,7:F1}   {score}");
        }
        if (baseline is not null)
        {
            Console.WriteLine();
            Console.WriteLine("  score = (baseline_p95 - jouw_p95) / baseline_p95 × 100   (hoger = betere fix)");
        }
    }

    // ── Baseline I/O ─────────────────────────────────────────────────────────────
    static Dictionary<string, Result>? LoadBaseline(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<Dictionary<string, Result>>(json);
        }
        catch { return null; }
    }

    static void SaveBaseline(string path, Dictionary<string, Result> results)
    {
        string json = JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }

    static int IntOpt(string[] args, string shortName, string longName, int fallback)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == shortName || args[i] == longName)
            {
                return int.TryParse(args[i + 1], out int v) ? v : fallback;
            }
        }
        return fallback;
    }

    static string StrOpt(string[] args, string name, string fallback)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name) return args[i + 1];
        }
        return fallback;
    }
}

// DTO — public zodat System.Text.Json 'm probleemloos (de)serialiseert.
public sealed class Result
{
    public int Count { get; set; }
    public long Errors { get; set; }
    public double P50Ms { get; set; }
    public double P95Ms { get; set; }
    public double P99Ms { get; set; }
    public double Throughput { get; set; }
}
