"""Fifty accounts are matched into one group and fifty players fill one private room.

Synthetic control-plane contract, not proof of stock-client gameplay.
"""
from concurrent.futures import ThreadPoolExecutor
import json

from matchmaking_flow import Harness, event, join_body, offer, ticket
from private_match_contract import create_body

PLAYERS = 50


def events_until(ws, suffix, count):
    seen = 0
    while seen < count:
        if json.loads(ws.recv())['dataType'].endswith(suffix):
            seen += 1


def join_all(h, accounts, session, headers=None):
    for account in accounts:
        h.request('POST', '/v1/gameSession/member/players', account, join_body(account),
                  headers={'X-Be-Session-Id': session, **(headers or {})})


def roster(h, account, session):
    value = h.request('GET', '/v1/gameSession', account, headers={'X-Be-Session-Ids': session})['gameSessions'][0]
    return value['maxPlayers'], {player['accountId'] for player in value['member']['players']}


def main():
    h = Harness(extra_env={'Matchmaking__Rulesets__test': str(PLAYERS), 'Matchmaking__TicketLifetimeSeconds': '60',
                           'Matchmaking__JoinLifetimeSeconds': '60'})
    try:
        with ThreadPoolExecutor(8) as pool:
            accounts = list(pool.map(lambda _: h.account(), range(PLAYERS)))
        ids = {account['id'] for account in accounts}
        sockets = [h.connect(account) for account in accounts]
        for account, ws in zip(accounts, sockets):
            h.request('POST', '/v1/matchmaking/ticket', account, ticket(account))
            event(ws, 'tickets:submitted')
        sessions = {offer(ws) for ws in sockets}
        assert len(sessions) == 1, sessions
        session = sessions.pop()
        join_all(h, accounts, session)
        for ws in sockets:
            events_until(ws, 'players:created', 1)
        assert roster(h, accounts[-1], session) == (PLAYERS, ids)
        h.request('DELETE', '/v1/gameSession', accounts[0], headers={'X-Be-Session-Id': session})

        host, guests = accounts[0], accounts[1:]
        room = h.request('POST', '/v1/gameSession', host, create_body(host, PLAYERS))['gameSessions'][0]
        keyword = {'X-Be-Session-Keyword': room['keyword']}
        join_all(h, guests, room['sessionId'], keyword)
        assert roster(h, host, room['sessionId']) == (PLAYERS, ids)
        extra = h.account()
        h.connect(extra)
        h.request('POST', '/v1/gameSession/member/players', extra, join_body(extra),
                  headers={'X-Be-Session-Id': room['sessionId'], **keyword}, expected=409)
        print('PASS: fifty players are matched together, fill a private room, and the next one is refused')
    finally:
        h.close()


if __name__ == '__main__':
    main()
