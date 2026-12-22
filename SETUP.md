# ReVerse community setup

This project provides a small local relay for each player and a community
backend that the host runs for the group. The game connects to the local relay
on `127.0.0.1:5080`; the relay connects to the host over any network that
reaches it. To run the backend on a rented server instead of a player's computer,
see [Run a server](DEPLOY.md).

## Components

| Component | Windows package | Linux / Steam Deck package |
| --- | --- | --- |
| Backend | `ReVerse-backend-win-x64.zip` | `ReVerse-backend-linux-x64.zip` |
| Player relay | `ReVerseRelay-win-x64.zip` | `ReVerseRelay-linux-x64.zip` |

The published packages are native programs, so a player does not need to
install .NET. Extract the entire package before running it, and keep all of its
files in the same folder. The Linux packages need glibc 2.34 or later. See
[Build the packages](#build-the-packages) for source builds.

The Avalonia relay runs on Windows and Linux. Open the **Host** tab
for the hosting controls. Windows hosts select the folder containing
`ReVerse.Capture.exe`; Linux and Steam Deck hosts select the folder containing
`ReVerse.Capture`. The app finds the addresses of the computer and starts or
stops the backend for you.

## Get the packages

Packages are built by the repository's manually started GitHub Actions
workflow. Download the Windows or Linux artifacts that match the machine:

Download the current packages from the [ReVerse v0.2.0 release](https://github.com/lannahirave/reverse-fanmade/releases/tag/v0.2.0).

- Windows backend: `ReVerse-backend-win-x64.zip`
- Linux backend: `ReVerse-backend-linux-x64.zip`
- Windows relay: `ReVerseRelay-win-x64.zip`
- Linux relay: `ReVerseRelay-linux-x64.zip`

Do not run an executable directly from inside the ZIP file.

When you update an older installation, copy every file from the new package over
the old folder, not only the executable. The backend keeps its `data` and `logs`
folders.

## Build the packages

Source builds require a .NET 10.0 SDK, version 10.0.405 or a later 10.0 release,
and the native build tools of the system you build on. A Windows package is
built on Windows and a Linux package on Linux.

On Windows, install Visual Studio or its Build Tools with the **Desktop
development with C++** workload, then run:

```powershell
.\Publish-Backend-Windows.ps1
.\Publish-Relay-Windows.ps1
```

The packages are written to `artifacts\backend` and `artifacts\relay`.
`.\Test-Native-Windows.ps1` builds the test suites as native programs and runs
them.

On Ubuntu 22.04 or later, run:

```bash
sudo bash tools/install-linux-build-tools.sh
bash Publish-Linux.sh
```

The first script installs clang, the zlib headers, curl, zip and the .NET SDK. The second
one writes `artifacts/linux-backend`, `artifacts/linux-relay` and their ZIP
files. The packages need the glibc version of the system they were built on or
later, so build releases on Ubuntu 22.04.

## Choose the address for players

The relays of all players must be able to reach the host's computer. Choose one
way:

| Way | Address to give to players |
| --- | --- |
| A VPN app that connects your group, such as ZeroTier, Tailscale, Radmin VPN or Hamachi | The host's address in that VPN |
| The same home network | The host's address in that network, often `192.168.x.x` |
| Port forwarding in the host's router | The public IP address or a host name that points to it |
| A rented server | See [Run a server](DEPLOY.md) |

The relay app recognizes these VPN apps and shows their name next to the
address:

| App | Systems | How players join |
| --- | --- | --- |
| ZeroTier | Windows, Linux, Steam Deck | Send the network ID and authorize every member in the ZeroTier controller |
| Tailscale | Windows, Linux, Steam Deck | Invite the players to your tailnet, or share the host's computer with them |
| Radmin VPN | Windows | Send the network name and password |
| Hamachi | Windows, Linux | Send the network ID and password |
| NetBird | Windows, Linux | Invite the players to your network |
| EasyTier | Windows, Linux | Send the network name, secret and server |
| SoftEther VPN | Windows, Linux | Send the server address, virtual hub and account |

Netmaker, Nebula, WireGuard and OpenVPN networks are found as well. Any other VPN
works too: enter the host's address in it by hand. Everyone in the group must
use the same app and network.

VPN services that only hide your address on the internet, such as NordVPN or
Proton VPN, do not connect players to each other. Turn them off on the host's
computer when players cannot connect.

For port forwarding, forward TCP `6080` and UDP `5070` to the host's computer.
This does not work when the internet provider shares one public address between
several customers. Some routers also do not let the host's own computer use the
public address; a VPN or a rented server avoids both problems. Set a
[server API key](#server-api-key) when the backend is reachable from the
internet.

The Player connection URL contains this address. `127.0.0.1` is only for the
game-to-relay connection on the same computer.

## Network ports

The host must allow these inbound ports:

| Port | Protocol | Purpose |
| --- | --- | --- |
| 6080 | TCP | Backend HTTP API |
| 5070 | UDP | Signaling |

On Windows, run PowerShell as administrator:

```powershell
New-NetFirewallRule -DisplayName "ReVerse backend HTTP" -Direction Inbound -Protocol TCP -LocalPort 6080 -Action Allow
New-NetFirewallRule -DisplayName "ReVerse signaling UDP" -Direction Inbound -Protocol UDP -LocalPort 5070 -Action Allow
```

On Linux or Steam Deck, allow TCP `6080` and UDP `5070` in the active firewall.
The exact firewall command depends on the distribution.

## Start the backend on Windows

### Through the Avalonia app

1. Extract the backend package to a folder.
2. Extract and start `Relay.Avalonia.exe` from the relay package.
3. Open the **Host** tab.
4. Click **Browse** and select the folder containing `ReVerse.Capture.exe`.
5. Check **Address for players**. Click **Detect** to choose from the addresses
   of this computer, or enter a public address or host name.
6. Set **Players** to the intended group size, from 2 through 10.
   **Fill wait** (default 15 seconds) lets a smaller group of at least 2 start
   once nobody has joined or left the search for that many seconds; set it to
   0 to always wait for the full count.
   The generated command is available under **Advanced command** when
   troubleshooting.
   Optionally click **Generate** next to **Server API key** to require a key
   from every player; see [Server API key](#server-api-key).
7. Click **Start backend**. A separate command window opens, and the app fills
   **Backend server** and **Server API key** in the host's relay section automatically.
8. Use **Stop backend** in the app to close the backend process when finished.

The app displays and can copy the **Player connection URL**, for example:

```text
http://10.205.138.26:6080
```

The host's relay receives that URL automatically. Give it to every remote player.

### Direct launcher

The released Windows backend package contains `ReVerse.Capture.exe` and
`e_sqlite3.dll`. The relay app is the recommended launcher. To start it manually, open PowerShell in its
folder, replace the example address, and run:

```powershell
$env:Relay__Enabled="true"
$env:Steam__Mode="fallback"
$env:Matchmaking__ExperimentalSessionProtocol="true"
$env:Matchmaking__Rulesets__match_master="2"
$env:Matchmaking__IgnorePlayerAttributes="true"
$env:ASPNETCORE_URLS="http://10.205.138.26:6080"
$env:Signaling__Enabled="true"
$env:Signaling__PeerDiagnostics="true"
$env:Signaling__BindAddress="0.0.0.0"
$env:Signaling__PublicHost="10.205.138.26"
$env:Signaling__Port="5070"
$env:Signaling__PublicPort="5070"
$env:Signaling__ExperimentalReplies="true"
$env:Signaling__Reply19="1"
$env:Signaling__Reply21="1"
$env:Signaling__RegistrationFieldBIsPeerNumber="true"
$env:Access__ApiKey="replace-with-a-long-random-key"
.\ReVerse.Capture.exe
```

Omit `Access__ApiKey` to run without a server API key.

Change `match_master` to the intended group size from 2 through 10. For
a public address or host name that does not belong to this computer itself, set
`ASPNETCORE_URLS` to `http://0.0.0.0:6080` and only `Signaling__PublicHost` to
that address.

## Start the backend on Linux or Steam Deck

### Through the Avalonia app

1. Extract the backend and relay packages.
2. Start `Relay.Avalonia` from the relay package.
3. Open the **Host** tab, then click **Browse** and select
   the folder containing `ReVerse.Capture`.
4. Check **Address for players**. Click **Detect** to choose from the addresses
   of this computer, or enter a public address or host name.
5. Set **Players** to the intended group size, from 2 through 10.
   **Fill wait** (default 15 seconds) lets a smaller group of at least 2 start
   once nobody has joined or left the search for that many seconds; set it to
   0 to always wait for the full count.
   The generated command is available under **Advanced command**.
   Optionally click **Generate** next to **Server API key**.
6. Click **Start backend**. The app makes `ReVerse.Capture` executable when
   necessary, starts the backend process, and fills the
   local **Backend server** field with the generated Player connection URL.
7. Copy the **Player connection URL** and give it to the other players. Use
   **Stop backend** in the app when the session is over.

The backend logs remain in the backend folder's `logs` directory. If the app
cannot change the file permission, run `chmod +x ReVerse.Capture` once from the
selected folder and start the backend again.

### Manual fallback

The Linux backend package contains the `ReVerse.Capture` executable and
`libe_sqlite3.so`. Start it from a terminal in the extracted backend folder.

Replace the example address, then start the backend:

```bash
HOST_IP=10.205.138.26
export Relay__Enabled=true
export Steam__Mode=fallback
export Matchmaking__ExperimentalSessionProtocol=true
export Matchmaking__Rulesets__match_master=2
export Matchmaking__IgnorePlayerAttributes=true
export ASPNETCORE_URLS="http://${HOST_IP}:6080"
export Signaling__Enabled=true
export Signaling__PeerDiagnostics=true
export Signaling__BindAddress=0.0.0.0
export Signaling__PublicHost="${HOST_IP}"
export Signaling__Port=5070
export Signaling__PublicPort=5070
export Signaling__ExperimentalReplies=true
export Signaling__Reply19=1
export Signaling__Reply21=1
export Signaling__RegistrationFieldBIsPeerNumber=true
./ReVerse.Capture
```

Change `Matchmaking__Rulesets__match_master=2` to the desired size from 2
through 10. For a public address or host name that does not belong to this
computer itself, set `ASPNETCORE_URLS="http://0.0.0.0:6080"` and only
`Signaling__PublicHost` to that address.

Stop the backend with `Ctrl+C` in its terminal.

## Start a relay

Run one relay on every computer, including the host:

- Windows: run `Relay.Avalonia.exe`.
- Linux or Steam Deck:

  ```bash
  chmod +x Relay.Avalonia
  ./Relay.Avalonia
  ```

Fill in:

1. **Username** — the name for this player.
2. **Backend server** — the Player connection URL supplied by the host, such as
   `http://10.205.138.26:6080`.
3. **Server API key (optional)** — the key supplied by the host, if the host set
   one. Leave it empty otherwise. It is not saved between runs.

There is no password. The username is the account and is not case-sensitive:
anyone who enters a username plays as that account.

Click **Start relay** and keep the app running. The relay listens locally for
the game on port `5080`; this port should not be exposed to the network.

## Server API key

The host can require a shared key. When `Access__ApiKey` is set, the backend
answers any HTTP request or WebSocket connection that does not carry the key in
the `x-api-key` header with `401 Unauthorized`. The relay sends the key on every
request.

| Setting | Default | Meaning |
| --- | --- | --- |
| `Access__ApiKey` | empty | Shared key of 16–128 letters, digits, dots, dashes or underscores; empty disables the check |

The backend and the relay app accept the same keys. The backend does not start
with a key outside this format; replace such a key before updating. Use HTTPS when the backend is reachable from the internet, so the
key is not sent in clear text. The UDP signaling port is not covered by the key.

## Configure the game

Click **Copy** beside **Steam launch option** in the relay app and paste the value
into the game's Steam launch options:

```text
/Rebe/HjmUriStr:http://127.0.0.1:5080
```

This option is the same on every computer. Do not replace `127.0.0.1` with the
host's address: the game must talk to its own local relay.

Start the relay before opening the game. Have all players search at roughly
the same time.

## Connection checks

From a Windows player:

```powershell
ping 10.205.138.26
Test-NetConnection 10.205.138.26 -Port 6080
```

From Linux or Steam Deck:

```bash
ping 10.205.138.26
nc -vz 10.205.138.26 6080
```

Replace the address with the host's actual address. A failed TCP check means the
Player connection URL, backend process, VPN membership, port forwarding, or host
firewall needs attention. A successful TCP check does not replace the
UDP `5070` firewall rule required for signaling.

## Troubleshooting

### The host app cannot start the backend

The selected backend folder must contain `ReVerse.Capture.exe` and `e_sqlite3.dll`
on Windows, or `ReVerse.Capture` and `libe_sqlite3.so` on Linux. Re-extract the
backend ZIP if one of them is missing.
Open **Advanced command** to inspect the generated settings before clicking
**Start backend**.

### The address for players is wrong or missing

Connect the VPN or network first, then click **Detect**. When the computer has
several addresses, a menu shows them with the name of their network adapter. Any
other address can be typed in.

### A remote player cannot connect

Confirm that the player is in the same VPN or network, if you use one, and is using the host's
Player connection URL on TCP `6080`. Check the host firewall and verify that the backend
terminal is still running. Do not use `localhost` or `127.0.0.1` as a remote
player's backend address.

### Everyone remains in “searching for players”

Confirm that every relay is running, every game uses the local launch option,
all players use the same Player connection URL, and the backend **Players** value matches
the intended group size, or that **Fill wait** is above 0 so a smaller group can start. After a backend restart, stop and restart the relays
and games before searching again so stale sessions are not reused.

### Where to look for backend evidence

The backend writes request logs under its `logs` directory, including files
named like `requests-YYYY-MM-DD.jsonl`. The backend terminal also shows startup,
matchmaking, signaling, and error messages. Keep a copy of the relevant log
period when reporting a failed search.

## Legal notice

This is an unofficial community project. Use it at your own risk. See
[LICENSE](LICENSE) for the project's disclaimer and third-party rights notice.
