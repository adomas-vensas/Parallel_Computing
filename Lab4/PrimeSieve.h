#ifndef PRIME_SIEVE_H
#define PRIME_SIEVE_H

#include <stdbool.h>

// Default number of odd numbers per segment (262,144 bytes, fits in the CPU L2 cache).
enum { DefaultSegmentSize = 262144 };

// Counts primes <= n. Every rank must call this function. The result is valid on rank 0.
long long CountPrimes(long long n, int rank, int processCount, int segmentSize, bool debug);

#endif
