# RTX 5090 performance log

## VODKA 0.8.1 highlights

Each row shows the fastest verified 30-second sample by rendered FPS for that mode. The samples come from different sessions. **VODKA 0.9.0 gameplay is untested.**

Both sessions used an NVIDIA GeForce RTX 5090 with driver 621.24, DLSS Quality at 1712 × 960 input and 2560 × 1440 output, Reflex on and a 120 FPS render cap.

| DLSS Frame Generation | Rendered frames / time | Rendered FPS | Displayed frames / time | Displayed FPS | Median display latency |
| :--- | ---: | ---: | ---: | ---: | ---: |
| 2× | 1,865 / 30.255627 s | **61.64** | 3,730 / 30.255132 s | **123.28** | 23.74 ms |
| 4× | 1,567 / 30.309860 s | **51.70** | 6,268 / 30.310267 s | **206.79** | 24.12 ms |

### How the highlights were selected

1. Search 1440p DLSS Quality recordings for six consecutive renderer reports of 4.8 to 5.5 seconds each after DLSS started. Require frame generation to stay active at the selected multiplier.
2. Keep runs with at least 4,000 draw calls per frame in each report and at least 20% variation in draw calls from the lowest report to the highest. Exclude flat 60 FPS stretches and reports above 115 FPS. This reduces the chance of including maps, menus or loading screens. Performance logs alone can’t identify the exact scene.
3. Rank by total rendered frames divided by elapsed time. Match each report to one PresentMon stream by frame start after correcting the clock offset. Reject samples if total displayed duration differs by over 0.1 seconds or if the counts disagree by more than two presentations per report at 2× or four at 4×.
4. For each mode, take the fastest qualifying sample. Divide the number of positive `DisplayedTime` entries by their summed duration in seconds for displayed FPS. Both display counts came from PresentMon. The median `DisplayLatency` measures time from frame start to display and excludes controller and monitor response time.

These are highlights from one PC. The scenes differ, so the results can’t isolate the effect of switching modes. The older full-session measurements below use a different method.

## Earlier full-session results

These earlier numbers come from five timed sessions on one PC. **VODKA averaged 50.76 rendered FPS and 93.27 displayed FPS** across 227,419 renderer frames and 417,911 displayed intervals. **LARP City averaged 45.03 rendered FPS** across 36,277 renderer frames. The totals use the full measured durations as weights.

### Setup

| Component | Test configuration |
| --- | --- |
| Graphics | NVIDIA GeForce RTX 5090, driver 621.24 |
| System | AMD Ryzen 9 9950X3D, 32 GB RAM, Windows 11 |
| Output | 2560 × 1440, DLSS Quality, 1712 × 960 input |
| Reconstruction | Preset K on VODKA 0.7.0, preset M on LARP City 1.3.1 |
| Rendering | Hardware ray tracing, Reflex on, 60 FPS render cap, 2× DLSS frame generation |

The captures came from prior local sessions on these runtime versions. These measurements predate the change to a 2,048 MiB NVIDIA shader profile for each runtime. They cannot measure the effect of that change. No timed renderer blocks were available for the additional LARP City session.

### Frame production

| Run | Seconds | Rendered frames | Rendered FPS | Mean frame interval | Displayed FPS | Longest renderer interval |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| VODKA A | 1,015.15 | 51,329 | 50.56 | 19.78 ms | 92.84 | 90.5 ms |
| VODKA B | 1,328.19 | 68,457 | 51.54 | 19.40 ms | 87.35 | 88.0 ms |
| VODKA C | 2,137.25 | 107,633 | 50.36 | 19.86 ms | 97.16 | 879.4 ms |
| LARP City A | 516.29 | 23,893 | 46.28 | 21.61 ms | — | 986.3 ms |
| LARP City B | 289.31 | 12,384 | 42.81 | 23.36 ms | — | 1,153.4 ms |

VODKA B had the highest rate of rendered frames. VODKA C showed the most frames on screen per second. Frame generation varies with what is being displayed. All displayed rates come from actual presentation data. The LARP City recordings lacked matching per-frame display data, so those cells stay blank.

### Display latency and pacing

| VODKA run | Median display latency | 95th percentile | 99th percentile | Median displayed interval | 95th percentile interval | Display intervals ≥100 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| A | 29.13 ms | 42.81 ms | 46.30 ms | 10.04 ms | 16.71 ms | 2 |
| B | 27.84 ms | 42.85 ms | 47.47 ms | 10.64 ms | 16.79 ms | 1 |
| C | 29.20 ms | 43.00 ms | 47.30 ms | 10.02 ms | 13.59 ms | 5 |

For VODKA C, half the displayed frames took 29.20 ms or less to reach the display from frame start. About 95% took at most 43.00 ms. The screen could still show a different frame about every 10 ms because work on several frames overlaps. No input-to-photon measurement was taken.

### How the numbers were calculated

1. Start at the first complete renderer reporting boundary after DLSS initialization. Count frames in subsequent complete reports through the last available boundary. Include menus, transitions and ordinary play inside that span. This excludes initial pipeline preparation and any incomplete trailing report.
2. Divide renderer frame count by elapsed seconds for rendered FPS. Divide elapsed milliseconds by the frame count for mean interval. Renderer reports give maxima for groups of frames, so a group with a ≥100 ms event cannot tell us the exact number of slow frames.
3. Match PresentMon's single presentation stream to the reporting interval by frame start. Correct the whole-hour clock difference between the log and the CSV. The display durations for each VODKA run total within 0.07 seconds of its measured window. Count positive `DisplayedTime` entries and divide by their summed duration in seconds. This includes generated frames and excludes presentations that never appeared.
4. Calculate nearest-rank percentiles from [PresentMon](https://github.com/GameTechDev/PresentMon/blob/main/README-ConsoleApplication.md) `DisplayLatency` and `DisplayedTime` separately. A display interval measures how long an image stayed on screen. It can be longer than the renderer's longest interval. The aggregate data also includes `FrameTime` for submissions and a separately labeled full-capture series that includes loading.

#### How much does scene choice matter?

As a second check, keeping only reporting windows averaging at least 5,000 draws per frame gave 47.80, 45.98 and 47.00 rendered FPS on VODKA and 43.64 and 35.49 on LARP City. That threshold filters out many light scenes. It cannot identify a driving route. The main tables keep all complete windows.

[Aggregate JSON Lines](results.jsonl) lists VODKA A–C followed by LARP City A–B. [summarize.py](summarize.py) accepts session directories containing a compatible `play.log` and optionally `frames.csv`. It prints aggregates locally. Use Python 3.11 or newer.

```powershell
python .\benchmarks\summarize.py "D:\Benchmarks\Session-A" "D:\Benchmarks\Session-B"
```

For a closer comparison, use the same route, time of day, graphics settings and warm-up period for both runs. Record which renderer and frame generation mode were active.
