// Runs the settings page's Find a station search (D18) in jsdom against the live test server,
// which must use tools/fakecatalogue.py as its catalogue (INTERNETRADIO_CATALOGUE_URL).
// Usage: NODE_PATH=<dir with jsdom> node tools/searchpage_test.js Jellyfin.Plugin.InternetRadio/Configuration/configPage.html <base-url> <token>
// Leaves the station list as it found it.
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
    window.Dashboard = { showLoadingMsg() {}, hideLoadingMsg() {}, alert(m) { console.log('alert', m); }, confirm(m, t, cb) { cb(true); } };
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
const results = () => [...d.querySelectorAll('#irResults > *')];
const resultText = () => results().map((r) => r.textContent.replace(/\s+/g, ' ').trim());
const result = (name) => results().find((r) => r.querySelector('.irRowName').textContent === name);
const rows = () => [...d.querySelectorAll('#irStations > *')];
const visible = (s) => !$(s).classList.contains('irHidden');
const fill = (s, v) => { $(s).value = v; $(s).dispatchEvent(new w.Event('input', { bubbles: true })); };
const doSearch = () => $('#irSearch').dispatchEvent(new w.Event('submit', { cancelable: true, bubbles: true }));
const submit = () => $('#irForm').dispatchEvent(new w.Event('submit', { cancelable: true, bubbles: true }));
const server = async () => (await (await fetch(base + '/InternetRadio/Stations', { headers: { Authorization: auth } })).json());

