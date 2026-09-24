#!/usr/bin/env bash
set -euo pipefail

readonly repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
readonly fixture_directory="$repository_root/bench/fixture"
readonly result_root="$repository_root/bench/results"
readonly server_directory="${REALSMOKE_BENCH_SERVER_DIRECTORY:-/home/vintagestory/server}"
readonly server_assembly="$server_directory/VintagestoryServer.dll"
readonly client_executable="${REALSMOKE_BENCH_CLIENT:-/home/aaron/.local/share/vintagestory/Vintagestory}"
readonly mod_archive="${REALSMOKE_BENCH_MOD_ARCHIVE:-$repository_root/Releases/realsmoke_2.0.0-pre.1.zip}"
readonly fixture_save_relative_path="Saves/realsmokeperformance.vcdbs"
readonly fixture_server_config_relative_path="serverconfig.json"
readonly ready_log_message="Dedicated Server now running on Port"
readonly benchmark_port="${REALSMOKE_BENCH_PORT:-42421}"
readonly benchmark_duration_seconds="${REALSMOKE_BENCH_DURATION_SECONDS:-40}"
readonly benchmark_warmup_seconds="${REALSMOKE_BENCH_WARMUP_SECONDS:-20}"
readonly client_startup_delay_seconds=3
readonly startup_timeout_seconds=60
readonly shutdown_timeout_seconds=30
readonly temporary_directory_prefix="/tmp/realsmoke-bench.XXXXXX"

server_pid=""
client_process_group=""
metrics_sampler_pid=""
temporary_directory=""
runtime_data_directory=""
result_directory=""
console_fifo=""
server_log=""

fail() {
    printf '%s\n' "error: $*" >&2
    exit 1
}

require_file() {
    local required_path="$1"
    [[ -f "$required_path" ]] || fail "required file is missing: $required_path"
}

is_positive_duration_seconds() {
    [[ "$1" =~ ^[1-9][0-9]*$ ]]
}

require_command() {
    command -v "$1" >/dev/null 2>&1 || fail "required command is missing: $1"
}

read_process_metrics() {
    local process_id="$1"
    local stat_line
    local stat_tail
    local resident_pages
    local ignored_pages
    local -a stat_fields

    read -r stat_line < "/proc/$process_id/stat" || return 1
    stat_tail="${stat_line##*) }"
    read -ra stat_fields <<< "$stat_tail"
    read -r ignored_pages resident_pages _ < "/proc/$process_id/statm" || return 1
    printf '%s %s\n' "$((stat_fields[11] + stat_fields[12]))" "$((resident_pages * $(getconf PAGESIZE)))"
}

write_runtime_summary() {
    local metrics_file="$1"
    local summary_file="$2"

    awk -F, '
        NR > 1 && $2 != "" {
            sample_count++
            cpu_total += $2
            memory_total += $3
            if (sample_count == 1 || $2 > peak_cpu) peak_cpu = $2
            if (sample_count == 1 || $3 > peak_memory) peak_memory = $3
        }
        END {
            if (sample_count == 0) {
                print "{\n  \"schemaVersion\": 1,\n  \"available\": false,\n  \"sampleCount\": 0\n}"
                exit
            }
            printf "{\n  \"schemaVersion\": 1,\n  \"available\": true,\n  \"sampleCount\": %d,\n", sample_count
            printf "  \"averageCpuPercent\": %.3f,\n  \"peakCpuPercent\": %.3f,\n", cpu_total / sample_count, peak_cpu
            printf "  \"averageWorkingSetBytes\": %.0f,\n  \"peakWorkingSetBytes\": %.0f\n}\n", memory_total / sample_count, peak_memory
        }
    ' "$metrics_file" > "$summary_file"
}

