# File logging

Request and detailed-traffic JSONL records use Serilog. Files roll daily and at 1,000,000 bytes (1 MB). Serilog finishes the current record before rolling, so a file can exceed the threshold by one complete record. Oversized records remain intact.

Files use `requests-YYYYMMDD.jsonl` and `detailed-traffic-YYYYMMDD.jsonl`, with numbered suffixes when a file rolls by size. Existing files are retained; the limit applies to each file, not total disk usage.

Request and backend records retain their existing JSON structure and are flushed after each write. Detailed-traffic records are queued in memory and written by a background worker, so recording does not delay requests or player traffic. The queue holds 16,384 records or 32 MB; records beyond that are counted in a `loggingGap` record. Shutdown writes the remaining records; ending the process abruptly can lose the last ones. File handles are reused and released at shutdown. Detailed logging remains opt-in through the existing control file or toggle. The relay uses the same detailed-traffic file policy.

File-write failures are reported without failing requests or notification delivery. Records that cannot be written are not retained in memory or retried. Console messages describe startup, sign-ins, player connections, searches, lobby changes and shutdown. Routine route traces and protocol settings stay in files. Console errors omit stack traces.

`backend-YYYYMMDD.jsonl` stores structured application diagnostics, request durations, event properties and full exception details. It is always enabled and uses the same daily and 1 MB rolling policy. `requests-*.jsonl` keeps the existing request records; `detailed-traffic-*.jsonl` remains opt-in for full traffic recording. A failed backend log destination produces a console warning directly.

## Timing records

The **DETAILED LOGS** switch in the relay also records timing, in the same `detailed-traffic-*.jsonl` files. There is no separate setting. Every duration is in milliseconds and is measured on one machine, so the clocks of different machines do not need to match. Summaries contain `count`, `averageMs`, `p50Ms`, `p95Ms`, `p99Ms` and `maxMs` and start again after each report.

Backend, one record per event. `sessionId` in matchmaking records equals `session` in signaling records, so one value selects the whole history of a match:

| Type | What it shows |
| --- | --- |
| `ticketSubmitted`, `ticketEnded` | A search starting, and why it ended without a running match |
| `ticketsWaiting` | Why searches are not matched yet; written when the situation changes |
| `matchFormed` | Waiting time per player, and the delay after the last needed player arrived (`sinceLastTicketMs`) |
| `privateSessionCreated`, `playerJoined`, `playerLeft`, `representativeChanged`, `sessionEnded` | Lobby history with reasons |
| `signalingRequested`, `signalingAllocated`, `signalingBlocked` | Connection setup for the session |
| `signalingConnected`, `signalingMilestone`, `signalingClosed` | Each player's handshake time, setup steps, and close reason |
| `signalingTransport` | Handshake problems, rejected or dropped datagrams |
| `notificationReady`, `notificationClosed`, `notificationUndelivered` | Notification connection state, and events that had no connected recipient |

Backend, time spent:

| Type | What it shows |
| --- | --- |
| `httpResponseEnd` | `responseStartedMs` until the response began, plus `durationMs` and `phasesMs` for the whole request including its log entry; `relayTraceId` matches the relay's `id` |
| `webSocketMessage` | `queueMs` before sending and `sendMs` for each notification |
| `signalingTiming` | Per player every 5 seconds: see below |
| `matchmakingTiming` | Every 5 seconds: matching delay and duration, and time spent waiting for the matchmaking lock |
| `serverTiming` | Every 5 seconds: CPU, garbage collection pauses, thread pool delay, and the detailed log's own queue |

`signalingTiming` splits the time a player packet spends in the backend. `receive` and `processing` belong to packets the player sent. `deliveryQueue`, `send` and `forwardTotal` belong to packets delivered to the player; `forwardTotal` runs from arrival at the backend until sent to this player. `roundTrip` is available only for acknowledged packets, which occur mainly during connection setup. `maxPendingDeliveries` is the longest the player's queue has been; the limit is 128. When it is full, further game packets for that player are dropped and counted in `droppedDeliveries`, and the session continues.

