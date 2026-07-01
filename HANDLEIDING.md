Deelnemershandleiding — *Catch the Culprit*

> **Eerst meten → dan begrijpen → dan optimaliseren → daarna opnieuw meten.**

Deze handleiding neemt je stap voor stap mee door de workshop: welke commando's je uitvoert,
in welk venster, en **waar je moet kijken** om de dader te betrappen. De oplossingen staan hier
bewust **niet** in — dat is jouw werk als detective. (Een korte hint zit in elk crime-bestand;
zie [Stap 6](#stap-6--de-verdachte-arresteren-fix--alleen-format-b).)

**Wat je nodig hebt:**
- **.NET 8 SDK of hoger** — controleer met `dotnet --version`.
- Een terminal **PowerShell** .
- 3 terminalvensters naast elkaar. Alle commando's draai je **vanuit de repo-map**.

---

## Overzicht: het "crime scene"

De app `PerfCrime.Api` draait op **http://localhost:5080** en heeft vijf verdachte endpoints.
Elk verbergt één performance-misdaad. Eén ervan is een **valstrik**.

| Endpoint | Categorie (raad je zelf) |
|----------|--------------------------|
| `GET /suspects/cpu` | ? |
| `GET /suspects/threadpool` | ? |
| `GET /suspects/memory` | ? |
| `GET /suspects/database` | ? |
| `GET /suspects/mystery` | ? (let op: valstrik) |

Neutrale endpoints om mee te vergelijken:
- `GET /work` — een **gezonde** baseline (snel, geen misdaad).
- `GET /healthz` — leeft de app? (`{ "status": "alive" }`)
- `GET /` — overzicht van alle endpoints.


---

## Stap 0 — Eenmalige voorbereiding

Draai dit één keer, vanuit de repo-map:

```powershell
# Diagnostics-tools binnenhalen (dotnet-counters + dotnet-trace zijn gepind in de repo).
dotnet tool restore

# De hele solution bouwen (vangt fouten vroeg af).
dotnet build -c Release

```

> De tools zijn **lokaal** gepind — je hoeft niks globaal te installeren. Je roept ze aan met
> `dotnet tool run <tool>` (zie Stap 3). Wil je liever de korte vorm `dotnet-counters ...`
> (zoals op de slides)? Installeer ze dan globaal:
> ```powershell
> dotnet tool install --global dotnet-counters
> dotnet tool install --global dotnet-trace
> ```
> In deze handleiding gebruik ik de **lokale** vorm (`dotnet tool run ...`). Heb je globaal
> geïnstalleerd, laat dan `dotnet tool run` gewoon weg.

---


## Stap 1 — Start de app (venster 1)

```powershell
dotnet run -c Release --project src/PerfCrime.Api
```

- De app luistert nu op **http://localhost:5080**. Laat dit venster open staan.
- Snelle check in een browser: `curl http://localhost:5080/healthz` → `{"status":"alive"}`.

---

## Stap 2 - Maak een Baseline

```powershell
dotnet run -c Release --project tools/PerfCrime.Benchmark --save-baseline
```

## Stap 3 — Meet met `dotnet-counters` (venster 2) — de rookmelder

Start de live monitor. Doe dit **vóór** je load erop zet, zodat je de app eerst in rust ziet:

```powershell
# Runtime-counters: CPU, GC, thread pool, allocaties, ...
dotnet tool run dotnet-counters monitor --name PerfCrime.Api
```

Wil je ook de **ASP.NET request-metrics** én onze eigen **PerfCrime**-meter zien:

```powershell
dotnet tool run dotnet-counters monitor --name PerfCrime.Api --counters System.Runtime,Microsoft.AspNetCore.Hosting,PerfCrime
```

**Waar kijk je naar?** Niet naar losse getallen, maar naar het **patroon** terwijl je in
Stap 4 load erop zet:

| Wat je ziet | Waar het naar wijst |
|-------------|---------------------|
| CPU hoog (~100%) + request rate laag | CPU-bound code |
| CPU **laag** + latency hoog | wachten op I/O, locks of een dependency |
| **Thread Pool Queue Length** groeit | blocking code / thread-pool starvation |
| **Allocation Rate** hoog + veel **Gen 0 GC** | memory pressure / object churn |

> Dit is het hart van de opdracht: de counter-**patronen** vertellen je in welke categorie de
> dader zit. Noteer wat je ziet — een screenshot hiervan is in Format A je "bewijs" (5 pt).

---

## Stap 4 — Zet een verdachte onder druk (venster 3) — load genereren

Zonder load laat een dader zich vaak niet zien. Zet er dus flink load op met de meegeleverde
load-generator (geen extra installatie nodig):

```powershell
dotnet run -c Release --project tools/PerfCrime.LoadTest -- <url> [-c <concurrency>] [-d <seconden>]
```

- `<url>` — het endpoint dat je verdenkt, bv. `http://localhost:5080/suspects/threadpool`
- `-c` — aantal parallelle "gebruikers" (default 50)
- `-d` — duur in seconden (default 20)

Voorbeelden:

```powershell
# Thread-pool verdachte flink onder druk (starvation zie je pas bij hoge concurrency):
dotnet run -c Release --project tools/PerfCrime.LoadTest -- "http://localhost:5080/suspects/threadpool" -c 200 -d 30

# CPU-verdachte:
dotnet run -c Release --project tools/PerfCrime.LoadTest -- "http://localhost:5080/suspects/cpu?limit=20000" -c 200 -d 30

# Memory-verdachte:
dotnet run -c Release --project tools/PerfCrime.LoadTest -- "http://localhost:5080/suspects/memory?rows=1500" -c 16 -d 30

# Database-verdachte:
dotnet run -c Release --project tools/PerfCrime.LoadTest -- "http://localhost:5080/suspects/database?items=40" -c 64 -d 30

# Mystery-verdachte:
dotnet run -c Release --project tools/PerfCrime.LoadTest -- "http://localhost:5080/suspects/mystery" -c 200 -d 30
```

**Werkwijze:** kijk tijdens het draaien naar venster 2 (`dotnet-counters`). Zie je het patroon
veranderen? Dat is je eerste aanwijzing. Herhaal voor elke verdachte.

> **Tip — sommige daders hebben veel load nodig.** De starvation-daders (`threadpool`, `mystery`)
> laten hun ware aard alleen zien bij **hoge** concurrency (`-c 200` of hoger). Bij te weinig load
> maakt de thread pool stiekem genoeg threads bij en verdwijnt het symptoom.
>
> Let daarbij vooral op **ThreadPool Thread Count**: die loopt al bij matige load zichtbaar op
> (de pool voegt ~1-2 threads/sec bij). **ThreadPool Queue Length** slaat pas uit bij écht hoge
> concurrency (~`-c 200`) — zie je die oplopen terwijl CPU laag blijft, dan is het raak.

Een verdachte snel handmatig prikkelen kan ook:

```powershell
curl http://localhost:5080/                                # overzicht
curl "http://localhost:5080/suspects/cpu?limit=20000"
```

---

## Stap 5 — Van "er is rook" naar "daar brandt het": `dotnet-trace`

`dotnet-counters` vertelt je de **categorie**. Om de **exacte methode/regel** aan te wijzen
(de root cause, 10 pt in Format A), verzamel je een trace terwijl de app onder load staat.

Laat de load uit Stap 4 draaien en in een vrij venster:

```powershell
dotnet tool run dotnet-trace collect --process-id <PID>
```

Druk **Ctrl-C** om te stoppen (of wacht tot het klaar is). Je krijgt een `.nettrace`-bestand.

**Waar kijk je naar?** Open het `.nettrace`-bestand in:
- **Visual Studio** (Bestand → Openen → het `.nettrace`-bestand), of
- **PerfView** (opent `.nettrace` direct), of
- **Speedscope** (https://speedscope.app) — converteer eerst met
  `dotnet tool run dotnet-trace convert --format speedscope <bestand>.nettrace`.

Zoek de methode die de meeste tijd/CPU opslokt, of de **blocking call** die threads bezet houdt.
Dat is je dader.

---

## Stap 6 — De verdachte arresteren (fix) — *alleen Format B*

Elke verdachte woont in een eigen bestand onder [`src/PerfCrime.Api/Crimes/`](src/PerfCrime.Api/Crimes/):

| Endpoint | Bestand |
|----------|---------|
| `/suspects/cpu` | `Crimes/CpuCrime.cs` |
| `/suspects/threadpool` | `Crimes/ThreadPoolCrime.cs` |
| `/suspects/memory` | `Crimes/MemoryCrime.cs` |
| `/suspects/database` | `Crimes/DatabaseCrime.cs` |
| `/suspects/mystery` | `Crimes/MysteryCrime.cs` |



**Fix-workflow:**
1. Pas de code aan in het crime-bestand.
2. Stop de app in venster 1 (**Ctrl-C**) en start 'm opnieuw (`dotnet run -c Release --project src/PerfCrime.Api`).
3. Meet opnieuw met de benchmark (Stap 7) om te zien of je score omhoog gaat.

> ⚠️ **Let op de valstrik (`/suspects/mystery`).** De voor de hand liggende "oplossing" is niet
> altijd de echte dader. Los de **root cause** op, niet het symptoom — anders krijg je maar een
> halve verbetering (en mis je de valstrik-bonus).

---

## Stap 7 — Je fix scoren met de benchmark — *Format B*

De benchmark meet **p95-latency** en **throughput** per endpoint en berekent je score:

```
punten = (baseline_p95 − jouw_p95) / baseline_p95 × 100
```

De **baseline** (de ongefixte app) is meestal al door de spreker vastgelegd in `baseline.json`.
Meet dan gewoon jouw versie:

```powershell
# Meet alle endpoints en vergelijk met baseline.json:
dotnet run -c Release --project tools/PerfCrime.Benchmark

# Alleen het endpoint dat je net gefixt hebt (sneller):
dotnet run -c Release --project tools/PerfCrime.Benchmark -- --endpoint threadpool
```

Handige opties:
- `--endpoint <naam>` — alleen `cpu` | `threadpool` | `memory` | `database` | `mystery`
- `-d <seconden>` — meetduur (default 8)
- `-c <n>` — concurrency-override voor **alle** endpoints (normaal gebruikt de benchmark per
  endpoint een eigen, bewust gekozen concurrency — laat dit meestal met rust)

**Waar kijk je naar?** De regel `score` in de tabel: hoger = betere fix. Onderaan print de
benchmark ook een **plak-klare regel** (`endpoint,p95_ms,throughput`) voor het scorebord.

> Zie je overal `—` bij score? Dan is er nog geen baseline. Vraag de spreker, of leg er zelf
> één vast op de **ongefixte** app met `--save-baseline`. Een baseline is hardware-specifiek —
> vergelijk alleen tegen een baseline van dezelfde machine.

---

## Stap 8 — Punten op het scorebord

Open [`scoreboard/scoreboard.html`](scoreboard/scoreboard.html) — **dubbelklik het bestand**,
geen server nodig. Voer je resultaat in:

- **Format B (Fix-race):** tik `baseline p95` en `jouw p95` over uit de benchmark-output. Zet de
  bonus-vinkjes voor "geen regressie" en "valstrik vermeden".

---

## De twee workshopformats — puntensysteem

De spreker kiest op de dag één format.

###  Fix-race (~40 min)
Je krijgt de repo en fixt zoveel mogelijk endpoints:

### Puntensysteem (samenvatting)
| Onderdeel | Punten |
|-----------|--------|
| Bewijs (counter/trace) | 10 |
| Root cause (regel/methode) | 5 |
| Fix werkt (benchmark) | 5 (of formule-score) |

---

## Snelle referentie — welke tool bij welke vraag

| Jouw vraag | Tool |
|------------|------|
| "Iets voelt traag" | `dotnet-counters` |
| "Welke code is duur?" | `dotnet-trace` / profiler |
| "Memory groeit" | `dotnet-gcdump` |
| "Proces hangt/crasht" | `dotnet-dump` |

> Kies niet de stoerste tool. Kies de tool die **jouw vraag** beantwoordt.

---

## Spiekbriefje — de drie vensters

| Venster | Commando | Doel |
|---------|----------|------|
| **1 · App** | `dotnet run -c Release --project src/PerfCrime.Api` | app draaien op :5080 |
| **2 · Meten** | `dotnet tool run dotnet-counters monitor --name PerfCrime.Api` | patronen zien |
| **3 · Load** | `dotnet run -c Release --project tools/PerfCrime.LoadTest -- <url> -c 50 -d 30` | druk zetten |

Scoren: `dotnet run -c Release --project tools/PerfCrime.Benchmark`

---

*Succes, detective. Verzamel bewijs — we gaan niet stemmen, we meten.* 🔎