reserve_result_directory() {
    local run_name="$1"
    local run_timestamp
    local candidate_directory
    local duplicate_suffix=2

    run_timestamp="$(date -u +%Y-%m-%dT%H-%M-%S)"
    candidate_directory="$result_root/${run_timestamp}_${run_name}"
    while ! mkdir "$candidate_directory" 2>/dev/null; do
        candidate_directory="$result_root/${run_timestamp}_${run_name}-${duplicate_suffix}"
        duplicate_suffix=$((duplicate_suffix + 1))
    done

    printf '%s\n' "$candidate_directory"
}

copy_artifacts() {
    local exit_status="$1"

    [[ -n "$result_directory" ]] || return
    if [[ -f "$server_log" ]]; then
        cp "$server_log" "$result_directory/server-console.log"
    fi

    if [[ -d "$runtime_data_directory/Logs" ]]; then
        mkdir -p "$result_directory/logs"
        cp -a "$runtime_data_directory/Logs/." "$result_directory/logs/"
    fi

    if [[ -d "$runtime_data_directory/RealSmokePerf" ]]; then
        mkdir -p "$result_directory/realsmoke-perf"
        cp -a "$runtime_data_directory/RealSmokePerf/." "$result_directory/realsmoke-perf/"
    fi

    if [[ -f "$result_directory/runtime.csv" ]]; then
        write_runtime_summary "$result_directory/runtime.csv" "$result_directory/runtime-summary.json"
    fi

    {
        printf 'exitStatus=%s\n' "$exit_status"
        printf 'fixture=%s\n' "$fixture_directory"
        printf 'modArchive=%s\n' "$mod_archive"
        printf 'temporaryDataPath=%s\n' "$runtime_data_directory"
    } > "$result_directory/run-metadata.txt"
}

stop_server() {
    local shutdown_deadline

    [[ -n "$server_pid" ]] || return
    if ! kill -0 "$server_pid" 2>/dev/null; then
        wait "$server_pid" 2>/dev/null || true
        return
    fi

    printf '/stop\n' >&3 || true
    shutdown_deadline=$((SECONDS + shutdown_timeout_seconds))
    while kill -0 "$server_pid" 2>/dev/null && (( SECONDS < shutdown_deadline )); do
        sleep 1
    done

    if kill -0 "$server_pid" 2>/dev/null; then
        kill "$server_pid" 2>/dev/null || true
    fi
    wait "$server_pid" 2>/dev/null || true
}

stop_client() {
    [[ -n "$client_process_group" ]] || return
    if kill -0 -- "-$client_process_group" 2>/dev/null; then
        kill -TERM -- "-$client_process_group" 2>/dev/null || true
    fi
}

stop_metrics_sampler() {
    [[ -n "$metrics_sampler_pid" ]] || return
    kill "$metrics_sampler_pid" 2>/dev/null || true
    wait "$metrics_sampler_pid" 2>/dev/null || true
    metrics_sampler_pid=""
}

remove_temporary_directory() {
    if [[ -n "$temporary_directory" && -d "$temporary_directory" && "$temporary_directory" == /tmp/realsmoke-bench.* ]]; then
        rm -rf -- "$temporary_directory"
    fi
}

cleanup() {
    local exit_status=$?

    trap - EXIT HUP INT TERM
    set +e
    stop_metrics_sampler
    stop_client
    stop_server
    copy_artifacts "$exit_status"
    exec 3>&-
    remove_temporary_directory
    exit "$exit_status"
}

wait_for_server() {
    local startup_deadline=$((SECONDS + startup_timeout_seconds))

    while (( SECONDS < startup_deadline )); do
        if ! kill -0 "$server_pid" 2>/dev/null; then
            fail "server exited before becoming ready; see $server_log"
        fi

        if grep -Fq "$ready_log_message" "$server_log"; then
            return
        fi

        sleep 1
    done

    fail "server did not become ready within ${startup_timeout_seconds} seconds; see $server_log"
}

send_server_command() {
    printf '%s\n' "$1" >&3 || fail "could not send a command to the isolated server"
}

