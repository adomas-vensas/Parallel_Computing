/*
 * Author: Adomas Vensas
 * Assignment: 4 (problem 4 of assignment 3, MPI version; student id 2525104)
 *
 * DESCRIPTION
 *   Counts prime numbers <= N with the Sieve of Eratosthenes on a distributed-memory system (MPI).
 *
 * PARALLELIZATION
 *   - Rank 0 finds the base primes up to sqrt(N) with a simple sieve and sends them to every
 *     process with MPI_Bcast (a few KB, the only data that has to be distributed).
 *   - Only odd numbers are stored (index i stands for number 2i+1). They are split into segments
 *     of a fixed size (the grain) that fit in the CPU cache.
 *   - Segments are dealt out cyclically: rank r sieves segments r, r+P, r+2P, ... Every segment
 *     takes about the same time, so the work is balanced without any messages during the sieving.
 *   - Each process counts the primes in its own segments; MPI_Reduce(SUM) adds the counts on rank 0.
 *
 * HOW TO BUILD AND RUN (MIF HPC cluster, see Lab4.sh)
 *   module load openmpi
 *   mpicc -O2 -o sieve_mpi sieve_mpi.c -lm
 *   mpirun -n P ./sieve_mpi [N] [segmentSize] [repeats] [-v]
 *       N            find primes <= N                      (default 1,000,000,000)
 *       segmentSize  odd numbers per segment (grain size)  (default 262,144)
 *       repeats      runs; the best time is reported       (default 1)
 *       -v           protocol: every process prints the segments it sieves (use a small N)
 *   e.g. mpirun -n 4 ./sieve_mpi 200 16 1 -v
 *        mpirun -n 256 ./sieve_mpi 100000000000 262144 3
 *   The last output line "RESULT,N,segment,processes,time_ms,primes" is collected by Lab4.sh.
 */
#include <math.h>
#include <mpi.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define DEFAULT_N 1000000000LL
#define DEFAULT_SEGMENT 262144

/* Known values of pi(10^k), used to check the result when N is a power of ten. */
static const long long KnownPi[] = {0, 4, 25, 168, 1229, 9592, 78498, 664579, 5761455, 50847534,
                                    455052511, 4118054813LL, 37607912018LL, 346065536839LL};

/* Classic sequential sieve. Returns all primes <= limit (caller frees), their number in *count. */
static int *simple_sieve(int limit, int *count)
{
    unsigned char *composite = calloc((size_t)limit + 1, 1);
    int *primes = malloc(sizeof(int) * ((size_t)limit / 2 + 2));
    int found = 0;
    for (int i = 2; i <= limit; i++)
    {
        if (composite[i])
            continue;
        primes[found++] = i;
        /* Smaller multiples were already crossed out by smaller primes, so start at i*i. */
        for (long long j = (long long)i * i; j <= limit; j += i)
            composite[j] = 1;
    }
    free(composite);
    *count = found;
    return primes;
}

/* Sieves odd-number indices [low, low + length) and returns the number of primes among them. */
static int sieve_segment(long long low, int length, const int *base, int baseCount, unsigned char *composite)
{
    memset(composite, 0, (size_t)length);
    long long lowNumber = 2 * low + 1;
    long long highNumber = 2 * (low + length - 1) + 1;

    /* base[0] == 2 is skipped: even numbers are not stored. */
    for (int k = 1; k < baseCount; k++)
    {
        long long p = base[k];
        long long start = p * p;
        /* p*p is past this segment, and so are the squares of all larger primes. */
        if (start > highNumber)
            break;
        /* p*p is before this segment: take the first odd multiple of p inside it. */
        if (start < lowNumber)
        {
            start = (lowNumber + p - 1) / p * p;
            if ((start & 1) == 0)
                start += p;
        }
        /* Number x is at odd index (x - 1) / 2; odd multiples of p are p indices apart. */
        for (long long i = (start - 1) / 2 - low; i < length; i += p)
            composite[i] = 1;
    }

    int count = 0;
    for (int i = 0; i < length; i++)
        count += !composite[i];
    /* Index 0 is number 1, which is not prime. */
    return low == 0 ? count - 1 : count;
}

