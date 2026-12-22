#!/usr/bin/env bash
set -euo pipefail

export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get install --yes --no-install-recommends ca-certificates clang curl zip zlib1g-dev

curl --fail --silent --show-error --location --retry 3 https://dot.net/v1/dotnet-install.sh --output /tmp/dotnet-install.sh
bash /tmp/dotnet-install.sh --channel 10.0 --install-dir /usr/share/dotnet --no-path
ln -sf /usr/share/dotnet/dotnet /usr/local/bin/dotnet