(async () => {
  const start = await server();
  $('#InternetRadioConfigPage').dispatchEvent(new w.Event('pageshow'));
  await wait(1000);

  const countries = [...$('#irSearchCountry').options].map((o) => o.value + ':' + o.textContent);
  check('country list loads, any country first', JSON.stringify(countries) === JSON.stringify([':Any country', 'FR:France', 'US:United States Of America']), countries);

  doSearch(); await wait(300);
  check('empty search asks for a word', /name or a tag/.test($('#irSearchMessage').textContent) && results().length === 0, $('#irSearchMessage').textContent);

  fill('#irSearchTag', 'jazz');
  doSearch(); await wait(1500);
  check('tag search lists stations', results().length === 3 && /3 stations found/.test($('#irSearchMessage').textContent), resultText());
  const fm = result('Test Jazz FM');
  check('row shows country, codec, bitrate and tags', fm && /United States Of America · MP3 128 kbps · jazz, smooth jazz, soul, blues, funk/.test(fm.textContent), fm && fm.textContent);
  const logo = fm && fm.querySelector('img.irLogo');
  check('row shows the logo', logo && /\/logo\/1111/.test(logo.src) && logo.referrerPolicy === 'no-referrer', logo && logo.outerHTML);
  check('failed catalogue check marked', /last check of this stream failed/.test(result('Test Broken Jazz').textContent));
  const unsafe = results().find((r) => /Unsafe/.test(r.textContent));
  check('names shown as text, not markup', unsafe && !unsafe.querySelector('b') && !unsafe.querySelector('img'), unsafe && unsafe.innerHTML);
  check('clear button shows with results', visible('#irSearchClear'));

  fill('#irSearchTag', '');
  fill('#irSearchName', 'test');
  doSearch(); await wait(1500);
  const hls = result('Test HLS Radio'); const flac = result('Test FLAC Radio');
  // From 0.8.0.0 an AAC or MP3 HLS station can be added; the server converts it.
  check('HLS station marked, Add on', hls && /HLS stream: the server converts it/.test(hls.textContent) && !hls.querySelector('button').disabled, hls && hls.textContent);
  check('FLAC station marked, Add off', flac && /FLAC stream/.test(flac.textContent) && flac.querySelector('button').disabled, flac && flac.textContent);
  check('unknown codec says so', /Format not given/.test(result('Test Playlist Only').textContent));

  // Add a station whose address doesn't show its format: the catalogue's codec fills it in.
  result('Test Talk AAC+').querySelector('button').click();
  check('Add opens the form from Radio Browser', visible('#irForm') && !visible('#irListView') && $('#irFormTitle').textContent === 'Add station from Radio Browser' && visible('#irFormFrom'));
  check('form filled in', $('#irName').value === 'Test Talk AAC+' && /:8103\/live$/.test($('#irStreamUrl').value)
    && $('#irGenres').value === 'news, talk' && /\/logo\/3333/.test($('#irLogoUrl').value) && /example\.com\/3333/.test($('#irHomepageUrl').value), [$('#irName').value, $('#irStreamUrl').value, $('#irGenres').value]);
  check('format set from the codec when the address hides it', $('#irFormat').value === 'aac', $('#irFormat').value);
  check('no Remove button on a new station', !visible('#irRemove'));
  submit(); await wait(2000);
  let now = await server();
  const added = now.Stations[now.Stations.length - 1];
  check('saved with its Radio Browser ID', added && added.Source === 'RadioBrowser' && added.SourceRef === '33333333-3333-3333-3333-333333333333', added);
  check('stream checked on save', added && added.CheckedFormat === 'aac' && added.SampleRate === 48000, added);
  check('back on the list with results kept', visible('#irListView') && results().length === 8);
  check('says it was added, by the results', /Test Talk AAC\+ added/.test($('#irSearchMessage').textContent), $('#irSearchMessage').textContent);
  check('result now marked as in your list', /Already in your list/.test(result('Test Talk AAC+').textContent));
  check('list row says where it came from', rows().some((r) => /Test Talk AAC\+/.test(r.textContent) && /From Radio Browser/.test(r.textContent)));

  // An MP3 station whose address shows the format: the form leaves the format on "guess".
  result('Test Jazz FM').querySelector('button').click();
  check('format left to the guess when the address shows it', $('#irFormat').value === '' && /MP3/.test($('#irFormatHint').textContent), [$('#irFormat').value, $('#irFormatHint').textContent]);
  $('#irCancel').click();
  check('cancel goes back without saving', visible('#irListView') && (await server()).Revision === now.Revision);

  // A plain Add after a search starts empty and counts as typed in.
  $('#irAdd').click();
  check('plain Add starts empty', $('#irName').value === '' && $('#irFormTitle').textContent === 'Add station' && !visible('#irFormFrom'));
  $('#irCancel').click();

  // Editing the added station keeps where it came from.
  const idx = rows().findIndex((r) => /Test Talk AAC\+/.test(r.textContent));
  rows()[idx].querySelector('button[title="Edit"]').click();
  check('edit title is Edit station', $('#irFormTitle').textContent === 'Edit station' && !visible('#irFormFrom'));
  fill('#irName', 'Test Talk renamed');
  submit(); await wait(1500);
  now = await server();
  const edited = now.Stations.find((s) => s.Id === added.Id);
  check('edit keeps the Radio Browser ID', edited && edited.Name === 'Test Talk renamed' && edited.Source === 'RadioBrowser' && edited.SourceRef === added.SourceRef, edited);

  // Catalogue failure
  fill('#irSearchName', 'fail');
  doSearch(); await wait(1500);
  check('failure message shown', /couldn't be reached/.test($('#irSearchMessage').textContent), $('#irSearchMessage').textContent);

  $('#irSearchClear').click();
  check('clear empties the results', results().length === 0 && !visible('#irSearchClear'));

  // Put the list back
  const back = await fetch(base + '/InternetRadio/Stations', { method: 'PUT', headers: { Authorization: auth, 'Content-Type': 'application/json' }, body: JSON.stringify({ Revision: now.Revision, Stations: start.Stations }) });
  check('list put back', back.ok);

  console.log(fails.length ? `${fails.length} failed: ${fails.join(', ')}` : 'All passed');
  process.exit(fails.length ? 1 : 0);
})().catch((e) => { console.error(e); process.exit(2); });
