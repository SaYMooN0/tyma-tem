#!/bin/sh
set -eu
cd "$(dirname "$0")"
docker build -q -t tyma-lab-probe . >&2
docker network create --internal tyma-lab-cache >/dev/null
cleanup() {
  docker rm -f tyma-lab-redis >/dev/null
  docker network rm tyma-lab-cache >/dev/null
}
docker run -d --rm --name tyma-lab-redis --network tyma-lab-cache redis:7-alpine@sha256:7f7d30b7fdd09467bac58198a1f166dd69789d348d4fe859cccb20e0cf287fbe redis-server --save "" --appendonly no >/dev/null
trap cleanup EXIT
docker run --rm --network tyma-lab-cache tyma-lab-probe
docker exec tyma-lab-redis redis-cli info memory | grep -E '^used_memory(_rss)?:' >&2