Once a match is running, a player who leaves or loses the connection is removed and the others continue. `playerLeft` gives the reason: `member_left`, `connection_lost` or `member_disconnected`. A normal departure closes with the `signalingClosed` reason `left`. If the host leaves, `representativeChanged` names the new one. Leaving before the match is running still ends a public match.

Relay:

| Type | What it shows |
| --- | --- |
| `relayResponseEnd` | Total time, and `upstreamMs` until the backend answered |
| `relayUpstreamConnect` | Time to open a new connection to the backend, close to one network round trip |
| `relayWebSocketConnected`, `relayWebSocketFrame` | Connection time, and the time to forward each frame |

To estimate network time for a request, subtract the backend's `responseStartedMs` from the relay's `upstreamMs` for the same trace ID. Both end when the response headers are sent. The result includes `relayUpstreamConnect` time when a new connection was opened. Player packets go directly to the backend and do not appear in relay logs.

To list only the timing summaries in PowerShell:

```powershell
Get-Content logs\detailed-traffic-*.jsonl | Select-String '"type":"(signaling|matchmaking|server)Timing"'
```

Timing records are stored beside full traffic, so these files contain credentials. Do not share them unedited.

## UDP conversations

UDP logging is disabled by default, independently of full HTTP/traffic recording. Explicitly set `UdpLogging:Enabled` to `true` (environment: `UdpLogging__Enabled=true`) to enable it. The signaling listener must also be enabled for it to receive UDP.

In the Avalonia app, open **Backend host** and select **Allow UDP logging** before starting the backend. The choice is saved for future starts and is independent of the relay detailed-logging control. Stop the backend to change it. The generated command explicitly sets UDP logging on or off.

Events are written to `udp-YYYYMMDD.jsonl` under `Capture:LogDirectory`: an explanation, sender/recipient, session/connection IDs, decoded fields, the exact payload bytes as hex and UTF-8 where valid.

The file rolls daily and at **10,000,000 bytes (10 MB)**, completing the current event before rotation. The newest 500 files (5 GB) are kept; older `udp-*.jsonl` files are deleted when a new one is started. Follow forwarded messages using `forwardingId`.

`UdpLogging:Detail` (environment: `UdpLogging__Detail`) selects what is recorded:

- `Messages` (default): one event per forwarded message and recipient (`forward_queued`) with the complete message, plus connections, disconnections, rejected and dropped messages, retransmissions and closure counts.
- `Full`: additionally every step of every message: datagrams, decrypted packets, packet sequences, fragments, assembled messages, duplicate packets, queue removal, sends and acknowledgments. This is about ten times as many events; use it for a short session with few players.

With `Full`, outgoing datagrams include their originating wire sequence when available. Incoming datagrams and plaintext link through the endpoint/connection; DTLS framing does not imply a one-to-one packet mapping. An acknowledgment confirms transport receipt, not gameplay processing. Forwarded peer data currently uses an unreliable channel and is not retransmitted by the backend.

Unencrypted DTLS handshake contents, registration credentials, and incoming fragment bytes that could contain split credentials are omitted. Malformed plaintext with unknown credential locations is omitted. Complete non-credential messages and forwarded peer blocks retain their bytes. Known peer fields are decoded; unknown gameplay data is not labeled as positions or actions. Logging does not capture traffic that bypasses the backend. The separate opt-in full-traffic log keeps its existing capture behavior.

Formatting and file writes run on a background worker. `UdpLogging:QueueCapacity` limits pending record count; `UdpLogging:MaxQueuedBytes` limits copied payload bytes plus a 4 KiB allowance per record. When the queue is full, further events are counted and skipped. A `logging_gap` event and a console warning report the dropped-record counts, at most once a second and once more at shutdown. File failures are reported on the console; records that cannot be written are not retried. Shutdown drains accepted events after network workers stop. Abrupt process termination can lose queued records.

`Capture__LogRetentionDays` deletes `.jsonl`, `.log` and `.txt` files in the log folder that were last written more than that many days ago, checked every 6 hours. The default 0 keeps every file apart from the UDP limit above; a backend with `Server__Enabled=true` keeps 14 days.
