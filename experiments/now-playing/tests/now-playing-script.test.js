// Checks Web/now-playing.js against a stand-in for the web player (Events, playback manager, ApiClient).
// Run: node experiments/now-playing/tests/now-playing-script.test.js experiments/now-playing/Web/now-playing.js
const fs = require('fs'); const vm = require('vm');
const src = fs.readFileSync(process.argv[2], 'utf8');
// Events like jellyfin-web utils/events.ts
const Events = {
  on(obj, type, fn) { (obj.__ev ||= {})[type] ||= []; obj.__ev[type].push(fn); },
  off(obj, type, fn) { const l = obj.__ev?.[type]; if (l) obj.__ev[type] = l.filter(f => f !== fn); },
  trigger(obj, type, args = []) { (obj.__ev?.[type] || []).slice().forEach(fn => fn.apply(obj, [{ type }, ...args])); }
};
let intervals = [];
let answers = [];
const win = {
  Events,
  ApiClient: { getUrl: (p, q) => p + '?itemId=' + q.itemId, getJSON: (url) => { calls.push(url); return Promise.resolve(answers.shift()); } },
};
const calls = [];
const ctx = { window: win, console: { info(){}, warn: console.warn, debug(){} },
  setTimeout: (f, ms) => setTimeout(f, ms), setInterval: (f) => { intervals.push(f); return intervals.length; }, clearInterval: (id) => { intervals[id-1] = null; } };
vm.createContext(ctx); vm.runInContext(src, ctx);

const station = { Id: 'abc', Name: 'FIP', ChannelId: 'ch1', MediaType: 'Audio', Album: undefined, Artists: undefined, ArtistItems: undefined };
const player = { isLocalPlayer: true, name: 'Html Audio Player' };
const pm = { current: null, getCurrentPlayer() { return player; }, currentItem() { return this.current; },
  getPlayerState() { return { NowPlayingItem: Object.assign({}, this.current), PlayState: {} }; } };
const lines = (it) => { let l1 = it.Name, l2; if (it.ArtistItems?.length) l2 = it.ArtistItems.map(a=>a.Name).join(', '); else if (it.Artists?.length) l2 = it.Artists.join(', '); else if (it.Album) { l2 = l1; l1 = it.Album; } return [l1, l2]; };
let bar = null; Events.on(player, 'statechange', (e, state) => { bar = lines(state.NowPlayingItem); });
const tick = () => new Promise(r => setTimeout(r, 20));
const assert = (c, m) => { if (!c) { console.error('FAIL', m, JSON.stringify(bar)); process.exitCode = 1; } else console.log('ok', m); };
(async () => {
  pm.current = station;
  answers.push({ IsStation: true, Station: 'FIP', Song: { Artist: 'Miles Davis', Title: 'So What', Album: 'Kind of Blue' } });
  Events.trigger(pm, 'playbackstart', [player, {}]); await tick(); await tick();
  assert(calls[0] === 'InternetRadioNowPlaying/Current?itemId=abc', 'asks with item id');
  assert(bar && bar[0] === 'So What' && bar[1] === 'Miles Davis · FIP', 'bar shows song');
  assert(pm.getPlayerState().NowPlayingItem.Album === 'Kind of Blue', 'album set');
  answers.push({ IsStation: true, Station: 'FIP', Song: { Artist: 'Miles Davis', Title: 'So What' } });
  bar = null; intervals.filter(Boolean)[0](); await tick();
  assert(bar === null, 'no redraw when unchanged');
  answers.push({ IsStation: true, Station: 'FIP', Song: { Show: 'Club Jazzafip' } });
  intervals.filter(Boolean)[0](); await tick();
  assert(bar[0] === 'Club Jazzafip' && bar[1] === 'FIP', 'show name');
  answers.push({ IsStation: true, Station: 'FIP', Song: { Problem: 'no title' } });
  intervals.filter(Boolean)[0](); await tick();
  assert(bar[0] === 'FIP' && bar[1] === undefined, 'falls back to station name');
  answers.push({ IsStation: true, Station: 'FIP', Song: { Artist: 'A', Title: 'B' } });
  intervals.filter(Boolean)[0](); await tick();
  Events.trigger(pm, 'playbackstop', [{}]); pm.current = null; await tick();
  assert(station.Name === 'FIP' && station.Artists === undefined && station.Album === undefined, 'restored on stop');
  assert(intervals.filter(Boolean).length === 0, 'polling stopped');
  // non-station channel item
  const other = { Id: 'x', Name: 'Podcast', ChannelId: 'ch2', MediaType: 'Audio' }; pm.current = other;
  answers.push({ IsStation: false });
  Events.trigger(pm, 'playbackstart', [player, {}]); await tick(); await tick();
  assert(other.Name === 'Podcast' && intervals.filter(Boolean).length === 0, 'other channel left alone');
  // ordinary library audio: no request
  const n = calls.length; pm.current = { Id: 'y', Name: 'Song', MediaType: 'Audio' };
  Events.trigger(pm, 'playbackstart', [player, {}]); await tick();
  assert(calls.length === n, 'library music not asked about');
  // remote player
  player.isLocalPlayer = false; pm.current = station; Events.trigger(pm, 'playerchange', []); await tick();
  assert(calls.length === n, 'remote player not handled by script');
})();
