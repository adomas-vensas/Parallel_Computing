# Revision plan for the PLINQ presentation

The talk will use one question to connect the examples: **What can PLINQ change about a query besides how long it takes?** The Classroom renderer gives us a recognizable workload, visible partial results, and output we can verify. The lecture will spend most of its time on query execution, ordering, responsiveness, and aggregation.

## What to change in the speech

- Keep the first minute visual. Show the frame with one tile missing, then explain the renderer in three steps: divide the image into tiles, compute each tile’s pixels from the same read-only scene, and place the pixels by coordinates.
- Combine images **05 and 06**. Put the region grid beside the small LINQ query. Keep the coordinate table and full single-tile walkthrough as backup material. In the main talk, describe `RenderTile` as one CPU-heavy call that returns a location and a pixel buffer.
- Keep the sequential and PLINQ code comparison. Move directly from `AsParallel()` to **partition → execute → merge**. Reuse image **10** to show the measured worker activity and distinguish tile completion from query completion. Keep image **11** as a quick illustration of why equal numbers of tiles can still result in unequal work.
- Move the practical PLINQ choices into the middle of the talk. Give each one a rendering decision, the operator that expresses it, and an observable result. Use the existing benchmark near the end to put one performance result in context.

## Proposed 30-minute running order

| Time | What to teach | What to show |
|---|---|---|
| **0–3 min** | Define the work and the question. Each tile can be computed independently. PLINQ gives us choices about how that work runs and how results come back. | Opening Classroom frame, then the combined region-and-query visual. |
| **3–8 min** | Explain deferred execution, the `ParallelQuery<T>` returned by `AsParallel()`, and what partitioning, workers, and merging do. | Side-by-side query code and the real worker trace. Keep the six-tile load-balance model brief. |
| **8–15 min** | Compare sequential LINQ with PLINQ. Limit the degree of parallelism, then cancel a run. Explain the difference between setting a concurrency limit and observing how many workers actually participate. | Run the same frame with default PLINQ and a limit of two. Start a heavier run and use **Reset** to demonstrate cancellation. This section stays speaker-led. |
| **15–20 min** | Explain when source order matters. Ask for a silent prediction before comparing a complete frame with a preview that takes a prefix of the tile list. | Compare **Preserve input order** with **Allow any order**. Show the tile IDs that reach the consumer and the positions they fill. |
| **20–24 min** | Explain that a worker finishing a tile and the consumer receiving that tile are separate events. Compare time to the first result with total query time. | Run an incremental preview and a fully buffered preview with the same render settings. |
| **24–27 min** | Show what else you can do with the pixels through a parallel reduction. Briefly explain the worker-local counts and the final combination. | Build a luminance histogram from an already-rendered frame and compare it with a sequential reference. |
| **27–30 min** | Review the speedup benchmark and the trade-offs. Answer “Should you use PLINQ for image rendering?” using the measured workload and the needs of the query. | Existing benchmark and closing frame. Keep the punchline about measuring your own scenes. |

## How I’d change the demo

I’d keep the existing preview and bottom toolbar. Add four named scenarios: **Execution**, **Ordering**, **Preview delivery**, and **Pixel analysis**. Each scenario would show the query it runs and only the controls relevant to that example. The main talk would have one control or comparison per teaching point. The additional operators could live under **More examples** or in backup slides, where there’s room to explain their trade-offs.

| Where | PLINQ API | Rendering use case and what the audience sees |
|---|---|---|
| **Execution** | `AsParallel()`, `WithDegreeOfParallelism()` | Render the same tiles sequentially, with default PLINQ, and with a cap of two concurrent tasks. Highlight the query change and show elapsed time, tile activity, and the matching image fingerprint. The cap sets a maximum, and the displayed worker count describes what happened in that run. |
| **Execution** | `WithCancellation()` | Reuse **Reset** to cancel an expensive preview. Show the existing token in the actual query. Explain that the renderer also checks the token during tile work so cancellation can be responsive. |
| **Ordering** | `AsOrdered()`, `AsUnordered()` | Assemble a whole frame by coordinates, then request the first 12 tiles in row-major input order. Show that `AsOrdered().Take(12)` guarantees that prefix. An unordered `Take(12)` permits any 12 tiles and can happen to give the same result. Once an ordered stage has selected the required tiles, `AsUnordered()` can drop the ordering requirement for later image assembly. |
| **Preview delivery** | `WithMergeOptions()` | Compare `NotBuffered` and `FullyBuffered` while a consumer enumerates the same unordered query with `foreach`. Put **first tile received** and **all tiles received** beside the image. Keep the current worker-completion callback out of this comparison. It fires inside the renderer, before PLINQ’s merge step. |
| **Pixel analysis** | PLINQ’s `Aggregate()` overload | Build a luminance histogram from cached tile pixels. Each partition counts into its own bins. Combine those bins at the end and check that all counts match the sequential calculation, including pixels in the shorter edge tiles. |
| **More examples** | `ForAll()` | Send tile results directly to a thread-safe queue from the query workers. Use the existing UI thread to paint the image. Compare this with consuming a merged result stream through `foreach`. |
| **More examples** | `AsSequential()` | Switch to ordinary LINQ for the last part of a pipeline, such as writing diagnostic records through a writer that one consumer owns. Preserve input order separately if the report requires it. |
| **More examples** | `WithExecutionMode()` | Explain why PLINQ may choose a sequential strategy for some query shapes. If the demo can reproduce a clear case, let the audience compare default execution with `ForceParallelism` and inspect the timing. A forced strategy can cost more. |

## What to explain under the hood

Use the measured trace for the main explanation. Start with the tile array, show how PLINQ can partition it, and follow a tile from a worker to the result collector. Draw one timeline with **tile finished**, **consumer received tile**, and **preview painted tile**. The first is a renderer event, the second is a query event, and the third is a UI event. That gives ordering and buffering a concrete meaning.

Explain that PLINQ defers work until a consumer asks for results through an operation such as `ToArray()`, `foreach`, or `ForAll()`. Partitioning, coordination, and collection contribute to the elapsed time. The exact schedule depends on the source, operators, and runtime. In particular, merge options are hints for supported query shapes. An operator such as `OrderBy` still has to buffer enough data to sort it. [Microsoft’s PLINQ overview](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/introduction-to-plinq) · [Order preservation](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/order-preservation-in-plinq) · [Merge options](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/merge-options-in-plinq)

## Build and rehearsal order

1. **Simplify the opening.** Combine the region and query visuals, revise the timed speech, and keep the rendering explanation within about a minute.
2. **Build the execution and ordering examples.** Reuse the current renderer, reset behavior, validation, and query display. Check image equivalence for complete renders and compare ordered prefixes against the sequential result.
3. **Build the buffered preview comparison.** Record worker completion and consumer delivery separately. Check tile coverage, cancellation, and that both modes can be rerun after resetting.
4. **Add the histogram and backup examples.** Verify the bins against a sequential reference. Put advanced examples in backup material if they don’t fit comfortably.
5. **Rehearse on the presentation machine.** Use the same input and settings within each comparison. Measure benchmark runs with preview updates turned off, and keep those medians separate from live timings. Keep screenshots of the measured trace and preview states so the explanation still works if any live result varies. [Microsoft’s guide to measuring PLINQ query performance](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/how-to-measure-plinq-query-performance)

By the end, students should be able to explain where the parallel work happens, predict when ordering or buffering changes the result they see, and choose a PLINQ option for a concrete rendering problem.
