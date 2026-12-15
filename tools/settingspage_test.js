// Runs the Internet Radio settings page script in jsdom against the live test server.
// Usage: NODE_PATH=<dir with jsdom> node tools/settingspage_test.js Jellyfin.Plugin.InternetRadio/Configuration/configPage.html <base-url> <token> <mp3-stream-url>
// Needs at least one station in the list already (the move check moves the new one up).
const fs = require('fs');
const { JSDOM } = require('jsdom');
const [, , file, base, token, mp3] = process.argv;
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
  $('#InternetRadioConfigPage').dispatchEvent(new w.Event('pageshow'));
  await wait(800);
  check('list shows the stations', rows().length === start.Stations.length, rowText());
  if (start.Stations.some((s) => s.PlayThroughServer && /kexp/.test(s.StreamUrl))) {
    check('row shows format, host and through-server', rowText().some((t) => /aac · kexp\.streamguys1\.com · Through server/i.test(t)), rowText());
  }

  // Add with a bad address: the error shows under the field and nothing is saved
  $('#irAdd').click();
  check('add opens an empty form', visible('#irForm') && $('#irName').value === '' && $('#irEnabled').checked);
  fill('#irName', 'Page test station');
  fill('#irStreamUrl', 'ftp://example.com/radio');
  submit(); await wait(800);
  const err = $('.irFieldError[data-for="StreamUrl"]').textContent;
  check('bad address error shows under the field', err.length > 0 && visible('#irForm'), err);
  check('nothing saved after an error', (await server()).Revision === start.Revision);

  // Format hint follows the address
  fill('#irStreamUrl', base.replace(/\/\/[^/]+/, '//127.0.0.1:8101') + '/live');
  const hintNone = $('#irFormatHint').textContent;
  fill('#irStreamUrl', mp3);
  const hintMp3 = $('#irFormatHint').textContent;
  check('format hint says when it can guess', /mp3/i.test(hintMp3) && hintMp3 !== hintNone, [hintNone, hintMp3]);

  fill('#irGenres', 'Jazz, Test , ');
  fill('#irDescription', '<b>not bold</b>');
  submit(); await wait(800);
  let now = await server();
  const added = now.Stations[now.Stations.length - 1];
  check('add saves the station', added && added.Name === 'Page test station' && now.Revision === start.Revision + 1, added);
  check('genres split on commas', JSON.stringify(added.Genres) === '["Jazz","Test"]', added.Genres);
  check('form closes and list shows the new row', visible('#irListView') && rowText().some((t) => t.includes('Page test station')));
  const newRow = rowText().find((t) => t.includes('Page test station')) || '';
  check('row shows what the stream check found', /Stream checked: MP3, 44\.1 kHz, 128 kbps, stereo/.test(newRow), newRow);
  if (start.Stations.some((s) => s.StreamCheck && s.StreamCheck.Error)) {
    check('row says when a check failed', rowText().some((t) => /Stream check failed: .*checked again/.test(t)), rowText());
  }
  check('description is shown as text, not markup', !d.querySelector('#irStations b'));
  check('saved message', /saved/.test($('#irMessage').textContent), $('#irMessage').textContent);

  // Move the new station up one place
  const last = rows().length - 1;
  const up = rows()[last].querySelector('button[title="Move up"]');
  up.click(); await wait(800);
  now = await server();
  check('move up changes the order', now.Stations[last - 1].Name === 'Page test station', now.Stations.map((s) => s.Name));

  // Edit: hide it and turn on play through server
  rows()[last - 1].querySelector('button[title="Edit"]').click();
  check('edit fills the form', $('#irName').value === 'Page test station' && $('#irGenres').value.includes('Jazz'));
  $('#irEnabled').checked = false; $('#irPlayThroughServer').checked = true;
  submit(); await wait(800);
  now = await server();
  const edited = now.Stations.find((s) => s.Name === 'Page test station');
  check('edit saves hidden and through server', edited && !edited.Enabled && edited.PlayThroughServer && edited.Id === added.Id, edited);
  check('row says hidden', rowText().some((t) => t.includes('Page test station') && /Hidden/.test(t)), rowText());

  // A page left open goes stale: another save happened elsewhere
  const other = await server();
  await fetch(base + '/InternetRadio/Stations', { method: 'PUT', headers: { Authorization: auth, 'Content-Type': 'application/json' }, body: JSON.stringify(other) });
  rows()[0].querySelector('button[title="Move down"]').click(); await wait(800);
  check('stale page says to reload', /Reload the page/.test($('#irMessage').textContent + $('#irFormError').textContent), $('#irMessage').textContent);
  $('#InternetRadioConfigPage').dispatchEvent(new w.Event('pageshow')); await wait(800);

  // Remove: cancel first, then confirm
  const idx = rows().findIndex((r) => r.textContent.includes('Page test station'));
  rows()[idx].querySelector('button[title="Edit"]').click();
  w.__setConfirm(false); $('#irRemove').click(); await wait(500);
  check('cancelled remove keeps it', (await server()).Stations.some((s) => s.Name === 'Page test station'));
  w.__setConfirm(true); $('#irRemove').click(); await wait(800);
  now = await server();
  check('remove takes it off', !now.Stations.some((s) => s.Name === 'Page test station') && now.Stations.length === start.Stations.length);
  check('removed message', /removed/.test($('#irMessage').textContent), $('#irMessage').textContent);
  check('order of the rest unchanged', JSON.stringify(now.Stations.map((s) => s.Id)) === JSON.stringify(start.Stations.map((s) => s.Id)));

  // Groups (stage 2)
  const gRows = () => [...d.querySelectorAll('#irGroupList > .irRow')];
  const gText = () => gRows().map((r) => r.textContent.replace(/\s+/g, ' ').trim());
  const addGroup = async (name) => { fill('#irGroupName', name); $('#irGroups').dispatchEvent(new w.Event('submit', { cancelable: true, bubbles: true })); await wait(800); };
  const groupCount = start.Groups.length;
  check('no groups: filter hidden', start.Groups.length > 0 || $('#irFilter').closest('.selectContainer').classList.contains('irHidden'));
  let rev = (await server()).Revision;
  await addGroup('');
  check('empty group name asks for one', /Enter a folder name/.test($('#irGroupMessage').textContent) && (await server()).Revision === rev, $('#irGroupMessage').textContent);
  await addGroup('Page G1');
  now = await server();
  const g1 = now.Groups.find((g) => g.Name === 'Page G1');
  check('add a group', g1 && /^[0-9a-f-]{36}$/.test(g1.Id) && now.Groups.length === groupCount + 1, now.Groups);
  check('group row says it has no folder yet', gText().some((t) => t.includes('Page G1') && /No stations yet/.test(t)), gText());
  check('filter shows once there are groups', !$('#irFilter').closest('.selectContainer').classList.contains('irHidden'));
  rev = now.Revision;
  await addGroup('page g1');
  check('a second group with the same name is refused', (await server()).Revision === rev && /already a folder/i.test($('#irGroupMessage').textContent), $('#irGroupMessage').textContent);
  fill('#irGroupName', '');
  await addGroup('Page G2');
  now = await server();
  const g2 = now.Groups.find((g) => g.Name === 'Page G2');
  check('add a second group', !!g2, now.Groups);

  // Filter to Page G1, which has no stations yet
  $('#irFilter').value = g1.Id; $('#irFilter').dispatchEvent(new w.Event('change'));
  check('empty group filter says so', /No stations in this folder yet/.test($('#irStations').textContent), $('#irStations').textContent);

  // A station added while the filter is on starts in that group
  $('#irAdd').click();
  check('new station starts in the filtered group', $('#irGroup').value === g1.Id, $('#irGroup').value);
  fill('#irName', 'Page group station');
  fill('#irStreamUrl', mp3);
  submit(); await wait(800);
  now = await server();
  const gs = now.Stations.find((s) => s.Name === 'Page group station');
  check('station saved in the group', gs && gs.GroupId === g1.Id, gs);
  check('filtered list shows only that group', rows().length === 1 && rowText()[0].includes('Page group station'), rowText());
  check('row starts with the group name', rows()[0].querySelectorAll('.irRowInfo')[0].textContent.startsWith('Page G1 · MP3'), rowText()[0]);
  check('group row counts its station', gText().some((t) => t.includes('Page G1') && /1 station/.test(t)), gText());

  // Move a group up
  const g2Row = gRows().findIndex((r) => r.textContent.includes('Page G2'));
  gRows()[g2Row].querySelector('button[title="Move up"]').click(); await wait(800);
  now = await server();
  check('group moves up', now.Groups.findIndex((g) => g.Id === g2.Id) < now.Groups.findIndex((g) => g.Id === g1.Id), now.Groups.map((g) => g.Name));

  // Rename Page G1
  gRows().find((r) => r.textContent.includes('Page G1')).querySelector('button[title="Rename"]').click();
  check('rename fills the name', $('#irGroupName').value === 'Page G1' && !$('#irGroupCancel').classList.contains('irHidden'));
  await addGroup('Page G1 renamed');
  now = await server();
  check('rename keeps the group ID', now.Groups.some((g) => g.Id === g1.Id && g.Name === 'Page G1 renamed'), now.Groups);
  check('rename form resets', $('#irGroupName').value === '' && $('#irGroupCancel').classList.contains('irHidden'));

  // The All stations folder setting
  $('#irShowAll').checked = false; $('#irShowAll').dispatchEvent(new w.Event('change')); await wait(800);
  check('hide All stations saves', (await server()).ShowAllStationsFolder === false && /hidden/.test($('#irGroupMessage').textContent), $('#irGroupMessage').textContent);
  $('#irShowAll').checked = true; $('#irShowAll').dispatchEvent(new w.Event('change')); await wait(800);
  check('show All stations saves', (await server()).ShowAllStationsFolder === true);

  // Edit the station into no group: it leaves the filtered list
  rows()[0].querySelector('button[title="Edit"]').click();
  check('edit shows the station group', $('#irGroup').value === g1.Id);
  $('#irGroup').value = ''; submit(); await wait(800);
  now = await server();
  check('station moved to no group', now.Stations.find((s) => s.Name === 'Page group station').GroupId === '');
  check('it leaves the filtered list', d.querySelectorAll('#irStations .irRow').length === 0 && /No stations in this folder yet/.test($('#irStations').textContent), rowText());
  $('#irFilter').value = ''; $('#irFilter').dispatchEvent(new w.Event('change'));

  // Remove Page G1 renamed after putting the station back in it; the station stays
  const gsIndex = rows().findIndex((r) => r.textContent.includes('Page group station'));
  rows()[gsIndex].querySelector('button[title="Edit"]').click();
  $('#irGroup').value = g1.Id; submit(); await wait(800);
  gRows().find((r) => r.textContent.includes('Page G1 renamed')).querySelector('button[title="Remove"]').click(); await wait(800);
  check('remove asks and says the station stays', /station stays in the list with no folder/.test(w.__lastConfirm), w.__lastConfirm);
  now = await server();
  check('group removed, station kept with no group', !now.Groups.some((g) => g.Id === g1.Id) && now.Stations.find((s) => s.Name === 'Page group station').GroupId === '', now.Groups);

  // Clean up
  gRows().find((r) => r.textContent.includes('Page G2')).querySelector('button[title="Remove"]').click(); await wait(800);
  const ci = rows().findIndex((r) => r.textContent.includes('Page group station'));
  rows()[ci].querySelector('button[title="Edit"]').click();
  $('#irRemove').click(); await wait(800);
  now = await server();
  check('groups and station cleaned up', now.Groups.length === groupCount && !now.Stations.some((s) => s.Name === 'Page group station'), now.Groups);

  console.log(fails.length ? `${fails.length} failed: ${fails.join(', ')}` : 'All passed');
  process.exit(fails.length ? 1 : 0);
})().catch((e) => { console.error(e); process.exit(2); });
