// Runs the settings page's Station files area (stage 3, D21) in jsdom against the live test server.
// Usage: NODE_PATH=<dir with jsdom> node tools/stationfilespage_test.js Jellyfin.Plugin.InternetRadio/Configuration/configPage.html <base-url> <token> <mp3-stream-base>
// Starts from an empty station list and leaves it empty.
const fs = require('fs');
const { JSDOM } = require('jsdom');
const [, , file, base, token, mp3] = process.argv;
const auth = `MediaBrowser Client="t", Device="t", DeviceId="t1", Version="1", Token="${token}"`;
const fails = [];
const check = (name, ok, detail) => { console.log((ok ? 'PASS ' : 'FAIL ') + name + (!ok && detail !== undefined ? '  [' + JSON.stringify(detail) + ']' : '')); if (!ok) fails.push(name); };
const wait = (ms) => new Promise((r) => setTimeout(r, ms));

const html = fs.readFileSync(file, 'utf8');
const downloads = [];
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
        method: req.type, body: req.data, headers: { Authorization: auth, 'Content-Type': req.contentType || 'application/json' },
      }).then((r) => (r.ok ? (req.dataType === 'json' ? r.json() : req.dataType === 'text' ? r.text() : r) : Promise.reject(r))),
    };
    const RealBlob = window.Blob;
    window.Blob = function (parts, opts) { const b = new RealBlob(parts, opts); b.__text = parts.join(''); return b; };
    window.URL.createObjectURL = (blob) => { downloads.push({ text: blob.__text, type: blob.type }); return 'blob:test'; };
    window.URL.revokeObjectURL = () => {};
    window.HTMLAnchorElement.prototype.click = function () { downloads[downloads.length - 1].name = this.download; };
    window.HTMLElement.prototype.scrollIntoView = function () {};
  },
});
const w = dom.window; const d = w.document;
const $ = (s) => d.querySelector(s);
const visible = (s) => !$(s).classList.contains('irHidden');
const rows = () => [...d.querySelectorAll('#irStations > .irRow')];
const rowText = () => rows().map((r) => r.textContent.replace(/\s+/g, ' ').trim());
const preview = () => $('#irPreviewBody').textContent.replace(/\s+/g, ' ');
const server = async () => (await (await fetch(base + '/InternetRadio/Stations', { headers: { Authorization: auth } })).json());
const chooseFile = async (name, text) => {
  const f = new w.File([text], name, { type: 'text/plain' });
  Object.defineProperty($('#irFile'), 'files', { value: [f], configurable: true });
  $('#irFile').dispatchEvent(new w.Event('change'));
  await wait(1200);
};