start_metrics_sampler() {
    local metrics_file="$result_directory/runtime.csv"

    (
        local capture_started_at
        local current_uptime
        local previous_uptime=""
        local previous_process_ticks=""
        local process_ticks
        local working_set_bytes
        local cpu_percent

        read -r capture_started_at _ < /proc/uptime
        printf '%s\n' 'elapsedSeconds,cpuPercent,workingSetBytes'
        while kill -0 "$server_pid" 2>/dev/null; do
            read -r current_uptime _ < /proc/uptime
            read -r process_ticks working_set_bytes < <(read_process_metrics "$server_pid") || break
            cpu_percent=""
            if [[ -n "$previous_uptime" ]]; then
                cpu_percent="$(awk -v current_ticks="$process_ticks" -v previous_ticks="$previous_process_ticks" -v current_time="$current_uptime" -v previous_time="$previous_uptime" -v clock_ticks="$(getconf CLK_TCK)" 'BEGIN { printf "%.3f", 100 * (current_ticks - previous_ticks) / clock_ticks / (current_time - previous_time) }')"
            fi
            awk -v current_time="$current_uptime" -v started_at="$capture_started_at" -v cpu="$cpu_percent" -v memory="$working_set_bytes" 'BEGIN { printf "%.3f,%s,%s\n", current_time - started_at, cpu, memory }'
            previous_uptime="$current_uptime"
            previous_process_ticks="$process_ticks"
            sleep 1
        done
    ) > "$metrics_file" &
    metrics_sampler_pid=$!
}

run_timed_capture() {
    local capture_deadline

    start_metrics_sampler
    send_server_command "/realsmoke perf start $1"
    capture_deadline=$((SECONDS + benchmark_duration_seconds))
    while (( SECONDS < capture_deadline )); do
        kill -0 "$server_pid" 2>/dev/null || fail "server exited during the benchmark capture; see $server_log"
        sleep 1
    done

    send_server_command "/realsmoke perf stop"
    stop_metrics_sampler
    sleep 1
    send_server_command "/stop"
    wait "$server_pid"
}

