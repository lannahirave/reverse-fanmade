#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")"
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

dotnet --version
dotnet --list-runtimes

publish() {
  local name=$1 project=$2 executable=$3
  shift 3
  local output="artifacts/$name" expected actual
  rm -rf "$output"
  dotnet publish "$project" --disable-build-servers --configuration Release --runtime linux-x64 \
    -p:UseSharedCompilation=false -p:NuGetAudit=false -p:DebugType=None -p:DebugSymbols=false --output "$output"
  find "$output" -maxdepth 1 -type f \( -name '*.pdb' -o -name '*.dbg' \) -delete
  expected=$(printf '%s\n' "$executable" "$@" | LC_ALL=C sort)
  actual=$(find "$output" -mindepth 1 -maxdepth 1 -printf '%f\n' | LC_ALL=C sort)
  if [[ "$actual" != "$expected" ]]; then
    printf 'Expected in %s:\n%s\nFound:\n%s\n' "$output" "$expected" "$actual" >&2
    exit 1
  fi
  chmod +x "$output/$executable"
}

check_backend() {
  local folder pid reply=""
  folder=$(mktemp -d)
  cp artifacts/linux-backend/* "$folder"
  (cd "$folder" && exec env Relay__Enabled=true Steam__Mode=fallback ASPNETCORE_URLS=http://127.0.0.1:6087 ./ReVerse.Capture) >"$folder/output.txt" 2>&1 &
  pid=$!
  for _ in $(seq 30); do
    if reply=$(curl --fail --silent --header 'Content-Type: application/json' --data '{"username":"check"}' http://127.0.0.1:6087/relay/account/login); then break; fi
    sleep 1
  done
  kill "$pid" 2>/dev/null || true
  wait "$pid" || true
  if [[ "$reply" != *'"sessionToken":"'* ]]; then
    echo "The published backend did not accept a sign-in." >&2
    cat "$folder/output.txt" >&2
    exit 1
  fi
  rm -rf "$folder"
  echo "The published backend starts and accepts a sign-in."
}

publish linux-backend backend/ReVerse.Capture.csproj ReVerse.Capture libe_sqlite3.so
check_backend
publish linux-relay player-relay/Relay.Avalonia/Relay.Avalonia.csproj Relay.Avalonia libHarfBuzzSharp.so libSkiaSharp.so

rm -f artifacts/ReVerse-backend-linux-x64.zip artifacts/ReVerseRelay-linux-x64.zip
(cd artifacts/linux-backend && zip -r ../ReVerse-backend-linux-x64.zip .)
(cd artifacts/linux-relay && zip -r ../ReVerseRelay-linux-x64.zip .)
