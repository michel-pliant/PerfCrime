using System.Diagnostics;

namespace PerfCrime.LoadTest;

// ─────────────────────────────────────────────────────────────────────────────
// PerfCrime load generator — zet één endpoint onder druk terwijl je dotnet-counters
// bekijkt. Nul dependencies: alleen HttpClient.
//
// Gebruik (PowerShell):
//   dotnet run --project tools/PerfCrime.LoadTest -- http://localhost:5080/suspects/threadpool
//   dotnet run --project tools/PerfCrime.LoadTest -- http://localhost:5080/suspects/cpu -c 50 -d 30
//
// Opties:
//   -c, --concurrency  aantal parallelle "gebruikers"      (default 50)
//   -d, --duration     duur in seconden                    (default 20)
// ─────────────────────────────────────────────────────────────────────────────

public class Program
{
    public static async Task Main(string[] args)
    {
        string url = args.FirstOrDefault(a => !a.StartsWith('-')) ?? "http://localhost:5080/suspects/threadpool";
        int concurrency = IntOpt(args, "-c", "--concurrency", 50);
        int durationSec = IntOpt(args, "-d", "--duration", 20);

        Console.WriteLine($"PerfCrime load generator");
        Console.WriteLine($"  target      : {url}");
        Console.WriteLine($"  concurrency : {concurrency}");
        Console.WriteLine($"  duration    : {durationSec}s");
        Console.WriteLine($"  tip         : draai hiernaast  dotnet-counters monitor --process-id <PID van PerfCrime.Api>");
        Console.WriteLine();

        using var handler = new SocketsHttpHandler
        {
            MaxConnectionsPerServer = Math.Max(concurrency, 100),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(100) };

        long completed = 0;
        long failed = 0;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(durationSec));
        var sw = Stopwatch.StartNew();

        // Live tellertje in de console.
        var reporter = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                try { await Task.Delay(1000, cts.Token); } catch { break; }
                Console.Write($"\r  requests: {Interlocked.Read(ref completed),8}   failed: {Interlocked.Read(ref failed),5}   ({sw.Elapsed.TotalSeconds:F0}s)   ");
            }
        });

        async Task Worker()
        {
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    using var resp = await http.GetAsync(url, cts.Token);
                    _ = await resp.Content.ReadAsByteArrayAsync(cts.Token);
                    if (resp.IsSuccessStatusCode) Interlocked.Increment(ref completed);
                    else Interlocked.Increment(ref failed);
                }
                catch (OperationCanceledException) { break; }
                catch { Interlocked.Increment(ref failed); }
            }
        }

        var workers = Enumerable.Range(0, concurrency).Select(_ => Worker()).ToArray();
        await Task.WhenAll(workers);
        sw.Stop();
        try { await reporter; } catch { /* ignore */ }

        long total = Interlocked.Read(ref completed);
        Console.WriteLine();
        Console.WriteLine();
        Console.WriteLine($"Klaar. {total} succesvolle requests, {Interlocked.Read(ref failed)} mislukt in {sw.Elapsed.TotalSeconds:F1}s.");
        Console.WriteLine($"Ruwe throughput: {total / Math.Max(sw.Elapsed.TotalSeconds, 0.001):F1} req/s (voor nette p95-metingen: gebruik het Benchmark-project).");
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
}
