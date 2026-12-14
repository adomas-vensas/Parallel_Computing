/*
 * Author: Adomas Vensas
 * Assignment: 4 (problem 4 of assignment 3, MPI version; student id 2525104)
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
 *       N            find primes <= N                      (default 1,000,000,000)
 *       segmentSize  odd numbers per segment (grain size)  (default 262,144)
 *       repeats      runs; the best time is reported       (default 1)
 *       -v           protocol: each rank logs its work (use a small N)
 *   e.g. mpirun -n 4 ./sieve_mpi 200 16 1 -v
 *        mpirun -n 256 ./sieve_mpi 100000000000 262144 3
 *   The last output line "RESULT,N,segment,processes,time_ms,primes" is collected by Lab4.sh.
 */
#include "PrimeSieve.h"

#include <mpi.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define DEFAULT_N 1000000000LL

// Known values of pi(10^k), used to check the result when N is a power of ten.
static const long long KnownPi[] = {0, 4, 25, 168, 1229, 9592, 78498, 664579, 5761455, 50847534,
                                    455052511, 4118054813LL, 37607912018LL, 346065536839LL};

static double Measure(long long n, int rank, int processCount, int segmentSize, int repeats, bool debug,
                      long long *primes);

int main(int argc, char **argv)
{
    MPI_Init(&argc, &argv);
    int rank, processCount;
    MPI_Comm_rank(MPI_COMM_WORLD, &rank);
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
        printf("Best time: %.3f ms\n", best * 1000);
        printf("RESULT,%lld,%d,%d,%.3f,%lld\n", n, segmentSize, processCount, best * 1000, primes);
    }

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
        // Time one full run of the parallel sieve, starting all ranks together.
        MPI_Barrier(MPI_COMM_WORLD);
        double start = MPI_Wtime();
        *primes = CountPrimes(n, rank, processCount, segmentSize, debug);
        double elapsed = MPI_Wtime() - start;

        // Rank 0 measures the run by the time of the slowest rank and keeps the fastest run.
        double slowest;
        MPI_Reduce(&elapsed, &slowest, 1, MPI_DOUBLE, MPI_MAX, 0, MPI_COMM_WORLD);
        if (rank == 0 && (r == 0 || slowest < best))
        {
            best = slowest;
        }
    }

    return best;
}
