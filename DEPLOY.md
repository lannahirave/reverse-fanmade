# Run a server

A server on the internet lets everyone play without a VPN and without anyone's
own computer staying on. Players need only the relay app, the server's address
and its key.

The server is a Docker image, `ghcr.io/lannahirave/reverse-server`, for x64 and
ARM machines. It chooses its settings, finds its public address, creates a key on
the first start, keeps accounts and logs in one data folder and deletes logs
after 14 days. The files for a new machine also update it every night.

It needs one small machine with a public address: 512 MB of memory is enough.
Players must reach **TCP 6080** and **UDP 5070**.

## AWS

1. Download [deploy/aws.yaml](deploy/aws.yaml).
2. In the AWS console, open **CloudFormation** in the region closest to the
   players, choose **Create stack**, **With new resources**, **Upload a template
   file** and select the file.
3. Enter a name and an **ApiKey**: 16 to 128 letters, digits, dots, dashes or
   underscores. Change the number of players if needed.
4. Continue to the end, confirm that the stack may create an IAM role, and
   submit it.
5. After about five minutes, copy **BackendServer** from the **Outputs** tab and
   send it to the players together with the key.

The stack creates the machine, a fixed address and the firewall rules. AWS
charges for the machine, its disk and the address while the stack exists;
deleting the stack removes everything, including the accounts.

To open a terminal on the machine, select it under **EC2**, choose **Connect**
and then **Session Manager**. No SSH key is needed.

## Any other machine

This works on a virtual server of any provider, such as Hetzner, DigitalOcean,
OVH, Oracle Cloud, Google Compute Engine or Azure, with a current Ubuntu or
Debian.

1. In the provider's firewall, allow incoming TCP 6080 and UDP 5070.
2. Run this command on the machine:

   ```bash
   curl -fsSL https://raw.githubusercontent.com/lannahirave/reverse-fanmade/main/deploy/install.sh | sudo bash
   ```

3. Send the players the address and the key that it prints.

Settings can be given in the same command and are kept for later:

```bash
curl -fsSL https://raw.githubusercontent.com/lannahirave/reverse-fanmade/main/deploy/install.sh | sudo PLAYERS=4 API_KEY=choose-a-long-key bash
```

Services that run only web applications, such as Render, Heroku, Vercel or
Google Cloud Run, cannot be used because they do not accept UDP.

## Docker without the script

Copy [deploy/compose.yaml](deploy/compose.yaml) to an empty folder and run:

```bash
docker compose up -d
docker compose logs
```

The log shows the address and the key. To change settings, copy
[deploy/server.env.example](deploy/server.env.example) to `.env` in the same
folder, edit it and run `docker compose up -d` again.

## Windows without Docker

The backend package runs as a server too. In its folder, run:

```powershell
.\ReVerse.Capture.exe --Server:Enabled=true --Server:Players=6
```

Allow TCP 6080 and UDP 5070 in Windows Firewall and in the provider's firewall.
Updates are manual in this case.

## Look after the server

On AWS and after the install script, everything is in `/opt/reverse`. Run these
commands there with `sudo`:

| Task | Command |
| --- | --- |
| Show the address and the key again | `docker compose restart && docker compose logs --tail 40` |
| Change players, key or address | edit `.env`, then `docker compose up -d` |
| Update now | `docker compose pull && docker compose up -d` |
| Stay on one release, or go back to one | set `VERSION=v0.3.0` in `.env`, then `docker compose up -d` |
| Stop the nightly update | `systemctl disable --now reverse-update.timer` |
| Stop the server | `docker compose stop` |
| Copy the data to this folder | `docker compose stop && docker compose cp server:/data ./backup && docker compose start` |

An update or a restart ends running matches. The nightly update runs at about
05:00 in the machine's time zone and only restarts the server when there is a new
release.

## Move existing accounts to the server

Copy `accounts.db` from the `data` folder of the stopped old backend to
`/opt/reverse` on the new machine, then run there with `sudo`:

```bash
docker compose stop
docker run --rm -v reverse_data:/data -v "$PWD":/from:ro ubuntu:24.04 install -o 1654 -g 1654 -m 600 /from/accounts.db /data/accounts.db
docker compose start
```

This replaces the accounts that the new server already has.

## Settings

Each setting is an environment variable. Any other backend setting can be given
as well and takes precedence.

| Variable | Default | Meaning |
| --- | --- | --- |
| `Server__PublicHost` | found automatically | Public IP address or host name that players can reach |
| `Server__Players` | `6` | Players per match, 2 to 50 |
| `Server__FillWaitSeconds` | `15` | Seconds to wait before a smaller group starts; 0 always waits for the full number |
| `Access__ApiKey` | created on the first start | Key that players enter in the relay |
| `Server__Open` | `false` | `true` runs without a key: anyone who knows the address can play |
| `Capture__LogRetentionDays` | `14` | Days to keep logs; 0 keeps them forever |

## Security

- Players and server talk over plain HTTP, so the key can be read by someone who
  can see the network traffic. Use a key that is used nowhere else and change it
  when it leaks. For encryption, put a reverse proxy with HTTPS in front of TCP
  6080 and give players the `https://` address.
- There are no passwords. Anyone with the key can play under any username.
