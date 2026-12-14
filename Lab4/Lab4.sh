#!/bin/bash
#SBATCH -p main
#SBATCH -n256
#SBATCH -t 04:00:00
#SBATCH -o lab4-%j.out
# Lab 4: speedup of the MPI Sieve of Eratosthenes with 1..256 processes.
# Submit from the directory with sieve_mpi.c:  sbatch Lab4.sh
# Output: lab4-<jobid>.out (full log) and results.csv (for the report).

module load openmpi
mpicc -O2 -std=c11 -o sieve_mpi sieve_mpi.c PrimeSieve.c -lm || exit 1

PROCS="1 2 4 8 16 32 64 128 256"
REPEATS=3
SIZES="1000000000 10000000000 100000000000"
GRAIN_N=10000000000
SEGMENTS="4096 16384 65536 262144 1048576 4194304 16777216"
DEFAULT_SEGMENT=262144

# Test system description for the report.
echo "Nodes: $SLURM_JOB_NODELIST ($SLURM_JOB_NUM_NODES), tasks: $SLURM_NTASKS"
lscpu | grep -E 'Model name|^CPU\(s\)|Socket|Core|Thread'
mpirun --version | head -1

# Short protocol: which process sieves which segments.
echo; echo "=== Protocol (N = 200, 4 processes) ==="
mpirun -n 4 ./sieve_mpi 200 16 1 -v

echo "experiment,N,segment,processes,time_ms,primes" > results.csv

# run <experiment> <N> <segment>: one line per process count.
run() {
    echo; echo "=== $1: N = $2, segment = $3 ==="
    for P in $PROCS; do
        out=$(mpirun -n "$P" ./sieve_mpi "$2" "$3" "$REPEATS")
        echo "$out"
        echo "$out" | grep '^RESULT' | sed "s/^RESULT/$1/" >> results.csv
    done
}

# Experiment 1: speedup for different problem sizes N.
for N in $SIZES; do
    run size "$N" "$DEFAULT_SEGMENT"
done

# Experiment 2: speedup for different grain (segment) sizes.
for S in $SEGMENTS; do
    run grain "$GRAIN_N" "$S"
done

echo; echo "=== results.csv ==="
cat results.csv
