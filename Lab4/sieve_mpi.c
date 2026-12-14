/*
 * Author: Adomas Vensas
 * Assignment: 4 (problem 4 of assignment 3, MPI version; student id 2_525_104)
 *
 * DESCRIPTION
 *   Counts prime numbers <= N with the Sieve of Eratosthenes on a distributed-memory system (MPI).
 *
 * PARALLELIZATION
 *   - Rank 0 computes the base primes up to sqrt(N) sequentially and broadcasts them to all ranks.
 *   - The odd numbers in [1, N] are split into fixed-size segments that fit in the CPU cache.
 *   - Ranks take segments cyclically. Rank r takes segments r, r+P, r+2P, ... for P processes.
 *   - Each rank keeps its own segment buffer and local prime counter. MPI_Reduce adds the counts.
 *
 * HOW TO BUILD AND RUN (MIF HPC cluster, see Lab4.sh)
 *   module load openmpi
 *   mpicc -O2 -std=c11 -o sieve_mpi sieve_mpi.c PrimeSieve.c -lm
 *   mpirun -n P ./sieve_mpi [N] [segmentSize] [repeats] [-v]
 *       N            find primes <= N                      (default 1_000_000_000)
 *       segmentSize  odd numbers per segment (grain size)  (default 262_144)
 *       repeats      runs; the best time is reported       (default 1)
 *       -v           protocol: each rank logs its work (use a small N)
 *   e.g. mpirun -n 4 ./sieve_mpi 200 16 1 -v
 *        mpirun -n 256 ./sieve_mpi 100000000000 262144 3
 *        (N = 100_000_000_000, segment size = 262_144)
 *   The last output line "RESULT,N,segment,processes,time_ms,primes" is collected by Lab4.sh.
 */
#include "PrimeSieve.h"

#include <mpi.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define DEFAULT_N 1000000000LL  // 1_000_000_000

// Known values of pi(10^k), used to check the result when N is a power of ten.
static const long long KnownPi[] = {
    0,
    4,
    25,
    168,
    1229,            // 1_229
    9592,            // 9_592
    78498,           // 78_498
    664579,          // 664_579
    5761455,         // 5_761_455
    50847534,        // 50_847_534
    455052511,       // 455_052_511
    4118054813LL,    // 4_118_054_813
    37607912018LL,   // 37_607_912_018
    346065536839LL   // 346_065_536_839
};

static double Measure(long long n, int rank, int processCount, int segmentSize, int repeats, bool debug,
                      long long *primes);

int main(int argc, char **argv)
{
    // Set up MPI so the processes can work together.
    MPI_Init(&argc, &argv);
    int rank, processCount;
    // Find this process's ID number, called its rank. The numbers start at 0.
    MPI_Comm_rank(MPI_COMM_WORLD, &rank);
    // Find out how many processes are running the sieve.
    MPI_Comm_size(MPI_COMM_WORLD, &processCount);

    long long n = DEFAULT_N;
    int segmentSize = DefaultSegmentSize;
    int repeats = 1;
    bool debug = false;
    // Positional arguments N, segmentSize, repeats. "-v" may appear anywhere.
    int position = 0;
    for (int i = 1; i < argc; i++)
    {
        if (strcmp(argv[i], "-v") == 0)
        {
            debug = true;
            continue;
        }

        switch (position++)
        {
        case 0:
            n = atoll(argv[i]);
            break;
        case 1:
            segmentSize = atoi(argv[i]);
            break;
        case 2:
            repeats = atoi(argv[i]);
            break;
        }
    }

    long long primes = 0;
    double best = Measure(n, rank, processCount, segmentSize, repeats, debug, &primes);

    if (rank == 0)
    {
        // Compare with pi(10^k) when N is a power of ten.
        const char *check = "";
        long long power = 10;
        for (size_t k = 1; k < sizeof KnownPi / sizeof KnownPi[0]; k++, power *= 10)
        {
            if (n == power)
            {
                check = primes == KnownPi[k] ? " (correct)" : " (WRONG!)";
            }
        }

        printf("N = %lld, processes = %d, segment = %d, repeats = %d\n", n, processCount, segmentSize, repeats);
        printf("Primes <= %lld: %lld%s\n", n, primes, check);
        // Convert seconds to milliseconds at 1_000 ms per second.
        printf("Best time: %.3f ms\n", best * 1000);
        printf("RESULT,%lld,%d,%d,%.3f,%lld\n", n, segmentSize, processCount, best * 1000, primes);
    }

    // Tell MPI this process is done and let it clean up.
    MPI_Finalize();
    return 0;
}

static double Measure(long long n, int rank, int processCount, int segmentSize, int repeats, bool debug,
                      long long *primes)
{
    // Best (smallest) time seen so far.
    double best = 0;
    for (int r = 0; r < repeats; r++)
    {
        // Wait for all processes so they can start timing together.
        MPI_Barrier(MPI_COMM_WORLD);
        // Note the time right before this process starts counting primes.
        double start = MPI_Wtime();
        *primes = CountPrimes(n, rank, processCount, segmentSize, debug);
        // Check the time again to see how many seconds this process took.
        double elapsed = MPI_Wtime() - start;

        double slowest;
        // Compare everyone's times and give the longest time to process 0.
        MPI_Reduce(&elapsed, &slowest, 1, MPI_DOUBLE, MPI_MAX, 0, MPI_COMM_WORLD);
        // Process 0 keeps the best time across all runs.
        if (rank == 0 && (r == 0 || slowest < best))
        {
            best = slowest;
        }
    }

    return best;
}
