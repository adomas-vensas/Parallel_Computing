# Parallel LINQ in C#: When Does Splitting the Work Help?

This is a spoken script for the 30-minute lecture. The first 15 minutes use demonstrations you can do yourself. The first audience prompt comes during the benchmark. Bracketed directions are for you. The benchmark section has a few blanks for your actual measurements.

## 0–4 min · Would more people make this faster?

*[Start with the historical photo full-screen. Hold up a thick stack of envelopes or index cards. Set out three spots on the desk for the piles.]*

I’ve got a thousand envelopes to get through. I’m looking for the ones addressed to Vilnius. If this whole pile is mine, I start at the top and work my way down.

*[Check the first envelope yourself. Then divide the stack into three piles.]*

With three clerks, each of us can take a pile and start at the same time. For a stack this size, I’d take the help.

*[Slide the piles aside. Hold up two envelopes. Start to set one aside for another clerk, then check both yourself.]*

Now there are only two. By the time I hand one over and explain what I’m looking for, I could have checked both. Same job, same rule. A much smaller pile changes my decision.

That’s the trade-off we’re going to look at today. Having more people lets us check more envelopes at once. It also gives us some extra work: dividing the pile, coordinating, and putting the results back together. The same thing can happen when a program spreads a calculation across several CPU cores.

There’s another reason the envelope example works. To check this envelope, I only need to look at *this envelope*. I can do that while somebody else checks theirs. I don’t need to know their result first. That’s what I mean today when I say the work is **independent**.

In a minute I’ll make the equivalent of splitting that pile by adding one line of C#. Then I’ll put a stopwatch on two versions of the same job. First, here’s what the job looks like with just six cards.

