# RealSmokePerformance fixture

This directory is the immutable input copied by `../run-server.sh` for every benchmark run. It contains
the `realsmokeperformance.vcdbs` scenario, its `serverconfig.json`, the RealSmoke configuration and the
three mod archives required by that scenario.

The launcher rewrites `SaveFileLocation` and replaces the fixture's shared-data mod path with the
temporary copied mod directory, so the fixture and the source save are never opened for writing. The
`realsmoke-benchmark.zip` archive is supplied from the repository release artifact at run time and takes
precedence over the archived RealSmoke baseline mod.

From the repository root, build the current mod before running the fixture:

```bash
./build.sh
./bench/run-server.sh baseline-3000
```

The launcher starts the normal client environment at `127.0.0.1:42421` after the isolated server is
ready. It does not pass `--dataPath` or change `HOME`/XDG state, preserving the cached authentication and
installed client mods used by a standard launch. Override the executable or port with
`REALSMOKE_BENCH_CLIENT` or `REALSMOKE_BENCH_PORT`. After the client connects, it warms up for 20 seconds,
captures for 40 seconds, stops the capture and server, terminates only the process group it launched for
the benchmark client, then copies server logs and RealSmoke capture files into `bench/results/` before
deleting its temporary server data path. During the measurement window, `runtime.csv` and
`runtime-summary.json` record server CPU and resident memory. When MangoHud is installed, its client FPS
log is written to the same result directory. The launcher also performs cleanup if its terminal is
interrupted. Override the periods with `REALSMOKE_BENCH_WARMUP_SECONDS` and
`REALSMOKE_BENCH_DURATION_SECONDS`.
