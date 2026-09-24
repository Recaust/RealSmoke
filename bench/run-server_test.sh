#!/usr/bin/env bash
set -euo pipefail

readonly test_directory="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$test_directory/run-server.sh"

assert_accepts_duration() {
    is_positive_duration_seconds 40
}

assert_rejects_zero_duration() {
    if is_positive_duration_seconds 0; then
        printf '%s\n' 'expected zero duration to be rejected' >&2
        return 1
    fi
}

assert_rejects_non_numeric_duration() {
    if is_positive_duration_seconds forty; then
        printf '%s\n' 'expected non-numeric duration to be rejected' >&2
        return 1
    fi
}

assert_reads_process_metrics() {
    local process_metrics

    process_metrics="$(read_process_metrics "$$")"
    [[ "$process_metrics" =~ ^[0-9]+\ [0-9]+$ ]]
}

assert_summarizes_runtime_metrics() {
    local metrics_file
    local summary_file

    metrics_file="$(mktemp)"
    summary_file="$(mktemp)"
    printf '%s\n' 'elapsedSeconds,cpuPercent,workingSetBytes' '0.0,,100' '1.0,25.0,200' '2.0,75.0,400' > "$metrics_file"
    write_runtime_summary "$metrics_file" "$summary_file"
    grep -Fq '"sampleCount": 2' "$summary_file"
    grep -Fq '"averageCpuPercent": 50.000' "$summary_file"
    grep -Fq '"peakCpuPercent": 75.000' "$summary_file"
    grep -Fq '"averageWorkingSetBytes": 300' "$summary_file"
    grep -Fq '"peakWorkingSetBytes": 400' "$summary_file"
    rm -f "$metrics_file" "$summary_file"
}

assert_accepts_duration
assert_rejects_zero_duration
assert_rejects_non_numeric_duration
assert_reads_process_metrics
assert_summarizes_runtime_metrics
