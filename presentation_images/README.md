# PLINQ presentation visuals

The 19 PNGs are full-slide 1920 × 1080 images. Follow the cues in order. Image 10 shows one measured run per mode. Image 11 uses measured tile durations in two illustrative schedules. The benchmark charts show medians from separate runs.

| Time | Images and cues |
|---|---|
| **0–4 min** | [01 · Partial frame](plinq-01-partial-frame.png) → [02 · More tiles](plinq-02-more-tiles.png) → [03 · Last tile](plinq-03-last-tile.png). Hold on 03, then show [04 · Equal-sized tiles](plinq-04-tile-comparison.png) for the window and furniture comparison. |
| **4–9 min** | [05 · Region and tile table](plinq-05-region-and-tile-table.png) → [06 · Sequential LINQ](plinq-06-linq-query.png) → [07 · Follow tile T130](plinq-07-follow-one-tile.png). |
| **9–15 min** | [08 · LINQ next to PLINQ](plinq-08-sequential-vs-plinq.png) → [10 · Sequential and parallel timelines](plinq-10-parallel-workers.png) → [11 · Load balance](plinq-11-load-balance.png) → [12 · An early-finishing tile](plinq-12-early-finishing-tile.png). |
| **15–23 min** | [13 · Workloads before timing](plinq-13-workloads-before-timing.png). Pause for predictions, then switch to the live demo and run both modes at 10 samples per pixel. Return to [14 · Benchmark results](plinq-14-benchmark-results.png), point to the one-sample and ten-sample panels in turn, then show [15 · Tile size and benchmark](plinq-15-tile-size-and-benchmark.png). |
| **23–27 min** | [16 · Tiles arrive out of order](plinq-16-tiles-in-completion-order.png) → [17 · Put them back by coordinates](plinq-17-assemble-by-coordinates.png) → [18 · Preserve order with AsOrdered()](plinq-18-asordered-query.png) → [19 · Shared list and private buffers](plinq-19-shared-state.png). |
| **27–30 min** | Briefly return to [03 · Last tile](plinq-03-last-tile.png), then advance to [20 · Completed frame and results](plinq-20-completed-frame-and-results.png). |

The original render is *Classroom* by Christophe Seux. Some diagrams use the simplified C# renderer’s output so the tile coordinates match the example. [Blender demo files](https://www.blender.org/download/demo-files/#cycles)

The [tile trace CSV](plinq-renderer-trace.csv) records start and finish times in milliseconds for all 240 tiles in each mode. The runs use a 640 × 360 frame, 32 px tiles, and 10 samples per pixel with the preview off. Both modes produced the same pixel fingerprint (39EDF99C3B58). The selected pair was closest to the medians of three traced pairs. In image 11, A–F identify six full-size tiles from the sequential trace, rounded to the nearest millisecond.
