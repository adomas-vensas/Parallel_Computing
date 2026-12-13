# PLINQ presentation visuals

The PNGs are full-slide 1920 × 1080 images. The [speaking script](../plinq-presentation.md) gives the full stage directions.

In the demo, select a query with the radio buttons, then click **Run**.

| Time | Images and demo cues |
|---|---|
| **0–3 min** | [1 · Title slide](plinq-1-title.png) → [5 · Partial frame](plinq-5-partial-frame.png). |
| **3–8 min** | [20 · Sequential LINQ and PLINQ](plinq-20-sequential-vs-plinq.png) → [25 · How PLINQ runs the tile query](plinq-25-partition-execute-collect.png). |
| **8–15 min** | Show [30 · DEMO](plinq-30-demo.png), then run sequential and default PLINQ in **Execution**. Show [55 · Execution controls](plinq-55-execution-controls.png), show [30 · DEMO](plinq-30-demo.png) again, then repeat with Task cap set to **2**. Start a heavier run and cancel it with **Reset**. |
| **15–20 min** | [45 · Put them back by coordinates](plinq-45-assemble-by-coordinates.png) → [30 · DEMO](plinq-30-demo.png). In **Ordering**, run **Shuffle and take 12** and then **Take first 12 in input order**. Compare the scattered tiles with the strip across the top. |
| **20–24 min** | [30 · DEMO](plinq-30-demo.png). Run **Incremental preview** and **Fully buffered**, comparing the first and last tile times. |
| **24–27 min** | Use [30 · DEMO](plinq-30-demo.png) if switching back to the app. Run both histograms in **Pixel analysis**. Show [70 · Histogram reduction](plinq-70-histogram-reduction.png) to explain the partition-local counts and final combine step. |
| **27–30 min** | [35 · Benchmark results](plinq-35-benchmark-results.png) → [75 · Conclusion](plinq-75-conclusion.png). |

Backup images are in [backup_images](backup_images). [10 · Equal-sized tiles](backup_images/plinq-10-tile-comparison.png), [40 · Tile size and benchmark](backup_images/plinq-40-tile-size-and-benchmark.png), [50 · Shared state](backup_images/plinq-50-shared-state.png), [60 · Any twelve and the first twelve](backup_images/plinq-60-ordered-prefix.png), and [65 · Preview delivery](backup_images/plinq-65-preview-delivery.png).

The [delivery and histogram measurements](plinq-demo-measurements.json) support images 65 and 70. Delivery times come from one run per option at 10 samples per pixel with drawing off. The complete frames matched pixel for pixel, and all 230,400 pixels were included in the histogram. Image 35 shows separate benchmark medians.

Every Classroom visual uses output from the C# demo renderer. The [bundled 10-sample frame](../render-demo/Assets/classroom-render.png) also serves as the app’s reference frame. Image 5 shows the tiles that had finished at one point in a [recorded PLINQ run](plinq-renderer-trace.csv).

The simplified scene is adapted from *Classroom* by Christophe Seux (CC0). [Blender demo files](https://www.blender.org/download/demo-files/#cycles)