(async () => {
  const start = await server();
  if (start.Stations.length) { console.error('Empty the station list first.'); process.exit(2); }
  $('#InternetRadioConfigPage').dispatchEvent(new w.Event('pageshow'));
  await wait(1200);
  check('empty list offers the starter stations', visible('#irEmpty') && /26 stations in 7 folders, such as FIP/.test($('#irEmptyStarterInfo').textContent), $('#irEmptyStarterInfo').textContent);

  // Preview, then cancel
  $('#irEmptyStarter').click(); await wait(1500);
  check('starter preview shows', visible('#irPreview') && /Starter stations · Station file/.test(preview()) && /adds 26 stations/.test(preview()) && /New folders: Eclectic & Indie/.test(preview()), preview());
  check('load button names the count', $('#irImportApply').textContent.trim() === 'Add 26 stations', $('#irImportApply').textContent.trim());
  check('preview lists the stations', [...d.querySelectorAll('#irPreviewBody details li')].some((li) => li.textContent === 'FIP (Eclectic & Indie)'));
  $('#irImportCancel').click();
  check('cancel closes the preview and saves nothing', !visible('#irPreview') && /Nothing was loaded/.test($('#irImportMessage').textContent) && (await server()).Revision === start.Revision);

  // Load the starter stations
  $('#irEmptyStarter').click(); await wait(1500);
  $('#irImportApply').click(); await wait(1500);
  let now = await server();
  check('starter stations load', now.Stations.length === 26 && now.Groups.length === 7, now.Stations.length);
  check('loaded message', /Loaded: added 26 stations/.test($('#irImportMessage').textContent), $('#irImportMessage').textContent);
  check('list shows them and the empty line goes', rows().length === 26 && !visible('#irEmpty'), rows().length);
  check('rows say Checking or what the check found', rowText().every((t) => /Checking the stream|Stream check|Stream checked/.test(t)), rowText().slice(0, 3));

  // An M3U from the computer, with a station already in the list
  const m3u = `#EXTM3U\n#EXTINF:-1 group-title="Local",Local test\n${mp3}/page-live\n#EXTINF:-1,FIP\nhttps://icecast.radiofrance.fr/fip-hifi.aac\n#EXTINF:-1,Bad\nftp://example.com/x.mp3\n`;
  await chooseFile('mine.m3u', m3u);
  const pv = preview();
  check('m3u preview', /mine\.m3u · M3U playlist/.test(pv) && /adds 1 station\b/.test(pv) && /New folders: Local/.test(pv)
    && /1 station is already in your list/.test(pv) && /1 entry can't be loaded/.test(pv), pv);
  const lis = [...d.querySelectorAll('#irPreviewBody details li')].map((li) => li.textContent);
  check('skipped entry names its line and reason', lis.some((t) => /^Line 7: Bad\. The stream address isn't/.test(t)), lis);
  $('#irImportApply').click(); await wait(1500);
  now = await server();
  check('m3u loads', now.Stations.length === 27 && now.Groups.some((g) => g.Name === 'Local'));
  await wait(4000);
  check('Checking line updates after the check', rowText().some((t) => /Local test/.test(t) && /Stream checked: MP3/.test(t)), rowText().filter((t) => /Local test/.test(t)));

  // Replace asks first and names how many it removes
  $('#irModeReplace').checked = true; $('#irModeReplace').dispatchEvent(new w.Event('change'));
  await chooseFile('one.m3u', `#EXTM3U\n#EXTINF:-1,Only one\n${mp3}/only-one\n`);
  check('replace preview', /removes 27 stations/.test(preview()) && $('#irImportApply').textContent.trim() === 'Replace my stations', preview());
  w.__setConfirm(false); $('#irImportApply').click(); await wait(800);
  check('replace asks, naming the count', /removes 27 stations/.test(w.__lastConfirm || ''), w.__lastConfirm);
  check('saying no keeps the list', (await server()).Stations.length === 27);
  // Switching back to Add updates the preview
  $('#irModeAdd').checked = true; $('#irModeAdd').dispatchEvent(new w.Event('change')); await wait(1200);
  check('switching to Add redoes the preview', /adds 1 station\b/.test(preview()) && !/removes/.test(preview()), preview());
  $('#irImportCancel').click();

  // Exports and the starter download
  $('#irExportStations').click(); await wait(1000);
  let dl = downloads[downloads.length - 1];
  check('export station file', dl && dl.name === 'internet-radio-stations.json' && JSON.parse(dl.text).stations.length === 27, dl && dl.name);
  $('#irExportM3u').click(); await wait(1000);
  dl = downloads[downloads.length - 1];
  check('export M3U', dl && dl.name === 'internet-radio-stations.m3u' && dl.text.startsWith('#EXTM3U') && (dl.text.match(/#EXTINF/g) || []).length === 27, dl && dl.name);
  $('#irDownloadStarter').click(); await wait(1000);
  dl = downloads[downloads.length - 1];
  check('download starter file', dl && dl.name === 'starter-stations.json' && JSON.parse(dl.text).name === 'Starter stations', dl && dl.name);

  // A file that isn't a list
  await chooseFile('notes.txt', 'hello there\n');
  check('file that is not a list says so', !visible('#irPreview') && /isn't an Internet Radio station file/.test($('#irImportMessage').textContent), $('#irImportMessage').textContent);

  // Clean up
  now = await server();
  await fetch(base + '/InternetRadio/Stations', { method: 'PUT', headers: { Authorization: auth, 'Content-Type': 'application/json' }, body: JSON.stringify({ Revision: now.Revision, Stations: [], Groups: [], ShowAllStationsFolder: true }) });
  console.log(fails.length ? `${fails.length} failed: ${fails.join(', ')}` : 'All passed');
  process.exit(fails.length ? 1 : 0);
})().catch((e) => { console.error(e); process.exit(2); });
