# Parallel LINQ in C#: Rendering a 3D Scene Tile by Tile

*[Speaker notes. The six segments total 30 minutes, including the visual walkthrough and benchmark reveal. Lead the first three segments without soliciting responses. The first audience prompt is a silent prediction. The opening uses a published Blender image. The C# example is a simplified CPU renderer. The script uses benchmark results measured on the demo machine. Re-run the benchmark and update the figures if you present on a different machine.]*

## 0–4 min · Why is the frame still rendering?

*[Open on [01 · Partial frame](presentation_images/plinq-01-partial-frame.png). Advance quickly through [02 · More tiles](presentation_images/plinq-02-more-tiles.png), then hold on [03 · Last tile](presentation_images/plinq-03-last-tile.png) as you start speaking.]*

Most of this frame is ready. The window, the floor, and the back wall have appeared. The render is still running because one region hasn’t finished. If we need a complete frame before we can review the shot, this last tile matters as much as the first one did.

Let’s use this image to think about how a renderer divides the work. We have a 3D scene, a camera, and an output image. We split that output image into rectangular tiles. For each tile, a renderer computes the colors of the pixels in that region using the same view of the scene. When a tile is done, its coordinates tell us where to place it.

*[Show [04 · Equal-sized tiles](presentation_images/plinq-04-tile-comparison.png). Point first to the window tile, then to the furniture tile.]*

These rectangles contain the same number of pixels. In a ray tracer, they can still take different amounts of time. A ray that misses the scene might return a background color immediately. A ray that hits a surface may lead to more work to calculate lighting or reflections. The exact cost depends on the scene and renderer. Pixel count gives us the size of the output, but it’s only a rough guide to the work needed to produce it.

For our simplified renderer, each tile can read the scene and calculate its own pixels independently. There are calculations within a tile that need to happen in sequence. Another tile can work through its calculations at the same time. That separation gives us a practical place to apply **data parallelism**.

We’ll start with a sequential C# query that renders a set of tiles. Then we’ll use Parallel LINQ to run the same query across CPU cores and measure how much difference it makes. The question we’ll keep coming back to is the one the opening image raises: what determines when the *whole frame* is ready?

*[Visual source. The opening overlays illustrate tile completion on the published *Classroom* render by Christophe Seux, listed as CC0 on the official Blender demo page. [Blender demo files](https://www.blender.org/download/demo-files/#cycles)]*

## 4–9 min · From a tile grid to a LINQ query

*[Show [05 · Region and tile table](presentation_images/plinq-05-region-and-tile-table.png). Point to the dashed region and the highlighted row for T130.]*

Imagine we’re adjusting the lighting in one part of the frame. We can preview just that region by rendering the tiles that overlap it. If we want the complete frame, we make the region cover the whole image. Both cases use the same query.

*[Show [06 · Sequential LINQ query](presentation_images/plinq-06-linq-query.png). Follow the three operations from top to bottom as you explain them.]*

```csharp
var renderedTiles = tiles
    .Where(InRegion)
    .Select(RenderTile)
    .ToArray();
```

This is LINQ, short for *Language Integrated Query*. In this example, it’s a way of describing work over a collection already in memory. We start with the tile descriptions and end with the rendered tiles.

Read the three operations from top to bottom. `Where` keeps tiles whose bounds intersect the requested region. `Select` runs the renderer for each selected tile and returns its pixels along with its position. `ToArray()` collects all of the results in memory. `InRegion` and `RenderTile` are the two functions the query applies to each tile.

*[Show [07 · Follow one tile](presentation_images/plinq-07-follow-one-tile.png). Trace T130 from its coordinates to its private pixel buffer and back into the frame.]*

For this tile, the renderer receives the scene, the tile bounds, and the render settings. In the simplified CPU ray tracer we’re using for the example, one rendering sample starts by tracing a ray from the camera into the scene to estimate a pixel’s color. With several samples we combine the color estimates. That calculation stays inside `RenderTile`. From the query’s point of view, it’s one function call per tile. The tile result carries its coordinates and the pixel buffer it computed.

The distinction between defining the query and running it matters. If I assign the expression through `Select` to a variable, I’ve described what should happen when the results are requested. At that point the tile rendering is still deferred. `ToArray()` asks for the outputs and runs the work. If we stop our stopwatch before that call, we haven’t measured the rendering.

Notice what the interface tells us about correctness. Each call reads the same scene and settings, writes to its own buffer, and returns a result. It doesn’t need the array index where that result will eventually land. That’s what allows the next change to be so small.

*[References. [Microsoft’s LINQ overview](https://learn.microsoft.com/en-us/dotnet/standard/linq/) · [Introduction to PLINQ](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/introduction-to-plinq)]*

## 9–15 min · Parallel execution and the last tile

*[Show [08 · Sequential LINQ and PLINQ side by side](presentation_images/plinq-08-sequential-vs-plinq.png). Point to the highlighted `.AsParallel()` call.]*

```csharp
var renderedTiles = tiles.AsParallel()
    .Where(InRegion)
    .Select(RenderTile)
    .ToArray();
```

`AsParallel()` switches the following operations to their Parallel LINQ implementations. The input, filter, and tile renderer stay the same. PLINQ can partition the collection, have worker threads process the partitions across CPU cores, and collect their results. It decides how to execute the query and can take a sequential path for some query shapes.

*[Show [10 · Sequential and parallel timelines](presentation_images/plinq-10-parallel-workers.png). Point to the sequential finish marker at 12.34 seconds, then to the six PLINQ worker lanes and their finish marker at 2.55 seconds.]*

These timelines are from an actual run of each mode with our ten-sample setting. Each stripe is a tile. In the top timeline, one worker renders the tiles in turn. The query finishes in **12.34 seconds**, including result collection.

In the lower timeline, six workers overlap their tile work. The query finishes in **2.55 seconds**. Some workers finish earlier, but the array is only ready once the last worker finishes and the results are collected. These are times from a traced run of each mode. We’ll look at the benchmark medians separately.

*[Show [11 · Load balance](presentation_images/plinq-11-load-balance.png). Point to tiles A and B in each schedule, then compare the finish markers at 139 and 114 milliseconds.]*

I picked six tiles from the sequential trace. The two slower tiles took **71 and 68 milliseconds**. The other four took between **43 and 47 milliseconds**. Now imagine giving two tiles to each of three workers. If the two slow tiles go to the same worker, that lane takes **139 milliseconds**. Give each slow tile to a different worker and pair it with a faster one, and the longest lane takes **114 milliseconds**. We’ve done the same tile work, but the last worker finishes 25 milliseconds sooner in the second schedule.

That’s the distinction between dividing the *input* evenly and dividing the *work* evenly. The tile durations came from the renderer. The two assignments are illustrative, so their finish times show the effect of load balance alone.

*[Show [12 · An early-finishing tile](presentation_images/plinq-12-early-finishing-tile.png). Point to T48 at the end of the input list, then to its position near the start of the completion list.]*

We’ve also separated two kinds of order. Tiles have a spatial order in the image. They finish in whatever order the work takes. Since each result knows its coordinates, we can assemble the image correctly even if the collection comes back in a different order. Later we’ll see when preserving the original traversal order is worth asking for explicitly.

For now, we’ve established that the renderer *can* do the work in parallel. The next question is whether the timing justifies it.

*[The timelines show measured query times in seconds. The load-balance model uses measured tile durations rounded to milliseconds and excludes scheduling and result collection. [Renderer trace](presentation_images/plinq-renderer-trace.csv) · [Microsoft’s guide to the factors that affect PLINQ speedup](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/understanding-speedup-in-plinq)]*

## 15–23 min · Measuring when PLINQ helps

*[Show [13 · Workloads before timing](presentation_images/plinq-13-workloads-before-timing.png). Keep it on screen for the silent prediction, then switch to the live demo.]*

The benchmark uses a small CPU ray tracer so we can control the amount of work. Both implementations use the same scene, resolution, tile size, and result format. Within each comparison, the sequential and parallel versions also use the same sampling settings. That way, each pair is doing the same rendering job.

In the first comparison, we calculate one sample per pixel. In the second, we take several samples per pixel and average them. Each additional sample does more computation, but it doesn’t change the number of tiles we have to hand out or the size of the final pixel buffers. It’s a way to increase the work within each tile while holding the output size fixed.

Before I show the timings, take a few seconds to decide where you’d expect PLINQ to make a bigger difference. Think about which costs grow with the number of samples and which costs are still there in both runs.

*[Pause briefly for silent predictions. Open the Classroom demo with `render-demo/Run Demo.cmd` before the talk. During the talk, switch to its window, leave the sample count at 10, and click **Run sequential**. Then click **Run PLINQ** without changing the settings. Point to the current tile outline and worker count while tiles are coming in.]*

I’m using ten samples for the live run so we can actually see the completions. In the first run, one worker renders the tiles. In the second, the highlighted tile can jump around the image because different workers are finishing their tiles at different times. Both runs call the same rendering function. At the end, we can check the image fingerprint in the panel.

*[Return from the live demo and show [14 · Benchmark results](presentation_images/plinq-14-benchmark-results.png). Point to the one-sample panel first.]*

Now let’s look at repeated timings with the preview updates turned off. At one sample per pixel, sequential LINQ took **1.50 seconds**, and PLINQ took **0.38 seconds**. Each bar is the median of three runs. The timer covers the query through `ToArray()`, including tile rendering and collecting the array. Putting those tiles into the final image is a separate step, so these numbers represent the time to produce the complete set of rendered tiles.

*[Point to the ten-sample panel. Note the different horizontal scales and use the printed times for the comparison.]*

At ten samples per pixel, sequential LINQ took **13.05 seconds**, and PLINQ took **2.53 seconds**. Dividing the sequential time by the parallel time gives a speedup of **3.95 times** for the first setting and **5.15 times** for the second. The parallel version improved relative to the sequential version as we added samples. That’s consistent with the workers spending more of their time rendering and a smaller share coordinating the work.

*[Show [15 · Tile size and benchmark](presentation_images/plinq-15-tile-size-and-benchmark.png). Point to a 32 × 32 pixel tile in the measured grid.]*

A useful follow-up would be to hold the scene, resolution, and sample count fixed and change the tile size. Smaller tiles give us more pieces of work to distribute, which may help when some image regions are more expensive. They also mean more tile results and more operations to dispatch and collect. Larger tiles reduce how many pieces we have to manage, but a few expensive blocks of pixels can leave a worker busy after the others finish. I’d measure both on the scene I care about.

We assembled each output by tile coordinates and compared every pixel after the timer stopped. The renderer seeds its sample sequence from the pixel position, so it traces the same sample rays regardless of which thread runs the tile. The two versions agreed pixel for pixel in both workloads. The measured difference was in how they executed the work.

*[Benchmark prep. Use a Release build and a single-threaded tile renderer inside both queries. Alternate sequential and parallel runs after warming both up. Prepare the scene and tile list before timing. Keep image assembly, validation, and disk output outside the timed interval. Record CPU, .NET version, dimensions, tile size, and sample counts. [Microsoft’s PLINQ measurement example](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/how-to-measure-plinq-query-performance)]*

## 23–27 min · Ordering and shared state

*[Show [16 · Tiles in completion order](presentation_images/plinq-16-tiles-in-completion-order.png). Point to the bottom-right tile arriving first.]*

Here are four tile results in one possible order.

*[Advance to [17 · Assemble by coordinates](presentation_images/plinq-17-assemble-by-coordinates.png) to show where those four tiles land.]*

I can put each tile in the right place because its location travels with the pixels. For image assembly, I care which tile owns which region. I can accept the results in any order as long as every expected region is present.

Now imagine I’m producing a diagnostic report that’s supposed to list tiles in the same row-by-row order as the input. If that ordering is part of the requirement, I can ask PLINQ to preserve it.

*[Show [18 · Preserve input order with AsOrdered()](presentation_images/plinq-18-asordered-query.png). Point to the highlighted operator and the matching input and result lists.]*

```csharp
var orderedTiles = tiles.AsParallel().AsOrdered()
    .Where(InRegion)
    .Select(RenderTile)
    .ToArray();
```

`AsOrdered()` constrains the order in which the query produces results. Workers can still render at the same time. Preserving order can add overhead, so it belongs in the benchmark if the application needs it. In this example, the image can be assembled by coordinates and the diagnostic report can choose its own ordering.

*[Show [19 · Shared state](presentation_images/plinq-19-shared-state.png). Start with the shared list on the left, then point to the private buffers on the right.]*

Ordering is one concern. Shared mutable state is another. Suppose I change the code so that each call to `RenderTile` adds its output to the same ordinary `List`. Now multiple worker threads can try to update the same list at once. Keeping the scene read-only and returning a private pixel buffer from each call avoids that shared update. PLINQ collects the results, and the next step places them into the frame.

That separation makes the rendering function easier to reason about. I can run a tile on its own with the same inputs and get the same pixels as I would when rendering the full frame. The worker that gets the tile and the order in which it finishes are execution details.

*[References. [Order preservation in PLINQ](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/order-preservation-in-plinq) · [Common PLINQ pitfalls](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/potential-pitfalls-with-plinq)]*

## 27–30 min · From one frame back to the course

*[Return briefly to [03 · Last tile](presentation_images/plinq-03-last-tile.png).]*

At the start, one missing tile kept the frame from being complete.

*[Advance to [20 · Completed frame and results](presentation_images/plinq-20-completed-frame-and-results.png). Leave it up through the close.]*

So, should you use PLINQ for image rendering? For a CPU renderer like this one, I’d try it. The tiles are independent, and at ten samples per pixel the parallel version was about five times as fast on this machine, with identical output. If I were using an existing renderer (e.g. Blender’s Cycles can render on a compatible NVIDIA GPU using OptiX), I’d start with its built-in controls. For your own renderer, the way to decide is to measure it on the scenes you actually render.

We’ve now seen how to think about that delay. Tiles give us independent work, but the time to produce the full set depends on how that work is distributed and what we pay to organize and collect it.

This is data parallelism on one machine. We apply the same renderer to different pieces of an image using multiple CPU cores. A render farm can use a related decomposition across machines. At that point we also have to decide how to distribute scene data, transfer results, and handle work when a machine fails. PLINQ covers the local query we’ve been looking at today.

If I were using PLINQ for a different problem, I’d look for the same three things. First, identify an independent unit of work. Second, define what it means for the parallel result to match the sequential one. Third, measure the complete operation with representative inputs. For our renderer, those answers were a tile, an image reconstructed by coordinates, and the time to produce the full set of tile buffers.

The change in the code was one call to `AsParallel()`. The design decision was choosing what to parallelize. The benchmark tells us whether that decision saved time on the workload we actually care about.