main() {
    local run_name="${1:-manual}"
    local isolated_save_path
    local isolated_server_config_path

    [[ "$run_name" =~ ^[A-Za-z0-9][A-Za-z0-9._-]*$ ]] || fail "run name must contain only letters, digits, dot, underscore or hyphen"
    [[ "$benchmark_port" =~ ^[0-9]+$ ]] && (( benchmark_port >= 1 && benchmark_port <= 65535 )) || fail "benchmark port must be between 1 and 65535"
    is_positive_duration_seconds "$benchmark_duration_seconds" || fail "benchmark duration must be a positive number of seconds"
    [[ "$benchmark_warmup_seconds" =~ ^[0-9]+$ ]] || fail "benchmark warm-up must be a non-negative number of seconds"
    require_file "$fixture_directory/$fixture_save_relative_path"
    require_file "$fixture_directory/$fixture_server_config_relative_path"
    require_file "$server_assembly"
    require_file "$client_executable"
    require_file "$mod_archive"
    require_command setsid
    require_command awk
    require_command getconf

    mkdir -p "$result_root"
    result_directory="$(reserve_result_directory "$run_name")"
    temporary_directory="$(mktemp -d "$temporary_directory_prefix")"
    runtime_data_directory="$temporary_directory/data"
    console_fifo="$temporary_directory/server-console.fifo"
    server_log="$temporary_directory/server-console.log"

    mkdir -p "$runtime_data_directory"
    cp -a "$fixture_directory/." "$runtime_data_directory/"
    mkdir -p "$runtime_data_directory/Mods"
    rm -f "$runtime_data_directory/Mods/realsmoke_1.3.2.zip"
    cp "$mod_archive" "$runtime_data_directory/Mods/realsmoke-benchmark.zip"
    isolated_save_path="$runtime_data_directory/$fixture_save_relative_path"
    isolated_server_config_path="$runtime_data_directory/$fixture_server_config_relative_path"
    sed -i "s|\"SaveFileLocation\": \"[^\"]*\"|\"SaveFileLocation\": \"$isolated_save_path\"|" "$isolated_server_config_path"
    sed -i "s|/var/vintagestory/data/Mods|$runtime_data_directory/Mods|" "$isolated_server_config_path"
    sed -i "s|\"Port\": [0-9][0-9]*|\"Port\": $benchmark_port|" "$isolated_server_config_path"
    sed -i 's|"Ip": null|"Ip": "127.0.0.1"|' "$isolated_server_config_path"
    sed -i 's|"AdvertiseServer": [a-z]*|"AdvertiseServer": false|' "$isolated_server_config_path"
    sed -i 's|"Password": .*|"Password": null,|' "$isolated_server_config_path"
    sed -i 's|"WhitelistMode": [0-9][0-9]*|"WhitelistMode": 1|' "$isolated_server_config_path"
    sed -i 's|"VerifyPlayerAuth": [a-z]*|"VerifyPlayerAuth": false|' "$isolated_server_config_path"
    grep -Fq "\"SaveFileLocation\": \"$isolated_save_path\"" "$isolated_server_config_path" || fail "fixture server config does not point at the isolated save"
    grep -Fq "\"Port\": $benchmark_port" "$isolated_server_config_path" || fail "fixture server config does not point at the benchmark port"
    grep -Fq "\"$runtime_data_directory/Mods\"" "$isolated_server_config_path" || fail "fixture server config does not point at the isolated mods"
    grep -Fq '"Ip": "127.0.0.1"' "$isolated_server_config_path" || fail "fixture server config does not bind to loopback"
    grep -Fq '"AdvertiseServer": false' "$isolated_server_config_path" || fail "fixture server config advertises the benchmark server"
    grep -Fq '"Password": null' "$isolated_server_config_path" || fail "fixture server config requires a password"
    grep -Fq '"WhitelistMode": 1' "$isolated_server_config_path" || fail "fixture server config enables its whitelist"
    grep -Fq '"VerifyPlayerAuth": false' "$isolated_server_config_path" || fail "fixture server config requires player authentication"
    ! grep -Fq "/var/vintagestory/data" "$isolated_server_config_path" || fail "fixture server config still references /var/vintagestory/data"

    mkfifo "$console_fifo"
    exec 3<> "$console_fifo"
    dotnet "$server_assembly" --dataPath "$runtime_data_directory" < "$console_fifo" > "$server_log" 2>&1 &
    server_pid=$!
    wait_for_server

    if command -v mangohud >/dev/null 2>&1; then
        MANGOHUD_CONFIG="output_folder=$result_directory,autostart_log=1,log_duration=$((client_startup_delay_seconds + benchmark_warmup_seconds + benchmark_duration_seconds + 5)),fps_limit=0" setsid mangohud "$client_executable" --connect="127.0.0.1:$benchmark_port" > "$result_directory/client-console.log" 2>&1 &
    else
        setsid "$client_executable" --connect="127.0.0.1:$benchmark_port" > "$result_directory/client-console.log" 2>&1 &
        printf '%s\n' 'MangoHud is unavailable; FPS was not captured.' > "$result_directory/fps-unavailable.txt"
    fi
    client_process_group=$!

    printf 'Benchmark server ready and client connecting to 127.0.0.1:%s. Warming up for %s seconds, then capturing for %s seconds.\n' "$benchmark_port" "$benchmark_warmup_seconds" "$benchmark_duration_seconds"
    printf 'Artifacts will be archived at %s after shutdown.\n' "$result_directory"
    sleep "$client_startup_delay_seconds"
    sleep "$benchmark_warmup_seconds"
    run_timed_capture "$run_name"
}

if [[ "${BASH_SOURCE[0]}" == "$0" ]]; then
    trap cleanup EXIT HUP INT TERM
    main "$@"
fi