*[Visual source: Library of Congress photograph of New York postal clerks, circa 1914–1915. [View the original photo](https://www.loc.gov/pictures/item/2014697413/)]*

## 4–9 min · What does a LINQ query do?

*[Lay out six cards numbered 1 through 6. Keep the code hidden for the first pass. Leave an empty row for the result.]*

Here’s my input. I’m going to do two things to it. First, anything odd goes off the table.

*[Slide 1, 3, and 5 away. Point to the surviving cards.]*

Two, four, six. Now each of these cards is worth twice what it says.

*[Place the result cards 4, 8, and 12 in the empty row. Reveal the code and point to each line as you explain it.]*

Four, eight, twelve. Here’s what those moves look like in C#.

```csharp
var result = numbers
    .Where(n => n % 2 == 0)
    .Select(n => n * 2)
    .ToArray();
```

This is **LINQ**, short for *Language Integrated Query*. For today, think of it as a way to ask for a result from a collection. Our collection is called `numbers`, and it’s already in memory.

Read the code from top to bottom. `Where` asks, “Which items should I keep?” The `n` stands for the number we’re looking at. The percent sign gives the remainder after division. A remainder of zero when we divide by two means the number is even. So this line keeps two, four, and six.

`Select` asks, “What should each of the items I kept turn into?” Here the rule is `n * 2`. Each number turns into double its value.

Finally, `ToArray()` collects the results into an array, which you can picture as the row of result cards.

There’s one detail here that matters for our timing demo. `Where` and `Select` describe the work. If we stopped the code after `Select`, we’d have a query ready to run. When `ToArray()` asks for the results, the query actually goes through the numbers and produces them. So when we get to the stopwatch, we need to measure the part that asks for the results.

*[Point to cards 2 and 6.]*

I can double six while the two card is still sitting there. Six becomes twelve either way. That little bit of independence is what lets me do the next trick.

## 9–15 min · What changes with `AsParallel()`?

*[Show the sequential version first. Reveal the parallel version beside it, with `.AsParallel()` highlighted. Leave the rest of the code aligned so the change is easy to spot.]*

```csharp
var sequential = numbers
    .Where(n => n % 2 == 0)
    .Select(n => n * 2)
    .ToArray();

var parallel = numbers.AsParallel()
    .Where(n => n % 2 == 0)
    .Select(n => n * 2)
    .ToArray();
```

Here’s the change. I added `AsParallel()` to the collection before the rest of the query. That gives us **PLINQ**, or *Parallel LINQ*. The instructions are familiar. Keep the even numbers, double them, and collect the results. What can change is how .NET carries out those instructions.

*[Move the cards into three lanes, with two cards in each lane.]*

Here’s one way to picture a parallel run. PLINQ splits the input into pieces, called **partitions**. Each worker can process a piece. The workers can run on different CPU cores, and their outputs come together in the final array.

Let’s walk through the lanes. The first worker gets one and two. It discards one and turns two into four. The second worker gets three and four, and produces eight. The third gets five and six, and produces twelve. Those calculations can overlap in time because each worker has what it needs to do its own work.

*[Bring the three result cards into one row. Then reset them to the ends of their lanes so you can change the finish order.]*

The cards are a sketch of what could happen. We’re using three lanes so it’s easy to see the pieces. In the program, .NET handles how to divide the input and run the workers. PLINQ can also choose a sequential path for some query shapes.

Now think about what I did with my hands. I moved cards into lanes. Each lane applied the rule. Then I moved the results back into one row. Only the middle step was the work we originally wanted to do. The other steps helped us do that work in parallel, and they took time of their own.

*[Move the result from lane three into the row first, then bring in lanes one and two. Leave 12, 4, 8 visible for a beat.]*

This time the third lane finished first. There’s the twelve, right at the front. Same three values, different order. I’ll leave that row as it is and come back to it after the timings.

*[Optional visual: Show the split-and-join portion of [A1’s fork–join diagram](https://commons.wikimedia.org/wiki/File:Fork_join.svg) alongside your card layout.]*

## 15–23 min · When is PLINQ faster?

*[Show the two workloads. Keep the timing bars hidden until after each prediction.]*

Let’s give the stopwatch something to decide. I’m going to compare ordinary LINQ and PLINQ twice. In each comparison, both versions get the same input and do the same calculation. I’ve timed the query through `ToArray()`, because that’s where we ask for the results. I ran both versions several times and took the middle time, so one unusually fast or slow run doesn’t decide the result.

The first workload is the one you already know. Keep the even numbers and double them. Before I show you the bars, hands up if you think the parallel version wins. You can also just keep your prediction in mind.

*[Give the room a few seconds. Reveal the first pair of bars even if no hands go up.]*

For this input, ordinary LINQ took **[cheap LINQ time]**, and PLINQ took **[cheap PLINQ time]**.

*[Use the line that matches your result.]*

- **If PLINQ was slower:** “Here, multiplying each number was cheap enough that dividing up the work and collecting the results cost more than we saved.”
- **If the times were close:** “Here, using several workers made little practical difference. On this machine, for this input, there wasn’t much to gain from changing the query.”
- **If PLINQ was faster:** “Here, PLINQ did save time, even with a cheap calculation. Let’s see whether the second workload changes the size of that advantage.”

Now let’s give each worker something more substantial to do. In the second workload, we take each input number and count how many primes there are up to that number. For example, up to ten there are four: two, three, five, and seven. Our demo does that count separately for every input.

The query still has the same basic structure. We changed what happens inside `Select`. And we still have independent work. The worker counting primes up to one number doesn’t need the answer from the worker counting up to another.

Keep your first prediction in mind. This time there’s more work inside each item. Let’s see whether that changes which version you’d pick.

*[Pause, then reveal the second pair of bars. Point out the input size and machine shown on the chart.]*

For the prime-counting workload, ordinary LINQ took **[prime LINQ time]**, and PLINQ took **[prime PLINQ time]**.

*[Use the line that matches your result.]*

- **If PLINQ was faster:** “In this run, there was enough calculation to do on each item that spreading it across cores saved time overall. We still paid for dividing up the work and collecting it. The workers saved more time than that cost.”
- **If PLINQ was about the same or slower:** “Even with a heavier calculation, PLINQ didn’t give us a clear win in this run. To find out why, I’d change one thing, such as the input size, and measure again.”

*[Point to all four bars.]*

If I were choosing between these implementations for a real program, I’d use the timing from the workload the program actually runs. A result from my laptop tells me what happened with this input on this machine. A different input size or a different CPU could change the result.

That’s also why adding four workers doesn’t automatically make a query four times as fast. Some of the total time goes into coordinating the work and putting the results together. And if one worker finishes early, it doesn’t make the longest piece finish any sooner. The chart gives us an answer for this particular comparison.

*[Demo prep: Warm up both versions, measure several runs in a Release build, and check that each pair returns the same values regardless of order. Show the median times. [Microsoft’s PLINQ measurement example](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/how-to-measure-plinq-query-performance)]*

## 23–27 min · What can change besides speed?

*[Point back to the row you left on the desk: 12, 4, 8. Place a small marker under the first card.]*

Here’s the row I left on the desk. If I say “add them up,” I get twenty-four. If I say “give me the first result,” I get twelve. Earlier, the first card was four.

The same three values are enough for the sum. If I need the first result *in source order*, the position is part of the answer.

By default, PLINQ generally doesn’t guarantee that these results follow the order of the input. If the query needs to preserve that order, I can ask for it with `AsOrdered()`, immediately after `AsParallel()`.

```csharp
var ordered = numbers.AsParallel().AsOrdered()
    .Where(n => n % 2 == 0)
    .Select(n => n * 2)
    .ToArray();
```

The workers can still process the items in parallel. PLINQ does extra work to return the results in source order. Think of putting a position number on every card before handing it out. The workers can finish whenever they finish. We use those positions when we put the cards back in a row.

There’s one other place where the envelope analogy helps. Imagine that instead of keeping their own results, all three workers are told to write each result into the next blank spot on a single sheet. Two workers might both see the same blank spot and try to write there at the same time.

In code, you can get a similar problem if every worker tries to add to the same ordinary list. Our `Select` avoids it by calculating a value for its own number and returning it. PLINQ then handles collecting the results. When you look at a query you might parallelize, ask whether each item can be processed on its own or whether the code also changes something the workers share.

*[Technical references: [Order preservation in PLINQ](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/order-preservation-in-plinq) and [pitfalls to avoid with PLINQ](https://learn.microsoft.com/en-us/dotnet/standard/parallel-programming/potential-pitfalls-with-plinq).]*

## 27–30 min · Close with a choice

*[Show two options side by side. On the left, ten numbered cards. On the right, a grid of simulation inputs.]*

I’ll leave you with two jobs. Job one is to double ten numbers. Job two is to run a computationally expensive simulation on thousands of different inputs, where each simulation can run independently. Pick the one you’d try with PLINQ first.

*[Pause for a silent choice, then highlight the simulation grid.]*

I’d try the simulations. Each input gives a worker a substantial piece of work, and the worker can do it independently. With ten quick multiplications, there’s very little work to divide in the first place. I’d still measure the simulations before deciding which version to use.

This is an example of **data parallelism**. We apply the same operation to different pieces of data at the same time. In the context of this course, PLINQ is an example of doing that across CPU cores on a single machine.

*[Hold up the two envelopes again, then lift the larger stack.]*

So when you see `AsParallel()`, think back to these piles. Can the items be handled independently? Is there enough work to make splitting the pile worthwhile? And do the results need to come back in a particular order?

Those questions tell you where to try PLINQ. The stopwatch tells you whether it helped.
