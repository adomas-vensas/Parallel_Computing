# Parallel LINQ in C#: What Can You Do With a Parallel Query?

*[Speaker notes. This is a 30-minute talk for master’s students, with no C# background assumed. The first 15 minutes are speaker-led. Open the Classroom demo with `render-demo/run_demo.cmd` before the talk. The scenario selector switches between Execution, Ordering, Preview delivery, and Pixel analysis. Start in Execution with 10 samples per pixel and Task cap set to Default.]*

## 0–3 min · One frame, several decisions

*[Open on [01 · Partial frame](presentation_images/plinq-01-partial-frame.png), advance through [02 · More tiles](presentation_images/plinq-02-more-tiles.png), then hold on [03 · Last tile](presentation_images/plinq-03-last-tile.png).]*

Most of this frame is ready. If I need the complete image, the last tile determines when I’m done. If I’m adjusting the lighting, a few tiles might be enough to tell me whether the change is worth keeping. Those are two different things to ask from the same rendering job.

Here’s the whole renderer as far as today’s examples are concerned. We divide the output into rectangles. Each call to `RenderTile` reads the same scene and computes the pixels for one rectangle. It returns a private pixel buffer and the coordinates where that buffer belongs. Another tile can do its work independently. We’ll use that independence throughout the talk.

*[Show [05 · Region and query](presentation_images/plinq-05-region-and-query.png). Point to the selected region and then the three operators beside it.]*

In C#, LINQ lets us express the job as a query over the list of tiles. `Where` chooses the tiles in the region I want. `Select` runs the renderer for each selected tile. `ToArray()` asks for the results and collects them. That gives us a baseline with one renderer, one input, and one result we can compare.

The question today is what PLINQ can give us once we express the work this way. Can I use several cores and still control how many tasks are running? Can I get a useful preview before the whole frame is finished? Can I cancel the query or compute something from the results? We’ll use this same image to answer those questions.

*[Visual source. The opening overlays illustrate tile completion on Christophe Seux’s published Classroom frame. [Blender demo files](https://www.blender.org/download/demo-files/#cycles)]*

## 3–8 min · What happens when a PLINQ query runs?

*[Show [08 · Sequential LINQ and PLINQ](presentation_images/plinq-08-sequential-vs-plinq.png). Point to `AsParallel()`, then to the unchanged filter and render calls.]*

```csharp
var query = tiles.AsParallel()
    .Where(InRegion)
    .Select(RenderTile);

var renderedTiles = query.ToArray();
```

Adding `AsParallel()` gives us a `ParallelQuery<T>`. The following `Where` and `Select` now use the PLINQ implementations of those operators. The first statement defines the query. If I stop there, the tiles haven’t rendered yet. Calling `ToArray()` runs the query because the caller is asking for all the results.

On a parallel execution path, three things happen. First, PLINQ **partitions** the input so pieces of the sequence can be processed independently. Then workers **execute** the filter and render call on those pieces. Finally, PLINQ **collects** the outputs into the form the caller requested. In this example that form is one array. With an iterator, the consumer can receive pieces of the result while workers are still producing them.

Think about what happens to one tile as it goes through those steps. A worker gets a tile description and tests it against the region. If it passes, the same worker can go straight into `RenderTile`. Another worker can be rendering a tile while the first one is still filtering or computing. The calls to `Where` and `Select` describe the order of operations for an element. They can run as a pipeline over the partitions.

*[Show [10 · Sequential and parallel timelines](presentation_images/plinq-10-parallel-workers.png). Trace the single lane in the top chart and the six observed lanes below it.]*

This is a trace of the actual Classroom renderer at ten samples per pixel. Each stripe is a tile, and both runs use the same seconds axis. The sequential query took **12.34 seconds**. The PLINQ query took **2.55 seconds**, including collection of the result array. Six threads rendered tiles in that run. You can also see that they finished at different times.

The worker lanes show what the runtime did in this particular execution. The source and operators affect how PLINQ can partition the input. It can select a sequential strategy for some query shapes. The useful mental model is to think about the independent work, the cost of dividing it up, and what the caller needs back.

*[Show [11 · Load balance](presentation_images/plinq-11-load-balance.png) briefly. Point to the two longest tiles and the finish markers.]*

Here are six measured tile durations arranged into two illustrative schedules. Every worker gets two tiles. Give the same worker both slow tiles and the last lane takes **139 milliseconds**. Split those two tiles across workers and the last lane takes **114 milliseconds**. The reason is the amount of work each worker gets. A count of tiles alone misses that difference.

*[Sources for the runtime model and measured timelines. [Microsoft’s PLINQ overview](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/introduction-to-plinq) · [Renderer trace](presentation_images/plinq-renderer-trace.csv)]*

## 8–15 min · Control how much work runs, and stop it

*[Switch to the Classroom app. Leave the sample count at 10. Point to the queries in the sidebar and click **Run sequential**.]*

Let’s run the two queries. They render the same tiles at the same settings. In this first run the worker count stays at one. As new tiles arrive, the window can still update because the query itself is running in the background. Moving that query off the UI thread keeps the window responsive. It still leaves the sequential query with one thread rendering tiles.

*[Wait for the sequential run to finish, then click **Run PLINQ**. Point to the worker count as it changes and to the fingerprint when both runs are available.]*

Now there are several workers contributing tile results to the same image. We’ve changed how the query executes, while the pixels match across the two runs. I’m using the preview to show what the workers do. Later we’ll compare timings with the preview turned off, so drawing on the screen is outside the measurement.

Suppose this is an editor, and the user wants to keep working while the preview renders. I might choose to limit the amount of parallel work this query can do so that the rest of the application has room to run. The query has an option for that.

*[Show [21 · Execution controls](presentation_images/plinq-21-execution-controls.png). In the app, set **Task cap** to **2** and click **Run PLINQ** without changing the sample count. Compare the capped run with the default run in the sidebar.]*

```csharp
var limited = tiles.AsParallel()
    .WithDegreeOfParallelism(2)
    .Where(InRegion)
    .Select(RenderTile)
    .ToArray();
```

`WithDegreeOfParallelism(2)` caps the number of tasks that can process this query concurrently at two. The render settings stayed the same. We can compare the elapsed time and check that the image still matches. The limit is a concurrency setting. The worker count in a trace tells us what happened during that execution, and the scheduler still decides where the work runs.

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

`WithCancellation` gives PLINQ a cancellation token to observe. **Reset** signals that token. The code inside `RenderTile` checks the same token regularly, so a worker can stop partway through an expensive tile. This is cooperative cancellation. The query infrastructure can respond to the signal, and the function doing the expensive work can respond to it too.

Some tiles may have finished by the time I press **Reset**. The application clears the preview and discards results from that run. This design is easy to cancel because each worker returns a private buffer. If the work was also writing files or updating a database, I’d need to decide what to do with changes already made before the cancellation was observed.

*[Teaching reference. [Microsoft’s guide to cancelling a PLINQ query](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/how-to-cancel-a-plinq-query)]*

## 15–20 min · Choose which tiles you want back

*[Show [16 · Tiles in completion order](presentation_images/plinq-16-tiles-in-completion-order.png), then [17 · Assemble by coordinates](presentation_images/plinq-17-assemble-by-coordinates.png).]*

Four results arrive here. The bottom-right tile arrives first. I can put it in the bottom-right corner immediately because the coordinates travel with the pixels. For a complete image, receiving tiles in input order would add a requirement the image assembler can do without.

Now change the request. I want a fixed preview containing the first **twelve tiles** in the input’s row-by-row order. Take a moment to decide whether `Take(12)` gives me that same region by itself after `AsParallel()`.

*[Pause for a silent prediction, then show [22 · Any twelve and the first twelve](presentation_images/plinq-22-ordered-prefix.png). In **Ordering**, run **Any 12 tiles** and then **First 12 tiles**. Compare the tiles on screen and the received IDs. Use [18 · Preserve input order](presentation_images/plinq-18-asordered-query.png) if needed.]*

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

*[Show [23 · Preview delivery](presentation_images/plinq-23-preview-delivery.png). Trace the three events across the top. In the app, select **Preview delivery**, run **Incremental preview**, then **Fully buffered** with the same samples. Point to the first and last tile times.]*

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

*[Return to image 23 if the audience needs a closer look. Point to `RecordTileReceived` in the example and compare the two first-tile measurements.]*

This is where I’d record the time, as soon as the consumer gets a tile. The next line hands that result to the UI, which paints it in its own time. Imagine the first tile finishes while many others are still running. In the incremental version, the consumer can begin showing useful work. With a fully buffered query, it sees the first tile only once the output is ready to be delivered. Both modes produced the same complete image. In the recorded example, incremental delivery got the first tile after **0.05 seconds**, while fully buffered delivery got its first at **2.49 seconds**. Both received the last tile at around two and a half seconds.

The hint also has limits. If the pipeline first has to sort every result with `OrderBy`, the consumer can’t see the sorted output until the sort has the results it needs. In practice I’d start with the default merge behavior and compare options when time to the first result matters.

*[Teaching reference. [Microsoft’s guide to merge options in PLINQ](https://learn.microsoft.com/dotnet/standard/parallel-programming/merge-options-in-plinq)]*

## 24–27 min · Reduce a frame to one histogram

*[Select **Pixel analysis** and run **LINQ histogram**, then **PLINQ histogram**. Point to the match against the sequential histogram. Show [24 · Histogram reduction](presentation_images/plinq-24-histogram-reduction.png) to trace the partition-local bins and combine step. If asked how the workers avoid interfering, use [19 · Private buffers and shared state](presentation_images/plinq-19-shared-state.png).]*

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

*[Show [14 · Benchmark results](presentation_images/plinq-14-benchmark-results.png). Point to the one-sample and ten-sample panels in turn. Use the printed times because the horizontal scales differ.]*

Here’s what the benchmark says for this scene. With one sample per pixel, the median was **1.50 seconds** sequentially and **0.38 seconds** with PLINQ. At ten samples per pixel it was **13.05 seconds** and **2.53 seconds**, about a **5.15× speedup**. Each pair rendered identical pixels. The scene and tile count stayed the same. We changed how much calculation each tile did. Those medians come from three runs per mode with live preview updates turned off.

*[Show [20 · Completed frame and results](presentation_images/plinq-20-completed-frame-and-results.png).]*

So, should you use PLINQ for image rendering? For a CPU renderer like this one, I’d try it. The tiles are independent, and the measured speedup makes a good case for it on this workload. If I were using an existing renderer (e.g. Blender Cycles with OptiX), I’d start with its built-in controls. For my own renderer, I’d measure it on the scenes I actually render.

Whatever the workload, ask what the caller needs. Sometimes the goal is the full image as quickly as possible. Sometimes it’s the first useful preview, a particular set of tiles, or the ability to cancel when the input changes. Those requirements tell you which PLINQ options are worth trying and what you should measure.

All of these examples are data parallelism on one machine. Splitting a render across machines adds the problem of distributing the scene, transferring intermediate results, and recovering from failures. Here we kept the scene local so we could see what the query itself controls.

*[Benchmark prep. Warm up both modes and use the same input and settings within each comparison. Time through `ToArray()` with preview updates turned off. Verify pixel equality after timing. If presenting on a different machine, re-run the benchmark and update the figures. [Microsoft’s PLINQ measurement guide](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/how-to-measure-plinq-query-performance)]*

## Backup examples for questions

| If someone asks… | Rendering example |
|---|---|
| Can each result be handled directly by a worker? | `ForAll()` can put rendered tiles directly into a thread-safe queue. A UI thread can consume the queue and paint the tiles. The query workers can invoke the action concurrently. |
| Can only part of the pipeline be parallel? | Use `AsSequential()` before downstream operations that should be executed by a single consumer, such as a diagnostic report writer. Add an ordering requirement separately if the report needs source order. |
| Does `AsParallel()` guarantee parallel execution? | The default strategy can run some query shapes sequentially. `WithExecutionMode(ParallelExecutionMode.ForceParallelism)` requests a parallel strategy. Measure it on a query where the choice makes a difference. |

*[Backup visuals. [04 · Equal-sized tiles](presentation_images/plinq-04-tile-comparison.png) and [07 · Follow one tile](presentation_images/plinq-07-follow-one-tile.png) explain the rendering workload. [06 · Sequential LINQ query](presentation_images/plinq-06-linq-query.png) gives a larger view of the baseline code. [12 · An early-finishing tile](presentation_images/plinq-12-early-finishing-tile.png) reinforces the distinction between input and completion order. [13 · Workloads before timing](presentation_images/plinq-13-workloads-before-timing.png) shows what changes between the benchmark runs. [15 · Tile size and benchmark](presentation_images/plinq-15-tile-size-and-benchmark.png) supports a follow-up discussion about granularity. [Microsoft’s PLINQ overview](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/introduction-to-plinq)]*
