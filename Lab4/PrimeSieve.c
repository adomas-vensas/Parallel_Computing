#include "PrimeSieve.h"

#include <math.h>
#include <mpi.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

// Parallel segmented Sieve of Eratosthenes. Only odd numbers are stored: index i stands for number 2i+1.

// In debug mode print at most this many primes per segment.
enum { DebugMaxPrimesShown = 15 };
// Space for the 64-bit prime values, their separators, and the final ellipsis.
enum { DebugPrimesBufferSize = DebugMaxPrimesShown * 24 };

static int SieveSegment(long long low, int length, const int *basePrimes, int baseCount, bool *composite);
static void SegmentPrimes(long long low, int length, const bool *composite, char *shown);
static int IntSqrt(long long n);

// Classic sequential sieve. Returns all primes <= limit in an array the caller frees.
static int *SimpleSieve(int limit, int *count)
{
    // composite[x] == true means x has been crossed out (it is not prime).
    bool *composite = calloc((size_t)limit + 1, sizeof(*composite));
    // Primes found so far, in increasing order.
    int *primes = malloc(((size_t)limit / 2 + 2) * sizeof(*primes));
    if (composite == NULL || primes == NULL)
    {
        fprintf(stderr, "[Rank 0] Could not allocate the base sieve buffers.\n");
        // Stop all processes because process 0 ran out of room for the first sieve.
        MPI_Abort(MPI_COMM_WORLD, EXIT_FAILURE);
    }

    int found = 0;
    // Walk over every candidate starting from the first prime, 2.
    for (int i = 2; i <= limit; i++)
    {
        // Already crossed out by a smaller prime -> not prime, skip it.
        if (composite[i])
        {
            continue;
        }

        // Not crossed out -> i is prime.
        primes[found++] = i;
        // Cross out multiples of i; smaller multiples were already crossed out by smaller primes, so start at i*i.
        for (long long j = (long long)i * i; j <= limit; j += i)
        {
            composite[j] = true;
        }
    }

    free(composite);
    *count = found;
    return primes;
}

// Base primes up to sqrt(n) are found on rank 0, then odd-number segments are assigned cyclically.
long long CountPrimes(long long n, int rank, int processCount, int segmentSize, bool debug)
{
    // There are no primes below 2.
    if (n < 2)
    {
        return 0;
    }

    // Every composite number <= n has a prime factor <= sqrt(n), so these primes are enough to sieve everything.
    int limit = IntSqrt(n);
    int baseCount = 0;
    int *basePrimes = NULL;
    if (rank == 0)
    {
        basePrimes = SimpleSieve(limit, &baseCount);
    }

    // Process 0 tells everyone how many small primes to make room for.
    MPI_Bcast(&baseCount, 1, MPI_INT, 0, MPI_COMM_WORLD);
    if (rank != 0)
    {
        // Keep a valid buffer even when there are no base primes.
        basePrimes = malloc(((size_t)baseCount + 1) * sizeof(*basePrimes));
        if (basePrimes == NULL)
        {
            fprintf(stderr, "[Rank %d] Could not allocate the base prime buffer.\n", rank);
            // Stop all processes if one cannot make room for the list of small primes.
            MPI_Abort(MPI_COMM_WORLD, EXIT_FAILURE);
        }
    }
    // Process 0 sends the same list of small primes to every other process.
    MPI_Bcast(basePrimes, baseCount, MPI_INT, 0, MPI_COMM_WORLD);

    // Number of odd numbers in [1, n]; only those are stored (index i = number 2i+1).
    long long oddCount = (n + 1) / 2;
    // Number of segments, rounded up so the last, possibly shorter, segment is included.
    long long segmentCount = (oddCount + segmentSize - 1) / segmentSize;

    // Debug protocol: show the sequential preparation step.
    if (debug && rank == 0)
    {
        printf("[Rank 0] %d base primes <= %d sent to %d processes; "
               "%lld odd numbers split into %lld segments of %d; prime 2 counted directly\n",
               baseCount, limit, processCount, oddCount, segmentCount, segmentSize);
        fflush(stdout);
    }

    // Private buffer for one segment, allocated once per rank and reused.
    bool *composite = malloc((size_t)segmentSize * sizeof(*composite));
    if (composite == NULL)
    {
        fprintf(stderr, "[Rank %d] Could not allocate the segment buffer.\n", rank);
        // Stop all processes if one cannot make room to sieve its part of the numbers.
        MPI_Abort(MPI_COMM_WORLD, EXIT_FAILURE);
    }

    // Private prime counter, so ranks only combine their counts once at the end.
    long long local = 0;
    // Cyclic work distribution: rank r takes segments r, r + processCount, r + 2 * processCount, ...
    for (long long segment = rank; segment < segmentCount; segment += processCount)
    {
        // First odd-number index in this segment.
        long long low = segment * segmentSize;
        // Segment length; the last segment may be shorter than segmentSize.
        int length = (int)(oddCount - low < segmentSize ? oddCount - low : segmentSize);
        if (debug)
        {
            printf("[Rank %d] took segment %lld: odd numbers %lld..%lld\n",
                   rank, segment, 2 * low + 1, 2 * (low + length - 1) + 1);
            fflush(stdout);
        }

        // Cross out composites in this segment and count what is left (the primes).
        int found = SieveSegment(low, length, basePrimes, baseCount, composite);
        // Add to this rank's private count.
        local += found;
        if (debug)
        {
            char shown[DebugPrimesBufferSize];
            SegmentPrimes(low, length, composite, shown);
            printf("[Rank %d] segment %lld done: %d primes [%s], local total %lld\n",
                   rank, segment, found, shown, local);
            fflush(stdout);
        }
    }

    if (debug)
    {
        printf("[Rank %d] no segments left, sending local total %lld to rank 0\n", rank, local);
        fflush(stdout);
    }

    long long total = 0;
    // Add up the prime counts from all processes and give the total to process 0.
    MPI_Reduce(&local, &total, 1, MPI_LONG_LONG_INT, MPI_SUM, 0, MPI_COMM_WORLD);
    free(composite);
    free(basePrimes);

    // Prime 2 is counted directly because it is not stored in the odd-only array.
    return total + 1;
}

