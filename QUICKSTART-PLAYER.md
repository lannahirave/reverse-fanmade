# Player quick start

The host runs the shared backend. You run the Avalonia relay on your own
computer and point it at the host.

Download the relay package from the [ReVerse v0.2.0 release](https://github.com/lannahirave/reverse-fanmade/releases/tag/v0.2.0).

## 1. Get the connection details

If your group uses a VPN such as ZeroTier, Tailscale, Radmin VPN or Hamachi, install it, join the
host's network and wait until the host authorizes you. Skip this if the host runs
a server on the internet.

Ask the host for the **Player connection URL**. It should look similar to:

```text
http://10.205.138.26:6080
```

Do not use `127.0.0.1` or a URL containing `localhost`.

## 2. Start the relay

Download the package for your system and extract the complete folder:

- Windows: `ReVerseRelay-win-x64.zip`, then run `Relay.Avalonia.exe`.
- Linux or Steam Deck: `ReVerseRelay-linux-x64.zip`, then run:

  ```bash
  chmod +x Relay.Avalonia
  ./Relay.Avalonia
  ```

No .NET installation is required. Keep all files of the package in the same
folder. The Linux package needs glibc 2.34 or later.

In the relay app enter:

- **Username**: the account name you want to use.
- **Backend server**: the Player connection URL supplied by the host, for example
  `http://10.205.138.26:6080`.
- **Server API key (optional)**: the key supplied by the host, if any. Leave it
  empty otherwise. Enter it again each time you start the app.

There is no password. The username is your account and is not case-sensitive:
entering the same username again, on any PC, continues the same account. Click **Start relay** and leave the app running.
The status beneath the button changes from **Signing in** to
**Running — waiting for game**, then to **Running — connected to backend**
after the game connects.

## 3. Set the game launch option

Click **Copy** beside **Steam launch option** in the relay app, then paste it into
the game's Steam launch options. The value is:

```text
/Rebe/HjmUriStr:http://127.0.0.1:5080
```

This local address is intentional: the game talks to your own relay, while
the relay talks to the host through the Player connection URL.

![Steam launch options example](assets/image.png)

## 4. Test the connection

On Windows, these checks can confirm that the backend is reachable. A server on
the internet may not answer `ping`; the port check is what counts:

```powershell
ping 10.205.138.26
Test-NetConnection 10.205.138.26 -Port 6080
```

On Linux or Steam Deck:

```bash
ping 10.205.138.26
nc -vz 10.205.138.26 6080
```

Replace the address with the one the host gave you. A failed port check means
the host should verify the backend is running, the URL is correct, and TCP
6080 is allowed through its firewall.

## 5. Play

Start the relay before opening the game. Have all players search at roughly
the same time. If the host changes the match size or restarts the backend,
restart the relay and game before searching again.
