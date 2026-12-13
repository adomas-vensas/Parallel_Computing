# Parallel LINQ in C#: What Can You Do With a Parallel Query?

## 0–3 min · Introduction

*[Show [1 · Title slide](presentation_images/plinq-1-title.png) during the greeting.]*

Hello. Today I’ll be talking about parallelization in C# with PLINQ. I built a CPU renderer for this presentation. It renders a simplified version of a classroom which I took from one of Blender's learning materials and simplified a little bit. I will use it to show the demo as well as measure the benchmarks for rendering.

*[Advance to [5 · Partial frame](presentation_images/plinq-5-partial-frame.png).]*

The renderer splits the 640 × 360 frame into 240 tiles. The dark tiles are still unfinished at this point in a recorded PLINQ run. When a tile finishes, its coordinates tell us where to put its pixels. Each tile can be rendered on its own, so several tiles can run at the same time.

## 3–8 min · How LINQ and PLINQ render the same tiles

*[Show [20 · Sequential LINQ and PLINQ](presentation_images/plinq-20-sequential-vs-plinq.png). Point to the outlined region on the left, then walk through the upper query. Point to `AsParallel()` in the lower query.]*

Suppose I only want to render a region of the image. I start with the list of tiles and use LINQ to describe what to do with them. `Where(InRegion)` keeps the tiles that overlap the region. `Select(RenderTile)` turns each of those tiles into a result containing its pixels and coordinates.

```csharp
var sequential = tiles
    .Where(InRegion)
    .Select(RenderTile);

var parallel = tiles.AsParallel()
    .Where(InRegion)
    .Select(RenderTile);
```

Both queries wait until I ask for results. That’s called **deferred execution**. When I call `sequential.ToArray()`, LINQ walks through the source list in order. It checks the first tile with `Where`. If it passes, LINQ calls `RenderTile` and collects the result before moving to the next tile. If it fails, LINQ skips that tile. I get the array when the whole query finishes.

In the lower block, `AsParallel()` switches to PLINQ. The filter and the rendering function stay the same, and several workers can now render at once. `ToArray()` waits for all the results and gives them back together. That’s useful when I want to compare two finished renders.

*[Show [25 · How PLINQ runs the tile query](presentation_images/plinq-25-partition-execute-collect.png). First point across the three stages, then follow one worker’s row through Where and Select.]*

PLINQ splits the source into groups called **partitions**. Each worker goes through the tiles in its group, checking each one and rendering the ones that pass. While one worker renders a tile, another can be working on a different tile.

Splitting the work and gathering the results both take time. If each tile is expensive to render, doing several at once can save more time than PLINQ spends coordinating the work. Let’s see what happens with this renderer.

