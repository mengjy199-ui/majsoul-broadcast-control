const { test } = require('node:test');
const assert = require('node:assert/strict');
const install = require('../control-bridge.cjs');

function setup() {
  function tracker() {
    const listeners = [];
    return {
      gameUuid: 'audit-game', players: [0, 1, 2, 3].map(seat => ({ seat, nickname: `测试${seat + 1}` })),
      resetState() {}, onLog(callback) { listeners.push(callback); },
      action(name, data) { for (const listener of listeners) listener(`[audit] action ${name} seat=0 data=${JSON.stringify(data)}`); }
    };
  }
  const observe = tracker(), liveObserve = tracker();
  const broadcast = { handleMessage() {}, send() {}, setObserve(state) { this.state = state; } };
  install({ broadcast, observe, liveObserve, liqi: {}, logger: { error() {} }, electron: {} });
  const read = (gameUuid = 'audit-game') => {
    broadcast.setObserve({ gameUuid });
    return broadcast.state.roundResults;
  };
  return { observe, liveObserve, read, broadcast };
}

test('reinstalling leaves handlers intact and the game cache evicts old observations', () => {
  const { observe, liveObserve, read, broadcast } = setup();
  const handle = broadcast.handleMessage;
  const setObserve = broadcast.setObserve;
  install({ broadcast, observe, liveObserve });
  assert.equal(broadcast.handleMessage, handle);
  assert.equal(broadcast.setObserve, setObserve);
  for (let game = 0; game < 100; game++) {
    observe.gameUuid = 'cache-' + game;
    observe.action('RecordNewRound', { chang: 0, ju: 0, ben: 0 });
    observe.action('RecordHule', { hules: [{ seat: 0, zimo: true }] });
  }
  assert.equal(read('cache-0').length, 0);
  assert.equal(read('cache-35').length, 0);
  assert.equal(read('cache-36').length, 1);
  assert.equal(read('cache-99').length, 1);
});

test('three-player snapshots remove the padded seat and use three seat winds', () => {
  const { observe, broadcast } = setup();
  observe.action('RecordNewRound', { chang: 1, ju: 2, scores: [30000, 41000, 34000] });
  const players = [30000, 41000, 34000, 0].map((score, seat) => ({ seat, score, wind: 0 }));
  broadcast.setObserve({
    gameUuid: 'audit-game',
    round: { ju: 2 },
    players,
    ended: true,
    finalRanking: [players[1], players[2], players[0], players[3]]
  });
  assert.deepEqual(broadcast.state.players.map(player => player.wind), [1, 2, 0]);
  assert.deepEqual(broadcast.state.finalRanking.map(player => [player.seat, player.rank]), [[1, 1], [2, 2], [0, 3]]);
});

test('three-player terminal draw uses public deltas instead of stale tracker scores', () => {
  const { observe, broadcast } = setup();
  observe.action('RecordNewRound', { chang: 1, ju: 2, scores: [30000, 41000, 34000] });
  observe.action('RecordNoTile', {
    gameend: true, scores: [{ old_scores: [30000, 41000, 34000], delta_scores: [2000, -1000, -1000] }]
  });
  const players = [30000, 41000, 34000, 0].map((score, seat) => ({ seat, score, wind: 0 }));
  broadcast.setObserve({ gameUuid: 'audit-game', round: { ju: 2 }, players, ended: true, finalRanking: [] });
  assert.deepEqual(broadcast.state.finalRanking.map(player => player.totalPoint), [40000, 33000, 32000]);
});

