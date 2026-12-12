"""Detailed logging records a complete matchmaking timeline and the time spent in each step."""
import json
import tempfile
import time
from pathlib import Path

from detailed_logging_contract import records
from matchmaking_flow import Harness, cancel, event, join_body, offer, ticket


def wait(h, kind, match=lambda data: True, seconds=8):
    deadline = time.monotonic() + seconds
    while True:
        found = [r['data'] for r in records(h.folder) if r['type'] == kind and match(r['data'])]
        if found:
            return found
        assert time.monotonic() < deadline, f'{kind} was not recorded'
        time.sleep(.05)


def main():
    with tempfile.TemporaryDirectory(prefix='reverse-timing-') as directory:
        marker = Path(directory) / 'detailed-logs.enabled'
        marker.write_text('enabled', encoding='utf-8')
        h = Harness(extra_env={'Capture__DetailedLogsControlFile': str(marker)})
        try:
            a, b, c, d = [h.account() for _ in range(4)]
            wa, wb, wc, wd = [h.connect(p) for p in (a, b, c, d)]
            h.request('POST', '/v1/matchmaking/ticket', a, ticket(a), headers={'X-Relay-Trace-Id': 'trace-a'})
            waiting = wait(h, 'ticketsWaiting')[0]['tickets']
            assert [(t['account'], t['reason'], t['compatiblePlayers'], t['targetPlayers']) for t in waiting] == [
                (a['id'], 'more_players_needed', 1, 2)]
            wrong = h.request('POST', '/v1/matchmaking/ticket', c, ticket(c, build=2))
            elsewhere = h.request('POST', '/v1/matchmaking/ticket', d, ticket(d, region='elsewhere'))
            mismatch = wait(h, 'ticketsWaiting', lambda r: len(r['tickets']) == 3)[0]['tickets'][0]
            assert (mismatch['attributeMismatches'], mismatch['regionMismatches']) == (1, 1), mismatch
            cancel(h, c, wrong), cancel(h, d, elsewhere)
            ended = {t['account']: t for t in wait(h, 'ticketEnded', lambda r: r['account'] == d['id']) + wait(h, 'ticketEnded', lambda r: r['account'] == c['id'])}
            assert all(t['reason'] == 'canceled' and t['previousState'] == 'queued' for t in ended.values())

            h.request('POST', '/v1/matchmaking/ticket', b, ticket(b))
            event(wa, 'tickets:submitted'), event(wb, 'tickets:submitted')
            session = offer(wa)
            assert offer(wb) == session
            formed = wait(h, 'matchFormed')[0]
            assert formed['sessionId'] == session and not formed['partial']
            assert {m['account'] for m in formed['members']} == {a['id'], b['id']}
            assert 0 <= formed['sinceLastTicketMs'] < 2000
            assert max(m['waitedMs'] for m in formed['members']) >= formed['sinceLastTicketMs']
            for account in (a, b):
                h.request('POST', '/v1/gameSession/member/players', account, join_body(account), headers={'X-Be-Session-Id': session})
            joined = wait(h, 'playerJoined', lambda r: r['account'] == b['id'])[0]
            assert joined['sessionId'] == session and joined['joined'] == joined['reserved'] == 2

            delays = []
            for _ in range(7):
                h.request('DELETE', '/v1/gameSession', a, headers={'X-Be-Session-Id': session})
                for ws in (wa, wb):
                    while json.loads(ws.recv()).get('dataType') != 'matchmaking:tickets:failed':
                        pass
                h.request('POST', '/v1/matchmaking/ticket', a, ticket(a))
                h.request('POST', '/v1/matchmaking/ticket', b, ticket(b))
                event(wa, 'tickets:submitted'), event(wb, 'tickets:submitted')
                session = offer(wa)
                assert offer(wb) == session
                delays.append(wait(h, 'matchFormed', lambda r: r['sessionId'] == session)[0]['sinceLastTicketMs'])
            assert sorted(delays)[3] < 50, f'matches wait for a timer: {delays}'

            request = wait(h, 'httpResponseEnd', lambda r: r['relayTraceId'] == 'trace-a')[0]
            assert request['method'] == 'POST' and request['path'] == '/v1/matchmaking/ticket' and not request['isWebSocket']
            assert list(request['phasesMs']) == ['identity', 'bodyRead', 'matchmaking', 'requestLog', 'responseWrite'], request
            assert sum(request['phasesMs'].values()) <= request['durationMs'] + .01
            assert 0 < request['responseStartedMs'] <= request['durationMs'], request
            sent = wait(h, 'webSocketMessage', lambda r: r.get('dataType') == 'matchmaking:offers:created')
            assert len(sent) >= 2 and all(m['queueMs'] >= 0 and m['sendMs'] >= 0 and m['sequence'] > 0 for m in sent)

            h.request('DELETE', '/v1/gameSession', a, headers={'X-Be-Session-Id': session})
            closed = wait(h, 'sessionEnded', lambda r: r['sessionId'] == session)
            assert len(closed) == 1 and closed[0]['reason'] == 'closed_by_representative'

            h.request('POST', '/v1/matchmaking/ticket', a, ticket(a))
            wa.close(timeout=.1)
            assert wait(h, 'ticketEnded', lambda r: r['reason'] == 'disconnected')[0]['account'] == a['id']
            assert not wait(h, 'notificationClosed', lambda r: r['account'] == a['id'])[0]['queueOverflowed']
            h.request('POST', '/v1/matchmaking/ticket', b, ticket(b))
            assert wait(h, 'ticketEnded', lambda r: r['reason'] == 'expired')[0]['sinceSubmittedMs'] >= 3000

            timing = wait(h, 'matchmakingTiming')[0]
            assert timing['tickDuration']['count'] > 0 and timing['tickDelay']['count'] > 0
            server = wait(h, 'serverTiming')[0]
            assert server['intervalMs'] > 4000 and server['detailedLog']['droppedRecords'] == 0
            print('PASS immediate matching, matchmaking timeline, waiting reasons, request phases, notification delays and server timing')
        finally:
            h.close()


if __name__ == '__main__':
    main()
