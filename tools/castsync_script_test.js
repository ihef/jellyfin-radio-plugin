// Checks the cast player resync in NowPlaying/now-playing.js against a stand-in for the web client's
// remote player (plugins/sessionPlayer), playback manager, ApiClient and the client library's live connection.
// Run: node tools/castsync_script_test.js Jellyfin.Plugin.InternetRadio/NowPlaying/now-playing.js
const fs = require('fs'); const vm = require('vm');
const src = fs.readFileSync(process.argv[2], 'utf8');
const Events = {
  on(obj, type, fn) { (obj.__ev ||= {})[type] ||= []; obj.__ev[type].push(fn); },
  trigger(obj, type, args = []) { (obj.__ev?.[type] || []).slice().forEach(fn => fn.apply(obj, [{ type }, ...args])); }
};
let intervals = [];
let answers = [];
let asked = 0;
let closes = 0;
let pending = null; // lets a test change the player while the server is being asked
const docHandlers = {};
const doc = { visibilityState: 'visible', addEventListener(t, f) { docHandlers[t] = f; } };
const win = {
  Events,
  addEventListener() {},
  ApiClient: {
    getCurrentUserId: () => 'u1', serverId: () => 'srv',
    getUrl: (p, q) => p + '?itemId=' + q.itemId, getJSON: () => Promise.resolve({ IsStation: false }),
    getSessions(q) { asked++; this.lastQuery = q; const a = answers.shift(); if (pending) { pending(); pending = null; } return Promise.resolve(a); },
    _sdk: { webSocket: { socket: { close() { closes++; } } } }
  }
};
const ctx = { window: win, document: doc, console: { info() {}, warn: console.warn, debug() {} },
  setTimeout: (f, ms) => setTimeout(f, Math.min(ms, 5)), setInterval: (f, ms) => { intervals.push({ f, ms }); return intervals.length; },
  clearInterval: (id) => { intervals[id - 1] = null; } };
vm.createContext(ctx); vm.runInContext(src, ctx);

const sess = (id, name, paused, extra = {}) => ({ Id: 's1', NowPlayingItem: id ? Object.assign({ Id: id, Name: name }, extra) : undefined, PlayState: { IsPaused: paused } });
const local = { isLocalPlayer: true, id: 'htmlaudioplayer' };
const remote = { isLocalPlayer: false, id: 'remoteplayer', lastPlayerData: sess('A', 'Station A', false) };
let currentPlayer = local;
const pm = { getCurrentPlayer: () => currentPlayer, currentItem: () => null, getPlayerState: () => ({}), getPlayerInfo: () => ({ id: 's1' }) };
const seen = [];
Events.on(remote, 'statechange', (e, s) => seen.push('statechange:' + (s.NowPlayingItem ? s.NowPlayingItem.Name : 'nothing')));
Events.on(remote, 'pause', () => seen.push('pause'));
Events.on(remote, 'unpause', () => seen.push('unpause'));
const tick = () => new Promise(r => setTimeout(r, 20));
const live = () => intervals.filter(Boolean);
const assert = (c, m) => { if (!c) { console.error('FAIL', m, JSON.stringify({ seen, asked, closes })); process.exitCode = 1; } else console.log('ok', m); };
const runTimer = async () => { live()[0].f(); await tick(); await tick(); };
(async () => {
  Events.trigger(pm, 'playerchange', [local]); await tick();
  assert(live().length === 0, 'no check while playing on this device');

  currentPlayer = remote;
  Events.trigger(pm, 'playerchange', [remote, {}, local]); await tick();
  assert(live().length === 1 && live()[0].ms === 10000, 'checks every 10 s while casting');

  answers.push([sess('A', 'Station A', false)]);
  await runTimer();
  assert(asked === 1 && win.ApiClient.lastQuery.ControllableByUserId === 'u1', 'asks for the sessions this user can control');
  assert(seen.length === 0 && closes === 0, 'nothing done when the player matches the server');

  // A live update came since the last look, and it differs from what the server says now: the
  // connection works, the server just moved on; the player is updated but the connection is kept.
  remote.lastPlayerData = sess('A', 'Song 1 on Station A', false);
  answers.push([sess('A', 'Song 2 on Station A', false)]);
  await runTimer();
  assert(seen.join() === 'statechange:Song 2 on Station A' && closes === 0, 'updates a song name without reopening a working connection');

  // No update since the last look, and the server plays another station: update and reopen.
  seen.length = 0;
  answers.push([sess('B', 'Station B', false, { PrimaryImageTag: 'tag1' })]);
  await runTimer();
  assert(seen.join() === 'statechange:Station B', 'shows the station the server says');
  assert(remote.lastPlayerData.NowPlayingItem.ImageTags.Primary === 'tag1' && remote.lastPlayerData.NowPlayingItem.ServerId === 'srv', 'picture and server id filled in like the app does');
  assert(closes === 1, 'reopens the quiet live connection');

  // Paused on the server, playing on the player.
  seen.length = 0;
  answers.push([sess('B', 'Station B', true)]);
  await runTimer();
  assert(seen.join() === 'statechange:Station B,pause', 'pause button follows the server');

  // A live update arrives while the server is being asked: it wins, nothing is changed.
  seen.length = 0;
  answers.push([sess('C', 'Station C', false)]);
  pending = () => { remote.lastPlayerData = sess('C', 'Station C (live)', false); };
  await runTimer();
  assert(seen.length === 0 && remote.lastPlayerData.NowPlayingItem.Name === 'Station C (live)', 'a newer live update is kept');

  // The cast session is gone on the server: left to the app.
  answers.push([]);
  await runTimer();
  assert(seen.length === 0, 'session gone: nothing changed');

  // Back to the front of the screen with the player behind: checks at once and reopens the connection.
  seen.length = 0; closes = 0;
  remote.lastPlayerData = sess('C', 'Station C', false);
  answers.push([sess('FLAC', 'Test Song', false)]);
  docHandlers.visibilitychange(); await tick(); await tick(); await tick();
  assert(seen.join() === 'statechange:Test Song' && closes === 1, 'app back in front: catches up and reopens');

  // In the background: no requests.
  const before = asked; doc.visibilityState = 'hidden';
  await runTimer();
  assert(asked === before, 'no checks while the app is in the background');
  doc.visibilityState = 'visible';

  // Cast ends: checks stop.
  currentPlayer = local;
  Events.trigger(pm, 'playerchange', [local, {}, remote]); await tick();
  assert(live().length === 0, 'checks stop when casting ends');
})();