*[Teaching references. [Microsoft Learn LINQ overview](https://learn.microsoft.com/en-us/dotnet/csharp/linq/get-started/introduction-to-linq-queries) and [PLINQ overview](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/introduction-to-plinq)]*

## 8–15 min · Control how much work runs, and stop it

*[Show [30 · DEMO](presentation_images/plinq-30-demo.png), then switch to the Classroom app. In **Execution**, select **Sequential LINQ**, set **Samples per pixel** to **10** and **Task cap** to **Default**, then click **Run**.]*

Both queries render the same tiles at the same settings. At ten samples per pixel, the renderer checks ten spots to decide each pixel’s color. In the sequential run, one background thread renders the tiles one at a time. The window can still update as each tile arrives.

*[Wait for the sequential run to finish, then select **PLINQ** and click **Run**. Point to the worker count as it changes and to the fingerprint when both runs are available.]*

For the live PLINQ preview, the app reads tiles from the query as they become available. Calling `ToArray()` here would make the app wait for the full frame before it could draw any of those results. Reading them as they come back lets the window show part of the image while the workers are still rendering the rest. PLINQ’s default merge hands back tiles in batches, so several can appear together.

```csharp
var limited = tiles
    .AsParallel()
    .WithDegreeOfParallelism(2)
    .Where(InRegion)
    .Select(RenderTile);
```

Suppose this is an editor, and the user wants to keep working while the preview renders. I might choose to limit the amount of parallel work this query can do so that the rest of the application has room to run. The query has an option for that.

`WithDegreeOfParallelism(2)` caps the number of tasks that can process this query concurrently at two. The render settings stay the same.

*[Show [30 · DEMO](presentation_images/plinq-30-demo.png) as you switch back to the app. With **PLINQ** selected, set **Task cap** to **2** and click **Run** without changing the sample count. Compare the capped run with the default run in the sidebar.]*

**Workers seen** counts the distinct threads that have finished at least one tile during this run. The scheduler decides which threads do the work, so that count can vary from run to run.

That distinction matters in an editor. If a render is the only thing running, it may make sense to let PLINQ use its default. If a background preview runs alongside other CPU-heavy work, a smaller cap can be a reasonable trade. I might get a slower preview and a more responsive editing session. The way to evaluate that choice is to measure both the preview and the activity I’m trying to keep responsive.

There’s another editor problem. If the user moves the camera while a preview is rendering, the app can cancel that render and start work on the new view.

*[Set **Samples per pixel** to **1024** and click **Run** with **PLINQ** selected. Click **Reset** while the tiles are coming in. Point to the cancellation call in the sidebar query. Return **Samples per pixel** to **10** and **Task cap** to **Default** before continuing.]*

```csharp
var renderedTiles = tiles
    .AsParallel()
    .WithCancellation(token)
    .Where(InRegion)
    .Select(RenderTile);
```

`WithCancellation` gives PLINQ a cancellation token to observe. **Reset** signals that token. The code inside `RenderTile` checks the same token regularly, so a worker can stop partway through an expensive tile. This design is easy to cancel because each worker returns a private buffer. If the work was also writing files or updating a database, I’d need to decide what to do with changes already made before the cancellation was observed.

*[Teaching reference. [Microsoft’s guide to cancelling a PLINQ query](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/how-to-cancel-a-plinq-query)]*

## 15–20 min · Choose which tiles you want back

*[Show [45 · Assemble by coordinates](presentation_images/plinq-45-assemble-by-coordinates.png). Point to tile #1 at the top left of the arrival list, then to the matching coordinates at the bottom right of the finished image.]*

Start with tile #1, at the top left of the list. It arrives first, carrying its pixels and the coordinates. Find those same coordinates in the finished image on the right. That’s where I place the tile, in the bottom-right corner. I can place each tile as soon as it arrives because its coordinates tell me where it goes.

So far, we’ve looked at where to place each tile after it arrives. Now I want to choose which tiles to render in the first place. For this preview, I want a strip of twelve tiles starting at the top-left corner. The tile list goes across each row from left to right, so the strip I want is tiles **0 through 11**.

*[Show [30 · DEMO](presentation_images/plinq-30-demo.png), switch to **Ordering**, and click **Run** with **Take first 12 in any order** selected. Point to the preview and the tile IDs in the sidebar.]*

```csharp
tiles
  .AsParallel()
  .Take(12)
  .Select(RenderTile);
```

This query uses `Take(12)` directly on the tile array. Those tiles can still reach the app in a different order. The **Received** list shows when each tile arrived, in microseconds from the first tile.

*[Select **Take first 12 in input order** and click **Run**. Point to the strip at the top left and the IDs 0 through 11.]*

```csharp
tiles
  .AsParallel()
  .AsOrdered()
  .Take(12)
  .Select(RenderTile);
```

I add `AsOrdered()` before `Take(12)`. The workers still render several tiles at once. If tile 5 finishes before tile 4, PLINQ holds it until it can send tile 4 first.

Notice where I put `Take(12)`. It picks the tiles first, then `Select(RenderTile)` renders them. This way we render twelve tiles and skip the other 228. If I changed the order of the list, I’d use the tiles’ coordinates to pick the same strip.

## 20–24 min · Decide when the preview gets its first result

*[Show [30 · DEMO](presentation_images/plinq-30-demo.png), then select **Merge Options** in the app and set **Samples per pixel** to **10**.]*

Several workers can finish tiles around the same time. The app reads the results one at a time, so PLINQ brings the workers’ results together into a single sequence. That’s the merge. `WithMergeOptions` tells PLINQ when to hand those results back.

*[Select **Incremental preview** and click **Run**.]*

`NotBuffered` asks PLINQ to pass each tile on as soon as it can. If one worker finishes a tile while the others are still busy, the app can already put that tile in the queue for the window to draw. The window can draw several queued tiles in the same update.

*[Select **Fully buffered** and click **Run**.]*

With `FullyBuffered`, the workers still render tiles in parallel, but PLINQ keeps the finished tiles in memory. The app starts reading them once all the tiles are ready. That makes sense when the next step needs the complete frame, for example when saving it to a file.

*[If the difference is hard to see live, show [65 · Preview delivery](presentation_images/backup_images/plinq-65-preview-delivery.png).]*

The query still has to do any work that requires the full input. With `OrderBy`, for example, PLINQ needs all the items before it can return the first one in sorted order.

*[Teaching reference. [Microsoft’s guide to merge options in PLINQ](https://learn.microsoft.com/dotnet/standard/parallel-programming/merge-options-in-plinq)]*

## 24–27 min · Reduce a frame to one histogram

*[**DEMO**. If you returned to the slides, show [30 · DEMO](presentation_images/plinq-30-demo.png) before switching back. In **Pixel analysis**, select **LINQ histogram** and click **Run**. Repeat with **PLINQ histogram**. Point to the match against the sequential histogram.]*

*[**SLIDES**. Show [70 · Histogram reduction](presentation_images/plinq-70-histogram-reduction.png) to trace the partition-local bins and combine step. If asked how the workers avoid interfering, use [50 · Private buffers and shared state](presentation_images/backup_images/plinq-50-shared-state.png).]*

We’ve used PLINQ to produce an image. We can also use it to answer a question about that image. Suppose I want a histogram of brightness values so I can tell whether a frame has a lot of very dark or very bright pixels. The tiles are already in memory. Each tile can contribute counts to the histogram.

```csharp
var histogram = cachedTiles.AsParallel().Aggregate(
    () => new int[256],
    (bins, tile) => CountPixelsIntoBins(bins, tile),
    (left, right) => AddBinCounts(left, right),
    bins => bins);
```

The first function creates an empty bin array for a partition. The second counts pixels from a tile into its local array and returns that array. The third adds together the partial counts, bin by bin. The last function returns the combined histogram. Each partition can update its own counters while it works. The final combination is just integer addition.

Here’s the same idea with two bins. Suppose one partition counted two dark pixels and one light pixel, and another counted one dark and three light. The combined counts are three dark and four light. A third partition can be combined in any order and the integer counts will still agree. The reduction works because we can summarize each piece independently and combine the summaries. The same structure would work for the total number of pixels above a brightness threshold.

That’s a parallel **reduction**. We go from many tile buffers to one summary. The demo compares every bin with the sequential calculation. The bin counts sum to **230,400 pixels**, the size of this frame. The shorter edge tiles contribute the actual number of pixels they contain.

*[Teaching reference. The PLINQ overview describes the `Aggregate` overload for partition-local accumulation and a final combine step. [Microsoft’s PLINQ overview](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/introduction-to-plinq#the-parallelenumerable-class)]*

## 27–30 min · Should you use PLINQ for image rendering?

*[Show [35 · Benchmark results](presentation_images/plinq-35-benchmark-results.png). Point to the one-sample and ten-sample panels in turn. Use the printed times because the horizontal scales differ.]*

For the benchmark, I’m timing the complete render. I stop the timer when `ToArray()` returns all the tiles. With one sample per pixel, the median was **1.50 seconds** sequentially and **0.38 seconds** with PLINQ. At ten samples per pixel it was **13.05 seconds** and **2.53 seconds**, about a **5.15× speedup**. Each pair rendered identical pixels. The scene and tile count stayed the same. We changed how much calculation each tile did. Those medians come from three runs per mode with live preview updates turned off.

*[Advance to [75 · Conclusion](presentation_images/plinq-75-conclusion.png) for the closing takeaways.]*

So, should you use PLINQ for image rendering? For a CPU renderer like this one, I’d try it. The tiles are independent, and the measured speedup makes a good case for it on this workload. If I were using an existing renderer (e.g. Blender Cycles with OptiX), I’d start with its built-in controls. For my own renderer, I’d measure it on the scenes I actually render.

Whatever the workload, ask what the caller needs. Sometimes the goal is the full image as quickly as possible. Sometimes it’s the first useful preview, a particular set of tiles, or the ability to cancel when the input changes. Those requirements tell you which PLINQ options are worth trying and what you should measure.

All of these examples are data parallelism on one machine. Splitting a render across machines adds the problem of distributing the scene, transferring intermediate results, and recovering from failures. Here we kept the scene local so we could see what the query itself controls.

*[Benchmark prep. Warm up both modes and use the same input and settings within each comparison. Time through `ToArray()` with preview updates turned off. Verify pixel equality after timing. If presenting on a different machine, re-run the benchmark and update the figures. [Microsoft’s PLINQ measurement guide](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/how-to-measure-plinq-query-performance)]*
