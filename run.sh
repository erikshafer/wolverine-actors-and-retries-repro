#!/usr/bin/env bash
# Runs the four Wolverine reproductions. Docker must be running, except for MultipliedRetries.
#
#   ./run.sh
#   ./run.sh --repro OnCommitFailed,MultipliedRetries
#   ./run.sh --wolverine 7.4.0 --marten 10.6.0
set -euo pipefail

repros="OnCommitFailed,MultipliedRetries,ShareClockReminders,ResetReminders"
wolverine="7.3.0"
marten="10.5.0"
bobcat="1.5.2"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --repro) repros="$2"; shift 2 ;;
    --wolverine) wolverine="$2"; shift 2 ;;
    --marten) marten="$2"; shift 2 ;;
    --bobcat) bobcat="$2"; shift 2 ;;
    *) echo "Unknown option: $1" >&2; exit 64 ;;
  esac
done

export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
cd "$(dirname "$0")"

look_for() {
  echo "What to look for, on 7.3.0:"
  case "$1" in
    OnCommitFailed)
      echo "  it_runs_on_an_ordinary_handler passes. The document saga, the event-sourced saga and the event-sourced actor fail." ;;
    MultipliedRetries)
      echo "  posting_to_an_endpoint_that_relays_runs_it_3_times fails, because the handler ran 9 times. The other two pass." ;;
    ShareClockReminders)
      echo "  The test whose host calls ShareClock() fails. The one whose host registers the clock itself passes." ;;
    ResetReminders)
      echo "  Both fail. On Wolverine's main branch, only the one for ResetAsync() fails." ;;
  esac
  echo "  Once fixed, every test passes."
}

props=("-p:WolverineVersion=$wolverine" "-p:MartenVersion=$marten" "-p:BobcatVersion=$bobcat")
IFS=',' read -ra names <<< "$repros"

for name in "${names[@]}"; do
  echo
  echo "=== $name (WolverineFx $wolverine, Marten $marten, Bobcat $bobcat)"
  dotnet build "src/$name" -c Release "${props[@]}" -v q

  set +e
  dotnet run --project "src/$name" -c Release --no-build "${props[@]}" -- --show-test-results all --progress off
  exit_code=$?
  set -e

  echo
  echo "$name exited $exit_code."
  look_for "$name"
done
