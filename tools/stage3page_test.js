// Stage 3 (0.8.0.0 to 0.8.3.0) parts of the settings page, run in jsdom against the live test server: the Test
// button, the HLS format, playlist and HLS check lines, Check all stations now and Hide unavailable.
// Usage: NODE_PATH=<dir with jsdom> node tools/stage3page_test.js Jellyfin.Plugin.InternetRadio/Configuration/configPage.html <base-url> <token> <hlssrv-url>
// Run on an empty list; it leaves the list empty.
const fs = require('fs');
const { JSDOM } = require('jsdom');
const [, , file, base, token, hls] = process.argv;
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
const rows = () => [...d.querySelectorAll('#irStations > *')];
const rowText = () => rows().map((r) => r.textContent.replace(/\s+/g, ' ').trim());
const visible = (s) => !$(s).classList.contains('irHidden');
const fill = (s, v) => { $(s).value = v; $(s).dispatchEvent(new w.Event('input', { bubbles: true })); };
const submit = () => $('#irForm').dispatchEvent(new w.Event('submit', { cancelable: true, bubbles: true }));
const server = async () => (await (await fetch(base + '/InternetRadio/Stations', { headers: { Authorization: auth } })).json());

(async () => {
  const start = await server();
  check('list starts empty', start.Stations.length === 0, start.Stations.length);
  $('#InternetRadioConfigPage').dispatchEvent(new w.Event('pageshow'));
  await wait(800);
  check('Hide unavailable shows as on', $('#irHideUnavailable').checked === true);
  check('stream address help mentions playlists and HLS', /\.pls/.test(d.body.textContent) && /HLS address \(\.m3u8\)/.test(d.body.textContent));

  $('#irAdd').click();
  check('Test result empty on a new form', $('#irTestResult').textContent === '');
  $('#irTest').click(); await wait(300);
  check('Test with no address asks for one', /Type a stream address/.test($('#irTestResult').textContent), $('#irTestResult').textContent);

  fill('#irStreamUrl', hls + '/hls/master.m3u8');
  check('.m3u8 guessed as HLS, converted by the server', /Guessed from the address: HLS\./.test($('#irFormatHint').textContent)
    && /converts HLS for every player/.test($('#irFormatHint').textContent), $('#irFormatHint').textContent);
  const box = $('#irPlayThroughServer');
  check('HLS address: Play through server ticked and greyed out, with the reason', box.checked && box.disabled && visible('#irPlayThroughHls')
    && /always plays through the server/.test($('#irPlayThroughHls').textContent), [box.checked, box.disabled]);
  $('#irTest').click();
  check('Test shows it is testing', /Testing the stream/.test($('#irTestResult').textContent) && $('#irTest').disabled);
  await wait(4000);
  const t1 = $('#irTestResult').textContent;
  check('Test of HLS: format, rates and best variant', /^Test worked: HLS \(AAC\), 44\.1 kHz, 140 kbps, stereo\. The server converts it for every player\. It would play the best variant, from 127\.0\.0\.1/.test(t1) && !$('#irTest').disabled, t1);
  check('Test saves nothing', (await server()).Revision === start.Revision);

  fill('#irStreamUrl', hls + '/pl/station.pls');
  check('changing the address clears the result', $('#irTestResult').textContent === '');
  check('leaving HLS gives the box back as it was (off)', !box.checked && !box.disabled && !visible('#irPlayThroughHls'), [box.checked, box.disabled]);
  box.checked = true;
  $('#irFormat').value = 'hls'; $('#irFormat').dispatchEvent(new w.Event('change'));
  check('HLS picked by hand locks the box on', box.checked && box.disabled);
  $('#irFormat').value = ''; $('#irFormat').dispatchEvent(new w.Event('change'));
  check('back from HLS keeps the box ticked by hand', box.checked && !box.disabled);
  box.checked = false;
  $('#irTest').click(); await wait(4000);
  const t2 = $('#irTestResult').textContent;
  check('Test of a PLS: the stream it lists', /^Test worked: MP3, 44\.1 kHz, 128 kbps, stereo\. It would play the stream the playlist lists, from 127\.0\.0\.1/.test(t2), t2);

  fill('#irStreamUrl', hls + '/hls/flac/live.m3u8');
  $('#irTest').click(); await wait(4000);
  const tf = $('#irTestResult').textContent;
  check('Test of FLAC HLS works and names FLAC (0.8.3.0)', /^Test worked: HLS \(FLAC\)\. The server converts it for every player\./.test(tf), tf);

  fill('#irStreamUrl', hls + '/hls/drm.m3u8');
  $('#irTest').click(); await wait(4000);
  check('Test of DRM HLS fails with the reason', /^Test failed: This HLS stream is DRM-protected/.test($('#irTestResult').textContent), $('#irTestResult').textContent);

  fill('#irName', 'Page DRM');
  submit(); await wait(4000);
  check('saving DRM HLS shows the reason under the address', /DRM-protected/.test($('.irFieldError[data-for="StreamUrl"]').textContent) && visible('#irForm'),
    $('.irFieldError[data-for="StreamUrl"]').textContent);

  $('#irFormat').value = 'hls'; $('#irFormat').dispatchEvent(new w.Event('change'));
  check('HLS picked by hand explains the conversion', /converts HLS for every player/.test($('#irFormatHint').textContent), $('#irFormatHint').textContent);
  $('#irFormat').value = ''; $('#irFormat').dispatchEvent(new w.Event('change'));

  fill('#irName', 'Page HLS');
  fill('#irStreamUrl', hls + '/hls/master.m3u8');
  submit(); await wait(5000);
  let now = await server();
  check('HLS station saved, through server', now.Stations.length === 1 && now.Stations[0].CheckedFormat === 'hls' && now.Stations[0].PlayThroughServer === true, now.Stations);
  const row = rowText().find((t) => t.includes('Page HLS')) || '';
  check('row: HLS, checked, converted, best variant', /HLS · 127\.0\.0\.1:\d+ · Through server/.test(row) && /Stream checked: HLS \(AAC\), 44\.1 kHz, 140 kbps, stereo\. The server converts it for every player\. Plays the best variant, from 127\.0\.0\.1/.test(row), row);

  $('#irAdd').click();
  fill('#irName', 'Page PLS');
  fill('#irStreamUrl', hls + '/pl/station.pls');
  submit(); await wait(5000);
  const pls = rowText().find((t) => t.includes('Page PLS')) || '';
  check('row: playlist station plays the stream it lists', /Stream checked: MP3, 44\.1 kHz, 128 kbps, stereo\. Plays the stream the playlist lists, from 127\.0\.0\.1/.test(pls), pls);

  // A station that can't be reached, then three daily checks.
  $('#irAdd').click();
  fill('#irName', 'Page Gone');
  fill('#irStreamUrl', 'http://127.0.0.1:9/gone.mp3');
  submit(); await wait(5000);
  for (let i = 1; i <= 3; i++) {
    $('#irRefresh').click(); await wait(500);
    check(`Check all stations now, run ${i}: says it is checking`, /Checking every station now/.test($('#irRefreshMessage').textContent) && $('#irRefresh').disabled, $('#irRefreshMessage').textContent);
    for (let j = 0; j < 40 && !/Check done/.test($('#irRefreshMessage').textContent); j++) await wait(1000);
    check(`run ${i}: says how many worked`, /^Check done: 2 of 3 stations worked\./.test($('#irRefreshMessage').textContent) && !$('#irRefresh').disabled, $('#irRefreshMessage').textContent);
  }
  check('three failures say unavailable', /1 station is unavailable/.test($('#irRefreshMessage').textContent), $('#irRefreshMessage').textContent);
  const gone = rowText().find((t) => t.includes('Page Gone')) || '';
  check('row flagged Unavailable with the reason', / · Unavailable/.test(gone) && /Unavailable: the last 3 daily checks failed \(.+\)\. It is left out of the channel until a check works again\./.test(gone), gone);

  $('#irHideUnavailable').checked = false; $('#irHideUnavailable').dispatchEvent(new w.Event('change')); await wait(1000);
  now = await server();
  check('Hide unavailable off saves', now.HideUnavailableStations === false && /stay in the channel/.test($('#irRefreshMessage').textContent), $('#irRefreshMessage').textContent);
  const gone2 = rowText().find((t) => t.includes('Page Gone')) || '';
  check('row says it stays in the channel', /stays in the channel, because Hide unavailable stations is off/.test(gone2), gone2);
  $('#irHideUnavailable').checked = true; $('#irHideUnavailable').dispatchEvent(new w.Event('change')); await wait(1000);
  check('Hide unavailable on again', (await server()).HideUnavailableStations === true);

  // Clean up
  now = await server();
  await fetch(base + '/InternetRadio/Stations', { method: 'PUT', headers: { Authorization: auth, 'Content-Type': 'application/json' },
    body: JSON.stringify({ Revision: now.Revision, Stations: [], Groups: now.Groups }) });
  check('list emptied again', (await server()).Stations.length === 0);

  console.log(fails.length ? `${fails.length} failed: ${fails.join(', ')}` : 'All passed');
  process.exit(fails.length ? 1 : 0);
})().catch((e) => { console.error(e); process.exit(2); });
