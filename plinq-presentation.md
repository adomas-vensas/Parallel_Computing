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

In the lower block, `AsParallel()` switches to PLINQ. The filter and the rendering function stay the same. When I call `parallel.ToArray()`, PLINQ can have several workers running those same steps at once.

*[Show [25 · How PLINQ runs the tile query](presentation_images/plinq-25-partition-execute-collect.png). First point across the three stages, then follow one worker’s row through Where and Select.]*

PLINQ splits the source into groups called **partitions**. Each worker goes through the tiles in its group, checking each one and rendering the ones that pass. While one worker renders a tile, another can be working on a different tile. PLINQ gathers the results into one array, and the call returns when the array is complete.

Splitting the work and gathering the results both take time. If each tile is expensive to render, doing several at once can save more time than PLINQ spends coordinating the work. Let’s see what happens with this renderer.

*[Teaching references. [Microsoft Learn LINQ overview](https://learn.microsoft.com/en-us/dotnet/csharp/linq/get-started/introduction-to-linq-queries) and [PLINQ overview](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/introduction-to-plinq)]*

## 8–15 min · Control how much work runs, and stop it

*[Show [30 · DEMO](presentation_images/plinq-30-demo.png), then switch to the Classroom app. Leave the sample count at 10. Point to the queries in the sidebar and click **Run sequential**.]*

Let’s run the two queries. They render the same tiles at the same settings. In this first run the worker count stays at one. As new tiles arrive, the window can still update because the query itself is running in the background. Moving that query off the UI thread keeps the window responsive. It still leaves the sequential query with one thread rendering tiles.

*[Wait for the sequential run to finish, then click **Run PLINQ**. Point to the worker count as it changes and to the fingerprint when both runs are available.]*

```csharp
var limited = tiles.AsParallel()
    .WithDegreeOfParallelism(2)
    .Where(InRegion)
    .Select(RenderTile)
    .ToArray();
```

Suppose this is an editor, and the user wants to keep working while the preview renders. I might choose to limit the amount of parallel work this query can do so that the rest of the application has room to run. The query has an option for that.

`WithDegreeOfParallelism(2)` caps the number of tasks that can process this query concurrently at two. The render settings stayed the same.

*[Show [30 · DEMO](presentation_images/plinq-30-demo.png) as you switch back to the app. Set **Task cap** to **2** and click **Run PLINQ** without changing the sample count. Compare the capped run with the default run in the sidebar.]*

The worker count in a trace tells us what happened during that execution, and the scheduler still decides where the work runs.

That distinction matters in an editor. If a render is the only thing running, it may make sense to let PLINQ use its default. If a background preview runs alongside other CPU-heavy work, a smaller cap can be a reasonable trade. I might get a slower preview and a more responsive editing session. The way to evaluate that choice is to measure both the preview and the activity I’m trying to keep responsive.

There’s another editor problem. The user can change the camera before a preview finishes, which makes the current render obsolete. That’s a reason to stop the query before it produces its final array.

*[Increase the sample count for this run, start **Run PLINQ**, then click **Reset** while the tiles are coming in. Return the sample selector to 10 and Task cap to Default afterward. Point to the cancellation call in the sidebar query.]*

```csharp
var renderedTiles = tiles.AsParallel()
    .WithCancellation(token)
    .Where(InRegion)
    .Select(RenderTile)
    .ToArray();
```

`WithCancellation` gives PLINQ a cancellation token to observe. **Reset** signals that token. The code inside `RenderTile` checks the same token regularly, so a worker can stop partway through an expensive tile. This design is easy to cancel because each worker returns a private buffer. If the work was also writing files or updating a database, I’d need to decide what to do with changes already made before the cancellation was observed.

*[Teaching reference. [Microsoft’s guide to cancelling a PLINQ query](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/how-to-cancel-a-plinq-query)]*

## 15–20 min · Choose which tiles you want back

*[Show [45 · Assemble by coordinates](presentation_images/plinq-45-assemble-by-coordinates.png). Point to the arrival order on the left and the assembled image on the right.]*

Four results arrive here. The bottom-right tile arrives first. I can put it in the bottom-right corner immediately because the coordinates travel with the pixels. For a complete image, receiving tiles in input order would add a requirement the image assembler can do without.

Now change the request. I want a fixed preview containing the first **twelve tiles** in the input’s row-by-row order. Take a moment to decide whether `Take(12)` gives me that same region by itself after `AsParallel()`.

*[Pause for a silent prediction, then show [60 · Any twelve and the first twelve](presentation_images/plinq-60-ordered-prefix.png). Show [30 · DEMO](presentation_images/plinq-30-demo.png), switch to **Ordering**, and run **Any 12 tiles** and then **First 12 tiles**. Compare the tiles on screen and the received IDs.]*

```csharp
var anyPreview = tiles.AsParallel()
    .Take(12)
    .Select(RenderTile);

var fixedPreview = tiles.AsParallel()
    .AsOrdered()
    .Take(12)
    .Select(RenderTile);
```

The unordered query is allowed to choose any twelve tiles. It might happen to choose the same ones in this run. The ordered query guarantees the first twelve tiles in the input. That’s a difference in **which work gets selected**.

On the full frame, we lay out twenty tiles per row, starting from the top left. The first twelve form a strip across that row. When the requirement is a fixed strip, I’d compare the IDs returned by the query with those from the sequential version. That gives me a straightforward correctness check. When any twelve are useful for a rough preview, I can leave the ordering unconstrained. If I wanted a particular region regardless of input order, I’d express that region in the filter itself.

Once the ordered `Take(12)` has picked the region, I can put `AsUnordered()` after it if the image assembler can accept those same tiles in any order. That keeps the choice of tiles fixed and relaxes the requirement on the rest of the pipeline.

*[Optionally check **Release order after Take** and repeat **First 12 tiles**. The app verifies that the same set was selected. Point to `Take(12)` before `Select` in the query.]*

I also put `Take` before the expensive part. We choose a set of tile descriptions first, then render the chosen tiles. This way the query expresses which work has to happen before we start computing pixels.

There are three useful orders here. The tiles have an **input order** in the list. Workers have a **completion order**, based on when they finish. The consumer sees a **result order**, which depends on the query. `AsOrdered()` constrains the result order. The workers can still finish their calculations independently.

*[Teaching reference. [Microsoft’s PLINQ order-preservation guide](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/order-preservation-in-plinq)]*

## 20–24 min · Decide when the preview gets its first result

*[Show [65 · Preview delivery](presentation_images/plinq-65-preview-delivery.png). Trace the three events across the top. Show [30 · DEMO](presentation_images/plinq-30-demo.png), then select **Preview delivery** in the app, run **Incremental preview**, then **Fully buffered** with the same samples. Point to the first and last tile times.]*

Here’s a different question about previews. How long do I have to wait before I can see the first tile? The time when the worker finishes a tile is one event. The time when the query hands that tile to my consumer is another. Painting it in the window is a third. In Execution the preview reports completion from inside the render call. In Preview delivery our consumer enumerates the query. The timer measures when the consumer actually receives each result.

```csharp
var preview = tiles.AsParallel()
    .WithMergeOptions(ParallelMergeOptions.NotBuffered)
    .Select(RenderTile);

foreach (var tile in preview)
{
    RecordTileReceived(tile);
    QueueTileForPreview(tile);
}
```

The second run uses the same query with `FullyBuffered`. `NotBuffered` asks PLINQ to make results available as they arrive, where the query shape supports it. `FullyBuffered` waits until the output is buffered before yielding any tiles. The sidebar shows **time to the first tile received** and **time to the last tile received** for both modes. A preview might benefit from getting the first tile early even when the total time is similar.

*[Return to image 65 if the audience needs a closer look. Point to `RecordTileReceived` in the example and compare the two first-tile measurements.]*

This is where I’d record the time, as soon as the consumer gets a tile. The next line hands that result to the UI, which paints it in its own time. Imagine the first tile finishes while many others are still running. In the incremental version, the consumer can begin showing useful work. With a fully buffered query, it sees the first tile only once the output is ready to be delivered. Both modes produced the same complete image. In the recorded example, incremental delivery got the first tile after **0.05 seconds**, while fully buffered delivery got its first at **2.49 seconds**. Both received the last tile at around two and a half seconds.

The hint also has limits. If the pipeline first has to sort every result with `OrderBy`, the consumer can’t see the sorted output until the sort has the results it needs. In practice I’d start with the default merge behavior and compare options when time to the first result matters.

*[Teaching reference. [Microsoft’s guide to merge options in PLINQ](https://learn.microsoft.com/dotnet/standard/parallel-programming/merge-options-in-plinq)]*

## 24–27 min · Reduce a frame to one histogram

*[If you returned to the slides, show [30 · DEMO](presentation_images/plinq-30-demo.png) before switching back. Select **Pixel analysis** and run **LINQ histogram**, then **PLINQ histogram**. Point to the match against the sequential histogram. Show [70 · Histogram reduction](presentation_images/plinq-70-histogram-reduction.png) to trace the partition-local bins and combine step. If asked how the workers avoid interfering, use [50 · Private buffers and shared state](presentation_images/plinq-50-shared-state.png).]*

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

Here’s what the benchmark says for this scene. With one sample per pixel, the median was **1.50 seconds** sequentially and **0.38 seconds** with PLINQ. At ten samples per pixel it was **13.05 seconds** and **2.53 seconds**, about a **5.15× speedup**. Each pair rendered identical pixels. The scene and tile count stayed the same. We changed how much calculation each tile did. Those medians come from three runs per mode with live preview updates turned off.

*[Advance to [75 · Conclusion](presentation_images/plinq-75-conclusion.png) for the closing takeaways.]*

So, should you use PLINQ for image rendering? For a CPU renderer like this one, I’d try it. The tiles are independent, and the measured speedup makes a good case for it on this workload. If I were using an existing renderer (e.g. Blender Cycles with OptiX), I’d start with its built-in controls. For my own renderer, I’d measure it on the scenes I actually render.

Whatever the workload, ask what the caller needs. Sometimes the goal is the full image as quickly as possible. Sometimes it’s the first useful preview, a particular set of tiles, or the ability to cancel when the input changes. Those requirements tell you which PLINQ options are worth trying and what you should measure.

All of these examples are data parallelism on one machine. Splitting a render across machines adds the problem of distributing the scene, transferring intermediate results, and recovering from failures. Here we kept the scene local so we could see what the query itself controls.

*[Benchmark prep. Warm up both modes and use the same input and settings within each comparison. Time through `ToArray()` with preview updates turned off. Verify pixel equality after timing. If presenting on a different machine, re-run the benchmark and update the figures. [Microsoft’s PLINQ measurement guide](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/how-to-measure-plinq-query-performance)]*
