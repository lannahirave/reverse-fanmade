#!/usr/bin/env bash
set -euo pipefail

folder=/opt/reverse
source=${REVERSE_SOURCE:-https://raw.githubusercontent.com/lannahirave/reverse-fanmade/main/deploy}

if [[ $EUID -ne 0 ]]; then
  echo "Run this script as root, for example with sudo." >&2
  exit 1
fi

fetch() { curl --fail --silent --show-error --location --retry 10 --retry-all-errors --retry-delay 3 "$1"; }

if ! docker compose version >/dev/null 2>&1; then
  echo "Installing Docker..."
  fetch https://get.docker.com >/tmp/install-docker.sh
  sh /tmp/install-docker.sh
fi
if [[ -d /run/systemd/system ]]; then systemctl enable --now docker; fi

mkdir -p "$folder"
cd "$folder"
fetch "$source/compose.yaml" >compose.yaml.new
mv compose.yaml.new compose.yaml

umask 077
touch .env
declare -A defaults=([PUBLIC_HOST]="" [PLAYERS]=6 [FILL_WAIT]=15 [API_KEY]="" [VERSION]=latest)
for name in PUBLIC_HOST PLAYERS FILL_WAIT API_KEY VERSION; do
  if [[ -n ${!name+given} ]]; then
    value=${!name}
  elif grep -q "^$name=" .env; then
    continue
  else
    value=${defaults[$name]}
  fi
  sed -i "/^$name=/d" .env
  echo "$name=$value" >>.env
  unset "$name"
done

docker compose pull
docker compose up --detach --wait

if [[ -d /run/systemd/system ]]; then
  cat >/etc/systemd/system/reverse-update.service <<UNIT
[Unit]
Description=Update the ReVerse server
After=docker.service network-online.target
Wants=network-online.target

[Service]
Type=oneshot
WorkingDirectory=$folder
ExecStart=/usr/bin/env docker compose pull --quiet
ExecStart=/usr/bin/env docker compose up --detach --wait
ExecStart=/usr/bin/env docker image prune --force
UNIT
  cat >/etc/systemd/system/reverse-update.timer <<UNIT
[Unit]
Description=Update the ReVerse server every night

[Timer]
OnCalendar=*-*-* 05:00
RandomizedDelaySec=15min

[Install]
WantedBy=timers.target
UNIT
  systemctl daemon-reload
  systemctl enable --now reverse-update.timer
fi

docker compose logs --no-log-prefix server | sed -n '/=====/,/=====/p' | tail -n 9
echo "Settings: $folder/.env. After a change, run: cd $folder && docker compose up -d"
