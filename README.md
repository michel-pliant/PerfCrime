# 🔎 PerfCrime — *The Slow Detective*

> **Performanceproblemen zijn geen mening. Het zijn meetproblemen.**
> Eerst meten → dan begrijpen → dan optimaliseren → daarna opnieuw meten.

Een demo- en workshop-repo bij de talk **"Performance & instrumentation in .NET — De zaak
van de trage applicatie"**. De `PerfCrime.Api` is een ASP.NET Core-app met vier "crime
scenes" (endpoints) die elk een verborgen performance-misdaad bevatten, plus één **valstrik**.
Jij bent detective: identificeer de dader met `dotnet-counters` / `dotnet-trace` en arresteer
'm (fix de code).

Deze repo dient twee doelen:
1. **Live demo** door de spreker — hoofddader is **thread-pool starvation**.
2. **Competitieve workshop** — *Catch the Culprit*, in teams, met een puntensysteem.

> 🕵️ **Deelnemers:** de oplossingen staan **niet** in deze README. Ze zitten (met een korte
> hint) in de crime-bestanden zelf en volledig uitgewerkt in [`FACILITATOR.md`](FACILITATOR.md).
> Wil je een echt "blinde" workshop? De spreker verwijdert de `FACILITATOR HINT`-comments uit
> de `Crimes/*.cs`-bestanden (ze zijn duidelijk gemarkeerd).

---

## De vier verdachten (+ de valstrik)

| Endpoint | Misdaad | Symptoom in `dotnet-counters` |
|----------|---------|-------------------------------|
| `GET /suspects/cpu` | Inefficiënt algoritme (naïeve priemcheck, O(n²)) | CPU ~100%, request rate laag |
| `GET /suspects/threadpool` | `.Result` op async werk (sync-over-async) | Thread Pool Queue loopt op, CPU laag |
| `GET /suspects/memory` | `+=` op string in een loop (allocatie-storm) | Allocation Rate + GC hoog |
| `GET /suspects/database` | N+1 (per item een `await Task.Delay`) | Request Duration hoog, CPU laag |
| `GET /suspects/mystery` | **Valstrik** — lijkt een cache-probleem, is een blocking call | Request Duration hoog onder load |

Neutrale endpoints: `GET /work` (gezonde baseline), `GET /healthz` (liveness),
`GET /` (overzicht). Voor Format A: `GET /case/{id}` (genummerd — diagnose zelf welke verdachte).

---

## Snelstart (Windows / PowerShell)

Vereist: **.NET 8 SDK of hoger** (`dotnet --version`).

```powershell
# 0. Eenmalig: haal de gepinde diagnostics-tools binnen (dotnet-counters + dotnet-trace)
dotnet tool restore

# 1. Start de API (blijft draaien in dit venster)
dotnet run -c Release --project src/PerfCrime.Api
# → luistert op http://localhost:5080

# 2. In een TWEEDE venster: zet een verdachte onder druk
dotnet run -c Release --project tools/PerfCrime.LoadTest -- http://localhost:5080/suspects/threadpool -c 50 -d 30

# 3. In een DERDE venster: meet met dotnet-counters (zie de cheat sheet hieronder)
```

**In VS Code:** druk **F5** voor *PerfCrime API* (met debugger, breakpoints in de
crime-code werken), of kies in het Run-menu **🚀 Alles starten (API + load + scoreboard)**
om de API te starten, load op de threadpool-dader te zetten én het scorebord te openen.
Andere launch-configs: *Load: kies verdachte*, *Benchmark: baseline vastleggen* en
*Benchmark: score t.o.v. baseline*.

Even snel handmatig proberen:

```powershell
curl http://localhost:5080/                      # overzicht
curl http://localhost:5080/suspects/cpu?limit=20000
```

> **WSL / macOS / Linux:** identiek, maar `curl` en paden werken met forward slashes. De
> `dotnet`-commando's zijn hetzelfde.

---

## De cheat sheet — `dotnet-counters` & `dotnet-trace`

