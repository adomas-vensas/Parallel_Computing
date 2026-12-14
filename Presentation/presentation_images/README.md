# PLINQ presentation visuals

The PNGs are full-slide 1920 × 1080 images. The [speaking script](../plinq-presentation.md) gives the full stage directions, and the [demo README](../render-demo/README.md) explains how to launch the app.

In the demo, select a query with the radio buttons, then click **Run**.

| Time | Images and demo cues |
|---|---|
| **0–3 min** | [1 · Title slide](plinq-1-title.png) → [5 · Partial frame](plinq-5-partial-frame.png). |
| **3–8 min** | [10 · Sequential LINQ and PLINQ](plinq-10-sequential-vs-plinq.png) → [15 · How PLINQ runs the tile query](plinq-15-partition-execute-collect.png). |
| **8–15 min** | Show [DEMO](demo.png). In **Execution**, run sequential and default PLINQ, then repeat with **Task cap** set to **2**. Start a heavier run and cancel it with **Reset**. |
| **15–20 min** | [20 · Place each tile by its coordinates](plinq-20-assemble-by-coordinates.png) → [DEMO](demo.png). In **Ordering**, run **Take first 12 in any order** and then **Take first 12 in input order**. Compare the tile IDs and their delivery order in the sidebar. Both runs can select the same tiles. |
| **20–24 min** | [DEMO](demo.png). In **Merge Options**, run **Incremental preview** and **Fully buffered**, comparing the first and last tile times. |
| **24–27 min** | Use [DEMO](demo.png) if switching back to the app. Run both histograms in **Pixel analysis**. Show [25 · Histogram reduction](plinq-25-histogram-reduction.png), then [34 · Add the counts for each brightness bin](plinq-34-histogram-example.png) for the worked example. |
| **27–30 min** | [35 · Benchmark results](plinq-35-benchmark-results.png) → [40 · Conclusion](plinq-40-conclusion.png). |

Backup images are in [backup_images](backup_images). [30 · Shared state](backup_images/plinq-30-shared-state.png), [45 · Equal-sized tiles](backup_images/plinq-45-tile-comparison.png), [50 · Tile size and benchmark](backup_images/plinq-50-tile-size-and-benchmark.png), [55 · Execution controls](backup_images/plinq-55-execution-controls.png), [60 · Any twelve and the first twelve](backup_images/plinq-60-ordered-prefix.png), and [65 · Preview delivery](backup_images/plinq-65-preview-delivery.png).

The [delivery and histogram measurements](plinq-demo-measurements.json) support images 65 and 25. Delivery times come from one run per option at 10 samples per pixel with drawing off. The complete frames matched pixel for pixel, and all 230,400 pixels were included in the histogram. Image 35 shows separate benchmark medians.

Every Classroom visual uses output from the C# demo renderer. The [bundled 10-sample frame](../render-demo/Assets/classroom-render.png) also serves as the app’s reference frame. Image 5 shows the tiles that had finished at one point in a [recorded PLINQ run](plinq-renderer-trace.csv).

The simplified scene is adapted from *Classroom* by Christophe Seux (CC0). [Blender demo files](https://www.blender.org/download/demo-files/#cycles)
