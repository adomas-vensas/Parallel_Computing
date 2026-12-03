# PLINQ presentation visuals

The PNGs are full-slide 1920 × 1080 images. The [speaking script](../plinq-presentation.md) gives the full stage directions.

| Time | Images and demo cues |
|---|---|
| **0–3 min** | [01 · Partial frame](plinq-01-partial-frame.png) → [02 · More tiles](plinq-02-more-tiles.png) → [03 · Last tile](plinq-03-last-tile.png). Hold on 03, then show [05 · Region and query](plinq-05-region-and-query.png). |
| **3–8 min** | [08 · LINQ next to PLINQ](plinq-08-sequential-vs-plinq.png) → [10 · Measured worker timelines](plinq-10-parallel-workers.png) → [11 · Load balance](plinq-11-load-balance.png). |
| **8–15 min** | Run sequential and default PLINQ in **Execution**. Show [21 · Execution controls](plinq-21-execution-controls.png), then repeat with Task cap set to **2**. Start a heavier run and cancel it with **Reset**. |
| **15–20 min** | [16 · Tiles arrive out of order](plinq-16-tiles-in-completion-order.png) → [17 · Put them back by coordinates](plinq-17-assemble-by-coordinates.png). After the silent prediction, show [22 · Any twelve and the first twelve](plinq-22-ordered-prefix.png) and run both **Ordering** actions. |
| **20–24 min** | [23 · Preview delivery](plinq-23-preview-delivery.png). Run **Incremental preview** and **Fully buffered**, comparing the first and last tile times. |
| **24–27 min** | Run both histograms in **Pixel analysis**. Show [24 · Histogram reduction](plinq-24-histogram-reduction.png) to explain the partition-local counts and final combine step. |
| **27–30 min** | [14 · Benchmark results](plinq-14-benchmark-results.png) → [20 · Completed frame and results](plinq-20-completed-frame-and-results.png). |

Backup images: [04 · Equal-sized tiles](plinq-04-tile-comparison.png), [06 · Sequential LINQ](plinq-06-linq-query.png), [07 · Follow one tile](plinq-07-follow-one-tile.png), [12 · An early-finishing tile](plinq-12-early-finishing-tile.png), [13 · Workloads before timing](plinq-13-workloads-before-timing.png), [15 · Tile size and benchmark](plinq-15-tile-size-and-benchmark.png), [18 · Preserve input order](plinq-18-asordered-query.png), and [19 · Shared state](plinq-19-shared-state.png).

The [worker trace](plinq-renderer-trace.csv) supports images 10 and 11. Image 10 shows one measured run per mode. Image 11 uses six measured tile durations in two illustrative schedules. The [delivery and histogram measurements](plinq-demo-measurements.json) support images 23 and 24. Delivery times come from one run per option at 10 samples per pixel with drawing off. The complete frames matched pixel for pixel, and all 230,400 pixels were included in the histogram. Image 14 shows separate benchmark medians.

The original render is *Classroom* by Christophe Seux. Some diagrams use the simplified C# renderer’s output so the tile coordinates match the example. [Blender demo files](https://www.blender.org/download/demo-files/#cycles)
