# CONTEXT — PerfCrime startrepo ("The Slow Detective")

> Dit bestand is een briefing voor Claude Code. Lees dit volledig, lees daarna
> de meegeleverde presentatie (`*.pptx`) voor de exacte sprekersnotities, en bouw
> vervolgens de startrepo zoals hieronder beschreven.

## Wat we bouwen

Een demo- en workshop-repo voor een meetup-talk getiteld **"Performance & instrumentation
in .NET — De zaak van de trage applicatie"** (~90 min). De talk draait om de boodschap:

> Performanceproblemen zijn geen mening. Het zijn meetproblemen.
> Eerst meten → dan begrijpen → dan optimaliseren → daarna opnieuw meten.

De hoofddemo gebruikt `dotnet-counters`, met optioneel vervolg `dotnet-trace`.

De repo dient twee doelen:
1. **Live demo** door de spreker (thread-pool starvation als hoofddader).
2. **Competitieve workshop-opdracht** voor het publiek, in teams, met een puntensysteem.

> **Belangrijk:** de meegeleverde `.pptx` bevat de volledige sprekersnotities
> (secties 0 t/m 9 + cheat sheet + "demo-dader kiezen"). Lees die uit en zorg dat
> endpoints, README en de valstrik daar 1-op-1 op aansluiten. Gebruik de exacte
> `dotnet-counters` / `dotnet-trace`-commando's uit de cheat sheet in de README.

## Concept: PerfCrime API

Een ASP.NET Core Web API met meerdere "crime scenes" (endpoints), elk met een
verborgen performance-misdaad. Deelnemers zijn detectives die met `dotnet-counters`
en `dotnet-trace` de dader identificeren én arresteren (fixen).

### De vier verdachten

| Endpoint | Misdaad | Symptoom in counters |
|----------|---------|----------------------|
| `GET /suspects/cpu` | Inefficiënt algoritme (bijv. domme priemgetal-check of dubbele JSON-serialisatie) | CPU 100%, request rate laag |
| `GET /suspects/threadpool` | `.Result` / `Thread.Sleep` in async pad | Thread Pool Queue Length loopt op, CPU laag |
| `GET /suspects/memory` | Loop die grote strings/objecten alloceert | Allocation Rate + GC Heap Size hoog |
| `GET /suspects/database` | N+1 (gesimuleerd met `Task.Delay` per item) | Request Duration hoog, CPU laag |

Voor de **live demo** is de hoofddader **thread-pool starvation** — zichtbaar,
verrassend en herkenbaar voor .NET-developers (zoals de presentatie zelf aanraadt).

### De valstrik (belangrijk — sluit aan bij de talk)

Bouw één endpoint waar het intuïtieve antwoord (cache toevoegen) NIET de beste fix is —
de echte oorzaak is een `.Result` / blocking call erachter. Teams die klakkeloos cachen
lossen het symptoom deels op maar missen de root cause en scoren lager dan teams die de
echte blocking-oorzaak vinden. Dit illustreert de talk-boodschap "caching is geen
universele performancefix".

## Competitieve opdracht: "Catch the Culprit"

Twee formats (bouw ondersteuning voor beide; de spreker kiest op de dag zelf):

**Format A — Diagnose-race (~20 min).** Elk team krijgt dezelfde draaiende app met een
genummerd "mystery endpoint". Ze moeten: (1) de juiste verdachte identificeren — punten
voor correcte diagnose; (2) bewijs leveren (screenshot counters/trace) — bonuspunten;
(3) de regel code aanwijzen die de dader is — punten.

**Format B — Fix-race (~40 min).** Elk team krijgt de repo en fixt zoveel mogelijk
endpoints. Scoring via een automatische benchmark:

```
Punten = (baseline_duration - jouw_duration) / baseline_duration × 100
```

Een benchmark-script draait na afloop tegen elke fork/fix en zet p95-latency en
throughput op een scorebord.

### Puntensysteem

- Correcte diagnose (juiste resource-categorie): **10 pt**
- Bewijs (relevante counter/trace-screenshot): **5 pt**
- Root cause (exacte regel/methode): **10 pt**
- Fix werkt (benchmark verbeterd): **15 pt**
- Geen regressie elders: **5 pt**
- Valstrik vermeden (echte oorzaak i.p.v. klakkeloos cachen): **bonus**

## Onderdelen die gebouwd moeten worden

1. **PerfCrime API** — ASP.NET Core (.NET 8), de vier crime-endpoints + de valstrik.
   Elke "misdaad" in een eigen, goed leesbaar bestand met een korte comment die uitlegt
   wat de dader is (handig voor de spreker; teams krijgen evt. een versie zonder hints).
   Overweeg een `/healthz` en een neutrale `/work`-endpoint zoals in de notities (sectie 3).
   Gebruik `System.Diagnostics.Metrics` (Meter/counters/histograms) voor eigen metrics,
   zoals de talk in sectie 8 aanraadt, zodat request rate/duration in `dotnet-counters`
   zichtbaar zijn.

2. **Load-script** — om endpoints onder druk te zetten. VOORKEUR NOG TE BEVESTIGEN:
   - Optie 1: k6-script.
   - Optie 2: simpele C# `HttpClient`-loop (geen extra install, past bij Windows-omgeving).
   Bouw bij twijfel de C#-loop (nul dependencies) én laat een k6-voorbeeld in de README zien.

3. **Scorebord** — teams voeren p95/throughput in en zien een live ranking.
   VOORKEUR NOG TE BEVESTIGEN: losse static HTML-pagina óf geïntegreerd in de API.
   Bouw bij twijfel een standalone `scoreboard.html` (geen build nodig, dubbelklikken werkt).
   LET OP: geen localStorage/sessionStorage als het een artifact-achtige context is; in een
   echte lokale HTML-pagina mag browseropslag wél. Houd het simpel en offline-bruikbaar.

4. **Benchmark-script** — meet p95-latency en throughput per endpoint vóór en ná de fix,
   berekent de score volgens de formule hierboven. Output makkelijk over te tikken/plakken
   in het scorebord.

5. **README** — Windows-vriendelijk (primaire werkomgeving is Windows/PowerShell, soms
   WSL/Mac). Bevat: hoe te bouwen/draaien, de `dotnet-counters ps` / `monitor` /
   `dotnet-trace collect` commando's uit de presentatie-cheat sheet, de spelregels van beide
   formats, en het puntensysteem. Voeg een aparte `FACILITATOR.md` toe met de oplossingen
   (welke dader waar zit, wat de juiste fix is, en de valstrik-uitleg) zodat de spreker die
   apart kan houden van de deelnemers.

## Omgeving / voorkeuren

- Primair Windows + PowerShell. Houd commando's PowerShell-vriendelijk; noem waar nodig
  het bash-equivalent voor WSL/Mac.
- .NET 8 (of hoger). C# / .NET is de comfortzone.
- Houd de "misdaden" duidelijk en geïsoleerd zodat ze los te diagnosticeren en te fixen zijn.
- Zorg dat het geheel `dotnet run` en klaar is — minimale setup-frictie voor deelnemers.

## Openstaande keuzes (vraag de spreker of kies de default)

1. Load-script: k6 of C# HttpClient-loop? (default: C#-loop + k6-voorbeeld in README)
2. Scorebord: standalone HTML of in de API? (default: standalone `scoreboard.html`)
3. Deelnemers-repo mét of zónder hint-comments bij de daders? (default: twee varianten,
   of één repo met de hints in `FACILITATOR.md` i.p.v. in de code)