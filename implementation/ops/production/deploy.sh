#!/usr/bin/env bash
set -euo pipefail
umask 022

repository=https://github.com/SaYMooN0/tyma-tem.git
domain=tthack.gray-advantage.ru
state="$HOME/.config/tthack"
configure_compose() {
    local solution="$HOME/tthack/implementation"
    compose=(
        docker compose --env-file "$state/production.env" --project-directory "$solution"
        -f "$solution/compose.yaml" -f "$solution/ops/production/compose.yaml"
    )
}

configure_compose

log() {
    printf '%s\n' "$*"
    logger -t tthack-deploy -- "$*" || true
}

smoke() {
    "${compose[@]}" exec -T frontend node -e '
        fetch("http://127.0.0.1:3000/", {signal: AbortSignal.timeout(5000)})
            .then(response => { if (!response.ok) process.exitCode = 1 })
            .catch(() => { process.exitCode = 1 })
    ' && {
        local api attempt
        for attempt in 1 2 3 4 5; do
            for api in identity-service identity; do
                if curl --noproxy '*' --fail --silent --max-time 5 --output /dev/null \
                    --resolve "$domain:443:127.0.0.1" "https://$domain/api/$api/health/ready"; then
                    return 0
                fi
            done
            if (( attempt < 5 )); then sleep 3; fi
        done
        log 'Identity readiness failed over HTTPS.'
        return 1
    }
}

postgres_command() {
    "${compose[@]}" exec -T postgres "$@"
}

prepare_database() {
    "${compose[@]}" stop frontend
    "${compose[@]}" stop "${backends[@]}"
    postgres_command psql -X -v ON_ERROR_STOP=1 -U platform -d platform <<'SQL'
DO $$
DECLARE schema_name text; pending boolean;
BEGIN
    IF EXISTS (SELECT FROM test_taking.attempts WHERE finished_at IS NULL) THEN
        RAISE EXCEPTION 'A test attempt is in progress';
    END IF;
    FOR schema_name IN SELECT table_schema FROM information_schema.tables WHERE table_name = 'outbox' LOOP
        EXECUTE format('SELECT EXISTS (SELECT FROM %I.outbox WHERE sent_at IS NULL)', schema_name) INTO pending;
        IF pending THEN RAISE EXCEPTION 'Pending outbox rows in %', schema_name; END IF;
    END LOOP;
END $$;
SQL
    "${compose[@]}" exec -T kafka /opt/kafka/bin/kafka-consumer-groups.sh \
        --bootstrap-server localhost:9092 --all-groups --describe |
        awk '$6 ~ /^[0-9]+$/ && $6 + 0 > 0 { print "Consumer lag:", $1, $2, $6; lag = 1 }
             END { exit lag }'

    mkdir -p -m 700 "$state/backups"
    backup=$(mktemp "$state/backups/pre-${candidate:0:12}.XXXXXX")
    postgres_command pg_dump -Fc -U platform -d platform > "$backup"
    postgres_command pg_restore --list < "$backup" >/dev/null
    log "Saved PostgreSQL backup to $backup."
}

restore_database() {
    local suffix recovery failed
    suffix=$(date -u +%s)_${candidate:0:12}
    recovery="platform_recovery_$suffix"
    failed="platform_failed_$suffix"
    "${compose[@]}" stop frontend "${backends[@]}" || return 1
    postgres_command createdb -U platform "$recovery" || return 1
    postgres_command pg_restore --single-transaction --exit-on-error \
        -U platform -d "$recovery" < "$backup" || return 1
    postgres_command psql -X -v ON_ERROR_STOP=1 -v recovery="$recovery" -v failed="$failed" \
        -U platform -d postgres <<'SQL'
BEGIN;
ALTER DATABASE platform RENAME TO :"failed";
ALTER DATABASE :"recovery" RENAME TO platform;
COMMIT;
SQL
}

requested=${SSH_ORIGINAL_COMMAND:-}
if [[ ${1:-} != --actions || ! "$requested" =~ ^[0-9a-f]{40}$ ]]; then
    log 'Expected the full Git SHA from the production workflow.'
    exit 2
