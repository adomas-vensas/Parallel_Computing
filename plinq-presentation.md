# Parallel LINQ in C#: Rendering a 3D Scene Tile by Tile

*[Speaker notes. The six segments total 30 minutes, including the visual walkthrough and benchmark reveal. Lead the first three segments without soliciting responses. The first audience prompt is a silent prediction. The opening uses a published Blender image. The C# example is a simplified CPU renderer. Fill in the benchmark results after measuring both versions.]*

## 0–4 min · Why is the frame still rendering?

*[Open on a partially revealed render of Christophe Seux’s *Classroom*. Show a small grid of completed and unfinished tiles. Reveal several tiles in quick succession, then leave one dark tile on screen for a beat.]*

Most of this frame is ready. The window, the floor, and the back wall have appeared. The render is still running because one region hasn’t finished. If we need a complete frame before we can review the shot, this last tile matters as much as the first one did.

Let’s use this image to think about how a renderer divides the work. We have a 3D scene, a camera, and an output image. We split that output image into rectangular tiles. For each tile, a renderer computes the colors of the pixels in that region using the same view of the scene. When a tile is done, its coordinates tell us where to place it.

*[Overlay the tile grid. Highlight two equal-sized tiles, one over the window and one over the furniture.]*

These rectangles contain the same number of pixels. In a ray tracer, they can still take different amounts of time. A ray that misses the scene might return a background color immediately. A ray that hits a surface may lead to more work to calculate lighting or reflections. The exact cost depends on the scene and renderer. Pixel count gives us the size of the output, but it’s only a rough guide to the work needed to produce it.

For our simplified renderer, each tile can read the scene and calculate its own pixels independently. There are calculations within a tile that need to happen in sequence. Another tile can work through its calculations at the same time. That separation gives us a practical place to apply **data parallelism**.

We’ll start with a sequential C# query that renders a set of tiles. Then we’ll use Parallel LINQ to run the same query across CPU cores and measure how much difference it makes. The question we’ll keep coming back to is the one the opening image raises: what determines when the *whole frame* is ready?

*[Visual source. Use the published *Classroom* render by Christophe Seux, listed as CC0 on the official Blender demo page. Add the tile grid and reveal in your slide editor. Label the reveal as an illustration of tile completion. [Blender demo files](https://www.blender.org/download/demo-files/#cycles)]*

## 4–9 min · From a tile grid to a LINQ query

*[Show the grid beside a short table with three columns: tile ID, image coordinates, and dimensions. Highlight a rectangular region of interest and dim the tiles outside it. Then reveal the code.]*

Imagine we’re adjusting the lighting in one part of the frame. We can preview just that region by rendering the tiles that overlap it. If we want the complete frame, we make the region cover the whole image. Both cases use the same query.

```csharp
var renderedTiles = tiles
    .Where(tile => tile.Bounds.Intersects(region))
    .Select(tile => RenderTile(scene, tile, settings))
    .ToArray();
```

This is LINQ, short for *Language Integrated Query*. In this example, it’s a way of describing work over a collection already in memory. We start with the tile descriptions and end with the rendered tiles.

Read the three operations from top to bottom. `Where` keeps tiles whose bounds intersect the requested region. `Select` runs the renderer for each selected tile and returns its pixels along with its position. `ToArray()` collects all of the results in memory. The arrow introduces what we do with the current tile.

*[Follow a single tile from its highlighted row, through the render step, and back to the same position in the frame.]*

For this tile, the renderer receives the scene, the tile bounds, and the render settings. In the simplified CPU ray tracer we’re using for the example, one rendering sample starts by tracing a ray from the camera into the scene to estimate a pixel’s color. With several samples we combine the color estimates. That calculation stays inside `RenderTile`. From the query’s point of view, it’s one function call per tile. The tile result carries its coordinates and the pixel buffer it computed.

The distinction between defining the query and running it matters. If I assign the expression through `Select` to a variable, I’ve described what should happen when the results are requested. At that point the tile rendering is still deferred. `ToArray()` asks for the outputs and runs the work. If we stop our stopwatch before that call, we haven’t measured the rendering.

Notice what the interface tells us about correctness. Each call reads the same scene and settings, writes to its own buffer, and returns a result. It doesn’t need the array index where that result will eventually land. That’s what allows the next change to be so small.

*[References. [Microsoft’s LINQ overview](https://learn.microsoft.com/en-us/dotnet/standard/linq/) · [Introduction to PLINQ](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/introduction-to-plinq)]*

## 9–15 min · Parallel execution and the last tile

*[Put the sequential and parallel queries side by side. Highlight only `.AsParallel()`. Then show a single-worker timeline and reveal three parallel worker lanes beneath it.]*

```csharp
var renderedTiles = tiles.AsParallel()
    .Where(tile => tile.Bounds.Intersects(region))
    .Select(tile => RenderTile(scene, tile, settings))
    .ToArray();
```

`AsParallel()` switches the following operations to their Parallel LINQ implementations. The input, filter, and tile renderer stay the same. PLINQ can partition the collection, have worker threads process the partitions across CPU cores, and collect their results. It decides how to execute the query and can take a sequential path for some query shapes.

In the first timeline, one worker renders each tile in turn. Its finish time includes all of the tile work. In the second timeline, several workers are making progress over the same period. Once we ask for the complete array, what matters is when the last worker finishes and the results have been collected. The time it takes to divide the input and coordinate that work is part of the run too.

*[Show two schematic schedules using the same tiles, with two longer tasks visibly marked. Put both long tasks in one lane in the first schedule and distribute them across lanes in the second. Reveal a vertical line for the finish time of each schedule.]*

Here are two ways to distribute the same six tiles across three workers. Two tiles take eight and seven time units. The other four take two each. Every lane gets two tiles. In the first schedule, the two expensive tiles land in the same lane, so the frame waits fifteen units for that worker. In the second schedule, we put one expensive tile and one short tile in each of two lanes. The longest lane now takes ten units. The image is the same, and the total tile work is the same. The finish time changes because the work is better balanced.

That’s the distinction between dividing the *input* evenly and dividing the *work* evenly. The diagram is deliberately simple. It illustrates how a long-running worker can determine the overall time, rather than describing exactly which worker PLINQ uses for a particular tile.

*[Bring back the partial frame. Highlight one tile that finishes early even though it appears late in the original tile list.]*

We’ve also separated two kinds of order. Tiles have a spatial order in the image. They finish in whatever order the work takes. Since each result knows its coordinates, we can assemble the image correctly even if the collection comes back in a different order. Later we’ll see when preserving the original traversal order is worth asking for explicitly.

For now, we’ve established that the renderer *can* do the work in parallel. The next question is whether the timing justifies it.

*[Visual cue. Label these schedules “illustrative time” and keep them visually distinct from the measured benchmark charts. Draw the lanes as 8 + 7, 2 + 2, 2 + 2 in the first schedule and 8 + 2, 7 + 2, 2 + 2 in the second. The example leaves setup and collection outside the diagram’s finish-time calculation. [Microsoft’s guide to the factors that affect PLINQ speedup](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/understanding-speedup-in-plinq)]*

## 15–23 min · Measuring when PLINQ helps

*[Show two workload settings and keep the timing bars hidden. Use the same scene, resolution, tile grid, and region for both workload settings.]*

The benchmark uses a small CPU ray tracer so we can control the amount of work. Both implementations use the same scene, resolution, tile size, and result format. Within each comparison, the sequential and parallel versions also use the same sampling settings. That way, each pair is doing the same rendering job.

In the first comparison, we calculate one sample per pixel. In the second, we take several samples per pixel and average them. Each additional sample does more computation, but it doesn’t change the number of tiles we have to hand out or the size of the final pixel buffers. It’s a way to increase the work within each tile while holding the output size fixed.

Before I show the timings, take a few seconds to decide where you’d expect PLINQ to make a bigger difference. Think about which costs grow with the number of samples and which costs are still there in both runs.

*[Pause briefly for silent predictions. Reveal the one-sample results.]*

Here’s the one-sample case. Sequential LINQ took **[one-sample LINQ median] ms**, and PLINQ took **[one-sample PLINQ median] ms**. Each bar is the median of several runs. The timer covers the query through `ToArray()`, including tile rendering and collecting the array. Putting those tiles into the final image is a separate step, so these numbers represent the time to produce the complete set of rendered tiles.

*[Read whichever line matches the data.]*

- **If PLINQ was slower:** “At one sample per pixel, the work was small enough on this run that spreading it across workers cost more time overall.”
- **If they were close:** “The medians are close. I’d look at the spread of the measured times before treating either version as the winner.”
- **If PLINQ was faster:** “Even at one sample per pixel, this grid gave parallel execution enough useful work to reduce the elapsed time. The next result tells us how that changes when we do more work per tile.”

*[Reveal the multi-sample results. Use the printed values to compare the charts if each workload has a different axis range.]*

With **[sample count] samples per pixel**, sequential LINQ took **[multi-sample LINQ median] ms**, and PLINQ took **[multi-sample PLINQ median] ms**. For a relative comparison, divide the sequential time by the parallel time. The speedup is **[one-sample speedup]** for the first setting and **[multi-sample speedup]** for the second. Above one means the parallel version finished sooner. A value near one means the timings were close.

*[Choose a line that matches the actual comparison.]*

- **If relative speedup increased:** “The parallel version improved relative to the sequential version as we added samples. That’s consistent with the workers spending more of their time rendering and a smaller share coordinating the work.”
- **If relative speedup stayed similar or decreased:** “More samples didn’t produce a larger relative gain here. I’d inspect how long the individual tiles take and whether we’re keeping the available cores busy before changing another setting.”

*[Show the tile grid next to the chart, with the tile dimensions visible.]*

A useful follow-up would be to hold the scene, resolution, and sample count fixed and change the tile size. Smaller tiles give us more pieces of work to distribute, which may help when some image regions are more expensive. They also mean more tile results and more operations to dispatch and collect. Larger tiles reduce how many pieces we have to manage, but a few expensive blocks of pixels can leave a worker busy after the others finish. I’d measure both on the scene I care about.

I’d also check that the versions produce the same image within each workload. The simple way to do that is to assemble each output by tile coordinates and compare the pixel buffers. If the renderer uses random sampling, I can derive the seed from the pixel and sample indices so the sampled rays don’t depend on which thread runs first. With that check in place, I can interpret the timing difference as a change in execution rather than a change in the image we asked for.

*[Benchmark prep. Use a Release build and a single-threaded tile renderer inside both queries. Alternate sequential and parallel runs after warming both up. Prepare the scene and tile list before timing. Keep image assembly, validation, and disk output outside the timed interval. Record CPU, .NET version, dimensions, tile size, and sample counts. [Microsoft’s PLINQ measurement example](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/how-to-measure-plinq-query-performance)]*

## 23–27 min · Ordering and shared state

*[Show four finished tiles in an order such as bottom-right, top-left, top-right, bottom-left. Then place them on the frame using their coordinates.]*

Here are four tile results in one possible order. I can put each tile in the right place because its location travels with the pixels. For image assembly, I care which tile owns which region. I can accept the results in any order as long as every expected region is present.

Now imagine I’m producing a diagnostic report that’s supposed to list tiles in the same row-by-row order as the input. If that ordering is part of the requirement, I can ask PLINQ to preserve it.

```csharp
var orderedTiles = tiles.AsParallel().AsOrdered()
    .Where(tile => tile.Bounds.Intersects(region))
    .Select(tile => RenderTile(scene, tile, settings))
    .ToArray();
```

`AsOrdered()` constrains the order in which the query produces results. Workers can still render at the same time. Preserving order can add overhead, so it belongs in the benchmark if the application needs it. In this example, the image can be assembled by coordinates and the diagnostic report can choose its own ordering.

Ordering is one concern. Shared mutable state is another. Suppose I change the code so that each call to `RenderTile` adds its output to the same ordinary `List`. Now multiple worker threads can try to update the same list at once. Keeping the scene read-only and returning a private pixel buffer from each call avoids that shared update. PLINQ collects the results, and the next step places them into the frame.

That separation makes the rendering function easier to reason about. I can run a tile on its own with the same inputs and get the same pixels as I would when rendering the full frame. The worker that gets the tile and the order in which it finishes are execution details.

*[References. [Order preservation in PLINQ](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/order-preservation-in-plinq) · [Common PLINQ pitfalls](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/potential-pitfalls-with-plinq)]*

## 27–30 min · From one frame back to the course

*[Return to the opening frame. Fill in the last tile, then show the completed image beside the two benchmark results.]*

At the start, one missing tile kept the frame from being complete. We’ve now seen how to think about that delay. Tiles give us independent work, but the time to produce the full set depends on how that work is distributed and what we pay to organize and collect it.

This is data parallelism on one machine. We apply the same renderer to different pieces of an image using multiple CPU cores. A render farm can use a related decomposition across machines. At that point we also have to decide how to distribute scene data, transfer results, and handle work when a machine fails. PLINQ covers the local query we’ve been looking at today.

If I were using PLINQ for a different problem, I’d look for the same three things. First, identify an independent unit of work. Second, define what it means for the parallel result to match the sequential one. Third, measure the complete operation with representative inputs. For our renderer, those answers were a tile, an image reconstructed by coordinates, and the time to produce the full set of tile buffers.

The change in the code was one call to `AsParallel()`. The design decision was choosing what to parallelize. The benchmark tells us whether that decision saved time on the workload we actually care about.