De repo **pint deze tools al** in [`.config/dotnet-tools.json`](.config/dotnet-tools.json).
Je hoeft dus niets globaal te installeren — één keer restoren volstaat:

```powershell
dotnet tool restore
```

Daarna roep je ze aan met `dotnet tool run <tool>` (werkt vanuit de repo-map):

```powershell
dotnet tool run dotnet-counters ps
dotnet tool run dotnet-trace collect --process-id <PID>
```

> **Liever de korte `dotnet-counters ps`-vorm** (zoals op de slides)? Installeer ze dan globaal:
> ```powershell
> dotnet tool install --global dotnet-counters
> dotnet tool install --global dotnet-trace
> ```
> De commando's hieronder gebruiken de korte vorm; zet er `dotnet tool run` vóór als je de
> gepinde lokale tools gebruikt.

### Stap 1 — `dotnet-counters` (de rookmelder)

```powershell
# Welke .NET-processen draaien er? Zoek de PID van PerfCrime.Api.
dotnet-counters ps

# Monitor het proces live (runtime-counters: CPU, GC, thread pool, allocaties, ...)
dotnet-counters monitor --process-id <PID>

# Inclusief ASP.NET-request-metrics én onze eigen PerfCrime-meter:
dotnet-counters monitor --process-id <PID> --counters System.Runtime,Microsoft.AspNetCore.Hosting,PerfCrime
```

**Counters lezen — patronen, niet losse getallen** (slide 14):

| Patroon | Verdachte |
|---------|-----------|
| CPU hoog + request rate laag | CPU-bound code |
| CPU laag + latency hoog | wachten op I/O, locks of dependency |
| Thread Pool Queue groeit | blocking code / starvation |
| Allocation Rate hoog + veel GC | memory pressure / object churn |

### Stap 2 — `dotnet-trace` (van "er is rook" naar "daar brandt het")

```powershell
# Verzamel een trace terwijl de app onder load staat; Ctrl-C of wacht tot klaar.
dotnet-trace collect --process-id <PID>
```