fi
cd "$HOME/tthack"
[[ $(git remote get-url origin) == "$repository" && -r "$state/production.env" ]]
git diff --quiet && git diff --cached --quiet || {
    log 'Tracked changes in the deployment checkout.'
    exit 1
}
GIT_TERMINAL_PROMPT=0 git -c http.followRedirects=false fetch --quiet --no-tags origin refs/heads/prod

candidate=$(git rev-parse FETCH_HEAD)
if [[ "$requested" != "$candidate" ]]; then
    if git merge-base --is-ancestor "$requested" "$candidate" 2>/dev/null; then
        log "Skipped $requested because prod advanced to $candidate."
        exit 0
    fi
    log "Requested revision $requested is not the current prod head."
    exit 1
fi

previous=
if [[ -f "$state/deployed-commit" ]]; then
    previous=$(<"$state/deployed-commit")
    git merge-base --is-ancestor "$previous" "$candidate" || {
        log "Revision $candidate does not descend from deployed revision $previous."
        exit 1
    }
    if [[ "$previous" == "$candidate" ]] && smoke; then
        log "Already deployed $candidate. HTTPS checks passed."
        exit 0
    fi
fi

images=(tthack-platform-backend:local tthack-platform-frontend:prod)
services=(identity frontend)
backends=(identity tests-creation tests-storage sessions test-taking monitoring grading results)
backup=
schema_changes=
migration_started=0
frontend_published=0
declare -a previous_images
if [[ -n "$previous" ]]; then
    schema_changes=$(git diff --name-only --no-renames --diff-filter=AM "$previous" "$candidate" -- \
        ':(glob)implementation/backend/**/Migrations/*.sql')
    for i in "${!services[@]}"; do
        container=$("${compose[@]}" ps --all --quiet "${services[$i]}")
        [[ -n "$container" ]]
        previous_images[$i]=$(docker inspect --format '{{.Image}}' "$container")
        docker image tag "${previous_images[$i]}" "tthack-rollback:${services[$i]}"
    done
fi

rollback() {
    local status=$?
    (( status != 0 )) || return 0
    trap - EXIT INT TERM
    set +e
    log "Release $candidate failed."
    if [[ -z "$previous" ]]; then
        "${compose[@]}" stop || log 'Could not stop the first release.'
        exit "$status"
    fi

    if (( migration_started && frontend_published )); then
        log "The frontend may have served new requests. Kept the migrated database and backup at $backup."
        exit "$status"
    fi

    local restored=0 i
    if (( migration_started )) && ! restore_database; then
        log "Automatic database recovery failed. Backup is at $backup."
        exit "$status"
    fi
    git switch --quiet --detach "$previous" || restored=1
    configure_compose
    for i in "${!images[@]}"; do
        docker image tag "${previous_images[$i]}" "${images[$i]}" || restored=1
    done
    if (( restored == 0 )) &&
        "${compose[@]}" up -d --no-build --wait --wait-timeout 180 &&
        smoke; then
        log "Restored $previous and verified HTTPS."
    else
        log "Could not verify rollback to $previous."
    fi
    exit "$status"
}
trap rollback EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

log "Deploying $candidate."
git switch --quiet --detach "$candidate"
export TTHACK_REVISION="$(git rev-parse HEAD)"
configure_compose
"${compose[@]}" config --quiet
"${compose[@]}" build
if [[ -n "$schema_changes" ]]; then
    prepare_database
    migration_started=1
    "${compose[@]}" up -d --no-build --wait --wait-timeout 180 "${backends[@]}"
    frontend_published=1
fi
"${compose[@]}" up -d --no-build --wait --wait-timeout 180
smoke
curl --noproxy '*' -fsS --max-time 10 --resolve "$domain:443:127.0.0.1" "https://$domain/version.json" |
    grep -Fxq "{\"commit\":\"$candidate\"}"
record=$(mktemp "$state/deployed.XXXXXX")
printf '%s\n' "$candidate" > "$record"
mv -f -- "$record" "$state/deployed-commit"
trap - EXIT INT TERM
log "Deployed $candidate. Compose health and HTTPS checks passed."
