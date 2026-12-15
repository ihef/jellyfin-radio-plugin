// Checks the Now playing setting on the Internet Radio settings page in jsdom against the live test server.
// Usage: NODE_PATH=<dir with jsdom> node tools/nowplayingpage_test.js Jellyfin.Plugin.InternetRadio/Configuration/configPage.html <base-url> <token>
const fs = require('fs');
const { JSDOM } = require('jsdom');
const [, , file, base, token] = process.argv;
const auth = `MediaBrowser Client="t", Device="t", DeviceId="t1", Version="1", Token="${token}"`;
const fails = [];
const check = (name, ok, detail) => { console.log((ok ? 'PASS ' : 'FAIL ') + name + (!ok && detail !== undefined ? '  [' + JSON.stringify(detail) + ']' : '')); if (!ok) fails.push(name); };
const wait = (ms) => new Promise((r) => setTimeout(r, ms));

const html = fs.readFileSync(file, 'utf8');
const dom = new JSDOM(`<!DOCTYPE html><html><body>${html}</body></html>`, {
  runScripts: 'dangerously', pretendToBeVisual: true,
  beforeParse(window) {
    window.fetch = fetch; window.Response = Response;
    let confirmAnswer = true;
    window.__setConfirm = (v) => { confirmAnswer = v; };
    window.Dashboard = {
      showLoadingMsg() {}, hideLoadingMsg() {}, alert(m) { console.log('alert', m); },
      confirm(message, title, cb) { window.__lastConfirm = message; cb(confirmAnswer); },
    };
    window.ApiClient = {
      getUrl: (name) => base + '/' + name,
      getJSON: (url) => fetch(url, { headers: { Authorization: auth } }).then((r) => (r.ok ? r.json() : Promise.reject(r))),
      ajax: (req) => fetch(req.url, {
        method: req.type, body: req.data, headers: { Authorization: auth, 'Content-Type': req.contentType },
      }).then((r) => (r.ok ? (req.dataType === 'json' ? r.json() : r) : Promise.reject(r))),
    };
  },
});
const w = dom.window; const d = w.document;
const $ = (s) => d.querySelector(s);
const server = async () => (await (await fetch(base + '/InternetRadio/Stations', { headers: { Authorization: auth } })).json());
// A save checks again any station whose last stream check failed, which can take up to 10 s.
const settled = async (want) => { for (let i = 0; i < 30; i++) { if (!w.document.querySelector('#irShowNowPlaying').disabled && (await server()).ShowNowPlaying === want && $('#irNowPlayingMessage').textContent) return; await wait(500); } };
const injected = async () => (await (await fetch(base + '/web/index.html')).text()).includes('InternetRadio/NowPlaying/ClientScript');

(async () => {
  const start = await server();
  $('#InternetRadioConfigPage').dispatchEvent(new w.Event('pageshow'));
  await wait(800);
  check('box shows the saved setting', $('#irShowNowPlaying').checked === (start.ShowNowPlaying !== false), start.ShowNowPlaying);
  check('script is in the web page while on', !start.ShowNowPlaying || await injected());

  $('#irShowNowPlaying').checked = false;
  $('#irShowNowPlaying').dispatchEvent(new w.Event('change', { bubbles: true }));
  await settled(false);
  let now = await server();
  check('unticking saves the setting off', now.ShowNowPlaying === false, now.ShowNowPlaying);
  check('unticking keeps the stations', now.Stations.length === start.Stations.length);
  check('message says to reload', /Reload/.test($('#irNowPlayingMessage').textContent), $('#irNowPlayingMessage').textContent);
  check('script left out of the web page while off', !(await injected()));

  $('#irShowNowPlaying').checked = true;
  $('#irShowNowPlaying').dispatchEvent(new w.Event('change', { bubbles: true }));
  await settled(true);
  now = await server();
  check('ticking saves the setting on', now.ShowNowPlaying === true, now.ShowNowPlaying);
  check('script back in the web page', await injected());

  console.log(fails.length ? `${fails.length} failed` : 'all passed');
  process.exit(fails.length ? 1 : 0);
})();
