#!/usr/bin/env bash
set -euo pipefail

image=$1
key=image-test-key-0123456789
container=$(docker run --detach --env Server__PublicHost=127.0.0.1 --env "Access__ApiKey=$key" --publish 127.0.0.1::6080/tcp "$image")
trap 'docker logs "$container"; docker rm --force --volumes "$container" >/dev/null' EXIT

for _ in $(seq 60); do
  state=$(docker inspect --format '{{.State.Health.Status}}' "$container")
  [[ $state == healthy ]] && break
  sleep 1
done
if [[ $state != healthy ]]; then
  echo "The server is $state." >&2
  exit 1
fi

address=$(docker port "$container" 6080/tcp | head -n 1)
login() {
  curl --silent --output /dev/null --write-out '%{http_code}' --header 'Content-Type: application/json' \
    --data '{"username":"image-test"}' "$@" "http://$address/relay/account/login"
}
without=$(login)
with=$(login --header "x-api-key: $key")
if [[ $without != 401 || $with != 200 ]]; then
  echo "Sign-in answered $without without the key and $with with it; expected 401 and 200." >&2
  exit 1
fi
echo "The server image works."