Open de `.nettrace` in **Visual Studio**, **PerfView** of **Speedscope**
(https://speedscope.app). Zoek de methode die de tijd/CPU opslokt of de blocking call
die threads bezet houdt.

### Tool map (slide 19)

| Vraag | Tool |
|-------|------|
| Iets voelt traag | `dotnet-counters` |
| Welke code is duur? | `dotnet-trace` / profiler |
| Memory groeit | `dotnet-gcdump` |
| Proces hangt/crasht | `dotnet-dump` |
| Productie-inzicht | OpenTelemetry |
| Containers | `dotnet-monitor` |

> Kies niet de stoerste tool. Kies de tool die je vraag beantwoordt.

---

## Load genereren

**Optie 1 — C# load generator (nul dependencies, aanbevolen op Windows):**

```powershell
dotnet run -c Release --project tools/PerfCrime.LoadTest -- <url> [-c <concurrency>] [-d <seconden>]
# voorbeeld:
dotnet run -c Release --project tools/PerfCrime.LoadTest -- http://localhost:5080/suspects/cpu -c 40 -d 30
```

**Optie 2 — k6 (indien geïnstalleerd):**

```powershell
k6 run k6/load.js                                   # default: /suspects/threadpool, 50 VUs, 30s
$env:PATH_="/suspects/cpu"; $env:VUS="80"; k6 run k6/load.js
```
```bash
PATH_=/suspects/database VUS=80 DURATION=30s k6 run k6/load.js   # WSL/macOS
```

---

## Benchmark & scoring

De benchmark meet **p95-latency** en **throughput** per endpoint en berekent de fix-score:

```
punten = (baseline_p95 − jouw_p95) / baseline_p95 × 100
```

```powershell
# 1) Meet de ONGEFIXTE app en leg de baseline vast (doe dit vóór de workshop):
dotnet run -c Release --project tools/PerfCrime.Benchmark -- --save-baseline

# 2) Team fixt een endpoint → herstart de API → meet opnieuw:
dotnet run -c Release --project tools/PerfCrime.Benchmark
#    → toont per endpoint de score t.o.v. baseline.json + een plak-klare regel voor het scorebord
```

Handige opties: `--endpoint threadpool` (alleen die), `-c 100` (concurrency-override voor
alle endpoints), `-d 8` (meetduur).

> **Concurrency per endpoint.** De benchmark meet elke dader met een eigen concurrency
> (cpu 32 · threadpool 200 · memory 16 · database 64 · mystery 200). Dat is bewust: de
> starvation-daders (`threadpool`, `mystery`) laten hun ware aard alleen zien bij hoge
> concurrency — bij te weinig load maakt de thread pool tijdens het meetvenster genoeg
> threads bij en verdwijnt het symptoom, waardoor een correcte async-fix ~0 punten zou
> scoren. Getest: bij deze defaults scoort de juiste `.Result → await`-fix ~90 punten,
> terwijl ongefixte endpoints rond 0 blijven. Met `-c <n>` overschrijf je de concurrency
> voor álle endpoints (handig om te experimenteren).

---

## Scorebord

Twee manieren, hetzelfde bestand (`scoreboard/scoreboard.html`):

- **Als URL (aanbevolen):** terwijl de API draait, open **http://localhost:5080/scoreboard**.
  De VS Code-launch *PerfCrime API* (en de compound) opent deze automatisch in de browser.
- **Standalone:** **dubbelklik** `scoreboard/scoreboard.html` — geen server nodig.

Teams (of de spreker) voeren scores in; de ranglijst update live. Werkt offline; scores
worden lokaal in de browser bewaard en zijn te exporteren/importeren als JSON.

---

## De workshop — *Catch the Culprit*

De spreker kiest op de dag zelf één van beide formats.

### Format A — Diagnose-race (~20 min)
Elk team krijgt dezelfde draaiende app met een genummerd mystery endpoint (`/case/{id}`). Punten:
- **Correcte diagnose** (juiste resource-categorie): **10 pt**
- **Bewijs** (relevante counter-/trace-screenshot): **5 pt**
- **Root cause** (exacte regel/methode aanwijzen): **10 pt**

### Format B — Fix-race (~40 min)
Elk team krijgt de repo en fixt zoveel mogelijk endpoints. Scoring via de benchmark:
- **Fix werkt** (benchmark verbeterd): tot **~100 pt** volgens de formule
- **Geen regressie elders**: **5 pt**
- **Valstrik vermeden** (echte oorzaak i.p.v. klakkeloos cachen): **bonus +10**

### Puntensysteem (samenvatting)
| Onderdeel | Punten |
|-----------|--------|
| Correcte diagnose | 10 |
| Bewijs (counter/trace) | 5 |
| Root cause (regel/methode) | 10 |
| Fix werkt (benchmark) | 15 (of formule-score) |
| Geen regressie | 5 |
| Valstrik vermeden | bonus |

---

## Projectstructuur

```
PerfCrime.sln
├─ src/PerfCrime.Api/            ASP.NET Core Web API (.NET 8)
│  ├─ Program.cs                 endpoints, metrics-middleware, /case-routing
│  ├─ PerfCrimeMetrics.cs        eigen Meter (System.Diagnostics.Metrics)
│  └─ Crimes/                    één bestand per verdachte (met facilitator-hint)
├─ tools/PerfCrime.LoadTest/     C# HttpClient load generator
├─ tools/PerfCrime.Benchmark/    p95/throughput-meting + scoreberekening
├─ scoreboard/scoreboard.html    standalone live scorebord
├─ k6/load.js                    optioneel k6 load-voorbeeld
├─ README.md                     dit bestand
└─ FACILITATOR.md                oplossingen + valstrik-uitleg (spoilers!)
```

---

*Eerst meten. Dan begrijpen. Dan optimaliseren. Daarna opnieuw meten.*