/* Counts primes <= n. Must be called by every process; the result is valid on rank 0 only. */
static long long count_primes(long long n, int segment, int rank, int size, int verbose)
{
    if (n < 2)
        return 0;

    /* Every composite <= n has a prime factor <= sqrt(n), so these primes are enough. */
    int limit = (int)sqrt((double)n);
    int baseCount = 0;
    int *base = NULL;
    if (rank == 0)
        base = simple_sieve(limit, &baseCount);
    /* Send the base primes from rank 0 to everyone: first how many, then the primes themselves. */
    MPI_Bcast(&baseCount, 1, MPI_INT, 0, MPI_COMM_WORLD);
    if (rank != 0)
        base = malloc(sizeof(int) * ((size_t)baseCount + 1));
    MPI_Bcast(base, baseCount, MPI_INT, 0, MPI_COMM_WORLD);

    long long oddCount = (n + 1) / 2;
    long long segmentCount = (oddCount + segment - 1) / segment;
    if (verbose && rank == 0)
    {
        printf("[Rank 0] %d base primes <= %d sent to %d processes; %lld odd numbers in %lld segments of %d\n",
               baseCount, limit, size, oddCount, segmentCount, segment);
        fflush(stdout);
    }

    /* Private segment buffer and prime counter of this process. */
    unsigned char *composite = malloc((size_t)segment);
    long long local = 0;
    /* Cyclic distribution: rank r takes segments r, r + P, r + 2P, ... */
    for (long long s = rank; s < segmentCount; s += size)
    {
        long long low = s * segment;
        int length = (int)(oddCount - low < segment ? oddCount - low : segment);
        int found = sieve_segment(low, length, base, baseCount, composite);
        local += found;
        if (verbose)
        {
            printf("[Rank %d] segment %lld: odd numbers %lld..%lld -> %d primes, local total %lld\n",
                   rank, s, 2 * low + 1, 2 * (low + length - 1) + 1, found, local);
            fflush(stdout);
        }
    }
    if (verbose)
    {
        printf("[Rank %d] done, sending local total %lld to rank 0\n", rank, local);
        fflush(stdout);
    }

    /* Add all local counts on rank 0; +1 for prime 2, which is not stored. */
    long long total = 0;
    MPI_Reduce(&local, &total, 1, MPI_LONG_LONG, MPI_SUM, 0, MPI_COMM_WORLD);
    free(composite);
    free(base);
    return total + 1;
}

int main(int argc, char **argv)
{
    MPI_Init(&argc, &argv);
    int rank, size;
    MPI_Comm_rank(MPI_COMM_WORLD, &rank);
    MPI_Comm_size(MPI_COMM_WORLD, &size);

    long long n = DEFAULT_N;
    int segment = DEFAULT_SEGMENT;
    int repeats = 1;
    int verbose = 0;
    /* Positional arguments N, segmentSize, repeats; "-v" may appear anywhere. */
    int position = 0;
    for (int i = 1; i < argc; i++)
    {
        if (strcmp(argv[i], "-v") == 0)
        {
            verbose = 1;
            continue;
        }
        switch (position++)
        {
        case 0: n = atoll(argv[i]); break;
        case 1: segment = atoi(argv[i]); break;
        case 2: repeats = atoi(argv[i]); break;
        }
    }

    double best = 0;
    long long primes = 0;
    for (int r = 0; r < repeats; r++)
    {
        /* Start all processes together, stop when the slowest one has finished. */
        MPI_Barrier(MPI_COMM_WORLD);
        double start = MPI_Wtime();
        primes = count_primes(n, segment, rank, size, verbose);
        double elapsed = MPI_Wtime() - start;
        double slowest;
        MPI_Reduce(&elapsed, &slowest, 1, MPI_DOUBLE, MPI_MAX, 0, MPI_COMM_WORLD);
        if (r == 0 || slowest < best)
            best = slowest;
    }

    if (rank == 0)
    {
        /* Compare with pi(10^k) when N is a power of ten. */
        const char *check = "";
        long long power = 10;
        for (int k = 1; k < (int)(sizeof KnownPi / sizeof KnownPi[0]); k++, power *= 10)
            if (n == power)
                check = primes == KnownPi[k] ? " (correct)" : " (WRONG!)";
        printf("N = %lld, processes = %d, segment = %d, repeats = %d\n", n, size, segment, repeats);
        printf("Primes <= %lld: %lld%s\n", n, primes, check);
        printf("Best time: %.3f ms\n", best * 1000);
        printf("RESULT,%lld,%d,%d,%.3f,%lld\n", n, segment, size, best * 1000, primes);
    }

    MPI_Finalize();
    return 0;
}
