#!/usr/bin/env bash
# Linux, Docker Compose v2, cgroup v2 with systemd. Run from a clean checkout.
set -euo pipefail
cd "$(dirname "$0")/.."
project=tyma-lab
if [[ -n $(docker ps -aq --filter "label=com.docker.compose.project=$project") ||
      -n $(docker volume ls -q --filter "name=^${project}_") ||
      -n $(docker network ls -q --filter "name=^${project}_") ||
      -n $(docker ps -aq --filter "name=^${project}-generator$") ]]; then
  echo "An existing tyma-lab was found. Use an empty lab host." >&2
  exit 1
fi
export PLATFORM_PORT=13000 PLATFORM_ORIGIN=http://localhost:13000
export TEACHER_CODE=tthack-teacher-local
compose=(docker compose --env-file /dev/null -p "$project" -f compose.yaml -f checks/compose.lab.yaml)
node_image=node:24.11.1-bookworm-slim
output=$(mktemp -d "$PWD/load.XXXXXXXX")
echo "Results: $output"
sampler=
cleanup() {
  if [[ -n $sampler ]]; then kill "$sampler" 2>/dev/null || true; fi
  if [[ -f $output/container ]]; then docker stop "$(cat "$output/container")" >/dev/null 2>&1 || true; fi
  "${compose[@]}" down -v
}
trap cleanup EXIT
trap 'exit 130' INT TERM
"${compose[@]}" build
"${compose[@]}" up -d --no-build --wait --wait-timeout 180
python3 checks/measure-host.py >"$output/run.resources.jsonl" &
sampler=$!
status=0
docker run --rm --cidfile "$output/container" --name tyma-lab-generator --network host --ulimit nofile=65536:65536 \
  --memory 2304m --user node -v "$PWD/checks:/checks:ro" -e PLATFORM_URL=http://127.0.0.1:13000 \
  "$node_image" node /checks/controlled-load.mjs "$@" >"$output/run.jsonl" || status=$?
kill "$sampler" 2>/dev/null || true
wait "$sampler" || true
sampler=
analyze() {
  docker run --rm --network none --user "$(id -u):$(id -g)" -v "$PWD/checks:/checks:ro" -v "$output:/data:ro" \
    "$node_image" node /checks/summarize-load.mjs "$@" /data/run.jsonl
}
analyze --details >"$output/measurements.md"
expected=$(tail -1 "$output/run.jsonl" | python3 -c 'import json,sys; print(json.load(sys.stdin)["answersSha256"])')
actual=$(analyze --sql | "${compose[@]}" exec -T -e PGOPTIONS=-csearch_path=test_taking \
  postgres psql -U platform -d platform -XqAt -v ON_ERROR_STOP=1 | sha256sum | cut -d' ' -f1)
echo "$actual" >"$output/run.postgres.sha256"
[[ "$actual" == "$expected" ]] || { echo "PostgreSQL digest mismatch" >&2; exit 1; }
echo "PostgreSQL digest verified. See $output/measurements.md"
exit "$status"