test('multiple winners and replay keep a single round with known payer', () => {
  const { observe, read } = setup();
  observe.action('RecordNewRound', {chang:0,ju:0,ben:0});
  observe.action('RecordDiscardTile', {seat:3,tile:'3m'});
  observe.action('RecordHule', {hules:[{seat:0,hu_tile:'3m',point_sum:8000,fans:[{id:1,val:1}]},{seat:1,hu_tile:'3m',point_sum:3900}],scores:[33000,28900,25000,13100]});
  const first = read()[0];
  assert.equal(first.winners.length,2);
  assert.equal(first.winners[0].fromSeat,3);
  observe.resetState();
  observe.action('RecordNewRound', {chang:0,ju:0,ben:0});
  observe.action('RecordHule', {hules:[{seat:0,hu_tile:'3m'}]});
  const result = read();
  assert.equal(result.length,1);
  assert.equal(result[0].winners.length,2);
  assert.equal(result[0].winners[0].fromSeat,3);
  assert.equal(result[0].winners[0].points,8000);
  assert.equal(result[0].timestamp,first.timestamp);
});

test('missing round and payer stay unknown instead of becoming east one', () => {
  const { observe, read } = setup();
  observe.action('RecordHule', {hules:[{seat:1,hu_tile:'3m'}]});
  const result = read()[0];
  assert.equal(result.chang,null);
  assert.equal(result.roundKnown,false);
  assert.equal(result.winners[0].fromSeat,null);
  assert.match(result.key,/:unknown:/);
});

test('exhaustive draw retains only publicly revealed hands', () => {
  const { liveObserve, read } = setup();
  liveObserve.action('RecordNewRound', {});
  liveObserve.action('RecordNoTile', {players:[{tingpai:false,hand:['private-unrevealed-hand']},{tingpai:true,hand:['1m']}],scores:[]});
  const result = read()[0];
  assert.equal(result.type,'noTile');
  assert.equal(result.raw.players[0].hand,undefined);
  assert.deepEqual(result.raw.players[1].hand,['1m']);
  assert.doesNotMatch(JSON.stringify(result),/private-unrevealed-hand/);
});

test('yakuman uses its own count and preserves exact points', () => {
  const { observe, read } = setup();
  observe.action('RecordNewRound', {});
  observe.action('RecordHule', {hules:[{seat:0,zimo:true,yiman:true,count:2,fu:0,point_sum:96000,point_zimo_xian:32000}]});
  const winner=read()[0].winners[0];
  assert.equal(winner.han,null);
  assert.equal(winner.yakumanCount,2);
  assert.equal(winner.fromSeat,null);
  assert.equal(winner.points,96000);
});

test('a cancelled delayed observation cannot replace the next table or undo its start', async () => {
  const previous = process.env.MAJSOUL_V29_CONTROL_TOKEN;
  const token = 'local-test-only';
  process.env.MAJSOUL_V29_CONTROL_TOKEN = token;
  let context;
  try { context = setup(); }
  finally {
    if (previous === undefined) delete process.env.MAJSOUL_V29_CONTROL_TOKEN;
    else process.env.MAJSOUL_V29_CONTROL_TOKEN = previous;
  }
  const { broadcast, observe, liveObserve } = context;
  const replies = {};
  broadcast.send = (_, message) => { replies[message.requestId] = message; };
  broadcast.setMode = mode => { broadcast.mode = mode; };
  observe.stop = () => {};
  let stops = 0, finish;
  liveObserve.stop = () => { stops++; };
  liveObserve.start = id => id === 'old' ? new Promise(resolve => { finish = resolve; }) : Promise.resolve();
  const send = (requestId, command, gameUuid) => broadcast.handleMessage({}, JSON.stringify({
    type: 'control', requestId, token, command, data: { mode: 'delayed', gameUuid }
  }));
  const pending = send('a', 'observe.start', 'old');
  await send('b', 'observe.stop');
  broadcast.setObserve({ gameUuid: 'old' });
  assert.equal(broadcast.state, null);
  assert.equal(broadcast.mode, 'idle');
  await send('c', 'observe.start', 'new');
  broadcast.setObserve({ gameUuid: 'new' });
  finish();
  await pending;
  broadcast.setObserve({ gameUuid: 'old', ended: true });
  assert.equal(broadcast.state.gameUuid, 'new');
  assert.equal(stops, 1);
  assert.equal(replies.a.ok, false);
  assert.equal(replies.b.ok, true);
  assert.equal(replies.c.ok, true);
});