// Sieves odd-number indices [low, low + length) and returns the number of primes among them.
static int SieveSegment(long long low, int length, const int *basePrimes, int baseCount, bool *composite)
{
    // Reset the reused buffer: nothing is crossed out yet in this segment.
    memset(composite, 0, (size_t)length * sizeof(*composite));
    // Smallest odd number in this segment.
    long long lowNumber = 2 * low + 1;
    // Largest odd number in this segment.
    long long highNumber = 2 * (low + length - 1) + 1;

    // Cross out multiples of every base prime.
    for (int k = 0; k < baseCount; k++)
    {
        int p = basePrimes[k];
        // Even numbers are not stored, so prime 2 has nothing to cross out.
        if (p == 2)
        {
            continue;
        }

        // Smaller multiples of p have a smaller prime factor and are crossed out by that prime.
        long long start = (long long)p * p;
        // p*p is already past this segment, and so are the squares of all larger primes - stop.
        if (start > highNumber)
        {
            break;
        }

        // p*p is before this segment: find the first multiple of p inside it instead.
        if (start < lowNumber)
        {
            // Round lowNumber up to the nearest multiple of p.
            start = (lowNumber + p - 1) / p * p;
            // Even multiples are not stored; the next multiple (start + p) is odd.
            if ((start & 1) == 0)
            {
                start += p;
            }
        }

        // Only odd numbers are stored, so number x sits at position (x - 1) / 2 (e.g. 9 is at position 4).
        long long index = (start - 1) / 2;
        // This rank's array holds only the current segment, so subtract where the segment starts.
        long long localIndex = index - low;
        // Cross out every odd multiple of p. In the odd-only array they are exactly p places apart.
        for (long long i = localIndex; i < length; i += p)
        {
            composite[i] = true;
        }
    }

    // Count the numbers that were never crossed out - those are primes.
    int count = 0;
    for (int i = 0; i < length; i++)
    {
        if (!composite[i])
        {
            count++;
        }
    }

    // Index 0 is number 1, which is not prime.
    return low == 0 ? count - 1 : count;
}

// Debug helper: lists the primes found in a sieved segment (at most DebugMaxPrimesShown).
static void SegmentPrimes(long long low, int length, const bool *composite, char *shown)
{
    size_t used = 0;
    int shownCount = 0;
    shown[0] = '\0';

    // Skip index 0 in the first segment, because it stands for number 1.
    for (int i = low == 0 ? 1 : 0; i < length; i++)
    {
        if (composite[i])
        {
            continue;
        }

        // Add "..." if some primes were left out.
        if (shownCount == DebugMaxPrimesShown)
        {
            snprintf(shown + used, DebugPrimesBufferSize - used, ", ...");
            break;
        }

        // Convert the segment index back to the actual odd number and append it to the list.
        long long prime = 2 * (low + i) + 1;
        used += (size_t)snprintf(shown + used, DebugPrimesBufferSize - used,
                                "%s%lld", shownCount == 0 ? "" : ", ", prime);
        shownCount++;
    }
}

// Integer square root: largest r such that r*r does not exceed n for the lab's input sizes.
static int IntSqrt(long long n)
{
    return (int)sqrt((double)n);
}
