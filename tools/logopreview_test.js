// 0.8.2.0: the picture beside the logo address in the station form, run in jsdom against the live
// test server. jsdom doesn't load pictures, so a stand-in Image fetches the address and reports a
// PNG's size from its header, or an error.
// Usage: NODE_PATH=<dir with jsdom> node tools/logopreview_test.js Jellyfin.Plugin.InternetRadio/Configuration/configPage.html <base-url> <token> <good-png-url> <bad-url>
const fs = require('fs');
const { JSDOM } = require('jsdom');
const [, , file, base, token, good, bad] = process.argv;
const auth = `MediaBrowser Client="t", Device="t", DeviceId="t1", Version="1", Token="${token}"`;
const fails = [];
const check = (name, ok, detail) => { console.log((ok ? 'PASS ' : 'FAIL ') + name + (!ok && detail !== undefined ? '  [' + JSON.stringify(detail) + ']' : '')); if (!ok) fails.push(name); };
const wait = (ms) => new Promise((r) => setTimeout(r, ms));

(async () => {
  // The plugin's picture, read straight from the endpoint.
  const pic = await fetch(base + '/InternetRadio/Images/Station', { headers: { Authorization: auth } });
  const picBytes = Buffer.from(await pic.arrayBuffer());
  check('radio picture endpoint answers with a PNG', pic.ok && pic.headers.get('content-type') === 'image/png' && picBytes.subarray(1, 4).toString() === 'PNG', pic.status);
  const anon = await fetch(base + '/InternetRadio/Images/Station');
  check('radio picture endpoint needs an administrator', anon.status === 401 || anon.status === 403, anon.status);

  const html = fs.readFileSync(file, 'utf8');
  const loads = [];
  const dom = new JSDOM(`<!DOCTYPE html><html><body>${html}</body></html>`, {
    runScripts: 'dangerously', pretendToBeVisual: true,
    beforeParse(window) {
      window.fetch = fetch; window.Response = Response;
      window.URL.createObjectURL = () => 'blob:radio-picture';
      window.Image = class {
        set src(url) {
          loads.push(url);
          fetch(url).then(async (r) => {
            const b = Buffer.from(await r.arrayBuffer());
            if (!r.ok || b.subarray(1, 4).toString() !== 'PNG') throw new Error('not a picture');
            this.naturalWidth = b.readUInt32BE(16); this.naturalHeight = b.readUInt32BE(20);
            this.onload && this.onload();
          }).catch(() => this.onerror && this.onerror());
        }
      };
      window.Dashboard = { showLoadingMsg() {}, hideLoadingMsg() {}, alert() {}, confirm(m, t, cb) { cb(true); } };
      window.ApiClient = {
        getUrl: (name) => base + '/' + name,
        getJSON: (url) => fetch(url, { headers: { Authorization: auth } }).then((r) => (r.ok ? r.json() : Promise.reject(r))),
        ajax: (req) => fetch(req.url, { method: req.type, body: req.data, headers: { Authorization: auth, 'Content-Type': req.contentType } })
          .then((r) => (r.ok ? (req.dataType === 'json' ? r.json() : r) : Promise.reject(r))),
      };
    },
  });
  const w = dom.window; const d = w.document; const $ = (s) => d.querySelector(s);
  const img = () => $('#irLogoPreviewImg'); const text = () => $('#irLogoPreviewText').textContent;
  const fill = (v) => { $('#irLogoUrl').value = v; $('#irLogoUrl').dispatchEvent(new w.Event('input', { bubbles: true })); };
  $('#InternetRadioConfigPage').dispatchEvent(new w.Event('pageshow'));
  await wait(800);

  $('#irAdd').click(); await wait(500);
  check('new station: shows the radio picture', img().getAttribute('src') === 'blob:radio-picture' && /plugin's radio picture/.test(text()), [img().getAttribute('src'), text()]);
  check('preview sits under the logo address', $('#irLogoUrl').closest('.inputContainer').contains($('#irLogoPreview')));

  fill(good);
  check('waits for typing to stop', img().getAttribute('src') === 'blob:radio-picture', img().getAttribute('src'));
  await wait(1200);
  check('typed logo shows with its size', img().getAttribute('src') === good && /The station's logo\. \d+ × \d+ pixels\./.test(text()) && !img().classList.contains('irFaded'), [img().getAttribute('src'), text()]);

  fill(bad); await wait(1200);
  check('a logo that doesn\'t load says so, radio picture faded', img().getAttribute('src') === 'blob:radio-picture' && img().classList.contains('irFaded') && /didn't load as a picture/.test(text()), [img().getAttribute('src'), text()]);

  fill('ftp://example.com/logo.png'); await wait(800);
  check('an address that isn\'t http or https loads nothing', !img().hasAttribute('src') && /http:\/\/ or https:\/\//.test(text()) && !loads.includes('ftp://example.com/logo.png'), text());

  fill(''); await wait(800);
  check('cleared: back to the radio picture, not faded', img().getAttribute('src') === 'blob:radio-picture' && !img().classList.contains('irFaded'), text());

  // Typing fast: only the last address is loaded.
  const before = loads.length;
  fill(good + '?a'); fill(good + '?ab'); fill(good); await wait(1200);
  check('only the last typed address loads', loads.length === before + 1 && loads[loads.length - 1] === good, loads.slice(before));

  // Editing a saved station shows its logo straight away.
  $('#irName').value = 'Logo test'; $('#irStreamUrl').value = 'http://127.0.0.1:8101/stream.mp3';
  $('#irForm').dispatchEvent(new w.Event('submit', { cancelable: true, bubbles: true }));
  await wait(6000);
  const editBtn = [...d.querySelectorAll('#irStations button')].find((b) => /Edit/i.test(b.textContent + (b.title || '') + (b.getAttribute('aria-label') || '')));
  check('station saved and listed', !!editBtn);
  if (editBtn) {
    fill(''); editBtn.click(); await wait(800);
    check('editing a station with a logo shows that logo', img().getAttribute('src') === good && /The station's logo/.test(text()), [img().getAttribute('src'), text()]);
  }

  // Leave the list empty.
  const list = await (await fetch(base + '/InternetRadio/Stations', { headers: { Authorization: auth } })).json();
  list.Stations = [];
  await fetch(base + '/InternetRadio/Stations', { method: 'PUT', headers: { Authorization: auth, 'Content-Type': 'application/json' }, body: JSON.stringify(list) });

  console.log(fails.length ? `\n${fails.length} failed: ${fails.join(', ')}` : '\nAll passed');
  process.exit(fails.length ? 1 : 0);
})();
