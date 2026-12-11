// Browser play (docs/browser-play-plan.md): this page is a Bluetooth bridge and a handful of buttons. It connects to
// the player's launch monitor with Web Bluetooth and passes bytes between it and the game, through the relay. It knows
// nothing of what the bytes mean: the game says what to subscribe to, read and write. A new monitor only needs an entry
// in MONITORS. The game also says whose turn it is, and takes the buttons only from the player who is up. And it sends
// video of its screen: WebRTC, straight from the game's PC, with only the handshake going through the relay.
'use strict';

const SQUARE = '86601001-6b7e-439a-bdd1-489a3213e9bb';
const MULTILINK = '6a4e2800-667b-11e3-949a-0800200c9a66', MEASUREMENT = '6a4e3400-667b-11e3-949a-0800200c9a66';
const MONITORS = {
  square: {
    // By name only: the Square doesn't advertise its service, and a filter on one makes Bluefy (iPhone) find nothing.
    // 'BlueZ': Apple devices list the Square as "BlueZ 5.54" (the name inside it) once they have connected to it.
    filters: [{ namePrefix: 'SquareGolf' }, { namePrefix: 'BlueZ' }],
    listAllOnBluefy: true,
    services: [SQUARE],
    advice: 'Close the Square app on this phone first: the monitor only talks to one app at a time. ' +
      'On an iPhone or iPad the monitor may be listed as "BlueZ 5.54".',
  },
  r10: {
    // A real R10 advertises no name, only Garmin's manufacturer data.
    filters: [{ manufacturerData: [{ companyIdentifier: 0x0087 }] }, { namePrefix: 'Approach' }],
    services: [MULTILINK, MEASUREMENT, 'battery_service', 'device_information'],
    advice: 'Close the Garmin Golf app (or turn its phone\'s Bluetooth off), and hold the R10\'s button until the ' +
            'light is solid blue (pairing mode) the first time. Accept the pairing prompt if one appears. If it ' +
            'worked before and now won\'t connect, remove the R10 from this device\'s Bluetooth settings and pair again.',
  },
};

const $ = id => document.getElementById(id);
const hex = bytes => Array.from(bytes, b => b.toString(16).padStart(2, '0')).join('');
const toB64 = bytes => btoa(String.fromCharCode(...bytes));
const fromB64 = text => Uint8Array.from(atob(text), c => c.charCodeAt(0));
// Browsers differ in how they name a characteristic (Bluefy: upper case, and "2A19" for the standard ones); the game
// always uses the full lower-case form.
const canon = uuid => { const u = String(uuid).toLowerCase(); return u.length <= 8 ? `${u.padStart(8, '0')}-0000-1000-8000-00805f9b34fb` : u; };

function log(text) {
  const el = $('log'), t = new Date().toISOString().slice(11, 23);
  el.textContent += `${t} ${text}\n`;
  if (el.textContent.length > 200000) el.textContent = el.textContent.slice(-150000);
  el.scrollTop = el.scrollHeight;
}

function status(text, kind) {
  $('status').textContent = text;
  $('status').className = kind || '';
}

// ---- the relay ---------------------------------------------------------------------------------

let ws = null, joined = false, retry = 1000, pingTimer = 0, retryTimer = 0;
let lastHeard = 0;     // when the relay was last heard from (it answers a ping every 5 s)

// A secret kept in this browser, made up the first time: `token` is what the relay knows it by (a rejoin with it is
// the same peer); `player` is what the game knows it by (the same browser is the same player, even after the relay
// or the game has restarted and forgotten everything else).
function kept(name) {
  let t = localStorage.getItem(`grimesgolf.${name}`);
  if (!t) {
    t = hex(crypto.getRandomValues(new Uint8Array(16)));
    localStorage.setItem(`grimesgolf.${name}`, t);
  }
  return t;
}
const token = () => kept('token');

// The lobby this browser was last in, and when: one that has gone is worth waiting for a while (the host's game or
// the relay restarting), where a code that was never any good is not.
const WAIT_FOR_HOST = 30 * 60 * 1000;
function wasIn(code) {
  try { const was = JSON.parse(localStorage.getItem('grimesgolf.lobby') || 'null'); return !!was && was.code === code && Date.now() - was.at < WAIT_FOR_HOST; }
  catch { return false; }
}

function send(message) {
  if (joined) ws.send(JSON.stringify({ t: 'send', data: JSON.stringify(message) }));
}

function hello() {
  send({ t: 'hello', name: $('name').value.trim() || 'Player', page: kept('player'), leftHanded: $('left').checked,
         monitor: $('monitor').value, conn: server && server.connected ? conn : 0 });
}

function openRelay() {
  const code = $('code').value.trim().toUpperCase();
  if (!code || ws) return;
  const url = new URLSearchParams(location.search).get('relay')
           || `${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}/ws`;
  clearTimeout(retryTimer);
  const mine = ws = new WebSocket(url);
  lastHeard = Date.now();
  ws.onopen = () => mine.send(JSON.stringify({ t: 'join', v: 1, code, token: token() }));
  ws.onmessage = e => {
    if (ws !== mine) return;
    lastHeard = Date.now();
    const m = JSON.parse(e.data);
    if (m.t === 'joined') {
      joined = true;
      retry = 1000;
      localStorage.setItem('grimesgolf.lobby', JSON.stringify({ code, at: Date.now() }));
      $('round').hidden = false;
      log(`In lobby ${m.code} as player ${m.peer}${m.host ? '' : ' (the host is away)'}`);
      hello();
      clearInterval(pingTimer);
      pingTimer = setInterval(() => ws && ws.readyState === 1 && ws.send('{"t":"ping"}'), 5000);
    } else if (m.t === 'msg') fromGame(JSON.parse(m.data));
    else if (m.t === 'host-left') { log('The host\'s PC dropped off; waiting for it'); showTurn(null, "Waiting for the host's game to come back…"); }
    else if (m.t === 'host-back') { log('The host is back'); hello(); }
    else if (m.t === 'error') {
      log(`Relay: ${m.message}`);
      // The lobby has gone, and this browser was in it: the host's game (or the relay) restarted. It comes back under the same code.
      if ((m.code === 'not-found' || m.code === 'lobby-closed') && wasIn(code)) { waitingForHost = true; retry = Math.max(retry, 5000); }
      else if (!joined || m.code === 'lobby-closed' || m.code === 'replaced') { status(m.message, 'bad'); retry = 0; }
    }
  };
  ws.onclose = () => {
    if (ws !== mine) return;
    const again = retry;
    ws = null; joined = false;
    clearInterval(pingTimer);
    showTurn(null, !again ? 'Not in a lobby.' : waitingForHost ? "Waiting for the host's game to come back…" : 'Connection lost. Reconnecting…');
    waitingForHost = false;
    if (!again) return;
    log(`Relay connection lost; trying again in ${again / 1000} s`);
    retryTimer = setTimeout(openRelay, again);
    retry = Math.min(again * 2, 15000);
  };
}
let waitingForHost = false;

// A connection that has gone quiet is a dead one (a phone that slept, or changed network, is often not told): drop it
// and connect again now. Called when the page comes back to the front, and every few seconds while it's there.
function checkRelay(now) {
  if (!$('code').value.trim() || !retry) return;
  if (ws && Date.now() - lastHeard < 12000) return;
  if (ws) {
    log('Nothing from the relay for a while: connecting again');
    const dead = ws;
    ws = null; joined = false;
    clearInterval(pingTimer);
    try { dead.close(); } catch { /* gone already */ }
    showTurn(null, 'Connection lost. Reconnecting…');
  } else if (!now) return;   // (waiting its turn to try again)
  retry = 1000;
  openRelay();
}
setInterval(() => checkRelay(false), 4000);
document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') checkRelay(true); });

// ---- Bluetooth ---------------------------------------------------------------------------------

let device = null, server = null, chars = new Map();
let conn = 0;          // the game's number for the connection that is open (or being opened)
let wanted = 0;        // the connection the game has asked for and not yet got
let queue = Promise.resolve();   // one GATT operation at a time: Web Bluetooth refuses a second while one is running
let wakeLock = null;
let hush = false;      // the next disconnection is one the game asked for: nothing to report

const enqueue = work => (queue = queue.then(work, work));

async function pickDevice() {
  const m = MONITORS[$('monitor').value];
  // Bluefy (iPhone) lists the Square by the name inside it ("BlueZ 5.54") and no name filter matched there, so it lists everything.
  const everything = $('any').checked || (m.listAllOnBluefy && /Bluefy/.test(navigator.userAgent));
  const options = everything ? { acceptAllDevices: true } : { filters: m.filters };
  options.optionalServices = m.services;
  device = await navigator.bluetooth.requestDevice(options);
  log(`Chosen: ${device.name || '(no name)'}`);
  device.addEventListener('gattserverdisconnected', onDropped);
}

async function openGatt(number) {
  conn = number;
  chars = new Map();
  if (server && server.connected) { hush = true; server.disconnect(); await new Promise(r => setTimeout(r, 500)); }
  hush = false;
  status('Connecting to the monitor…');
  for (let attempt = 1; ; attempt++) {
    try { server = await device.gatt.connect(); break; }
    catch (e) {
      log(`Connect attempt ${attempt} failed: ${e.message}`);
      if (attempt >= 3) throw e;
      await new Promise(r => setTimeout(r, 1000));
    }
  }
  const found = [];
  for (const uuid of MONITORS[$('monitor').value].services) {
    try {
      const service = await server.getPrimaryService(uuid);
      for (const c of await service.getCharacteristics()) {
        const p = c.properties;
        const props = (p.read ? 'r' : '') + (p.write ? 'w' : '') + (p.writeWithoutResponse ? 'c' : '') + (p.notify ? 'n' : '') + (p.indicate ? 'i' : '');
        const id = canon(c.uuid);
        chars.set(id, c);
        found.push({ u: id, p: props });
        log(`  ${id} [${props}]`);
        c.addEventListener('characteristicvaluechanged', e => onNotified(number, id, e.target.value));
      }
    } catch (e) { log(`Service ${uuid}: ${e.message}`); }
  }
  status('Monitor connected.', 'ok');
  if (wanted === number) wanted = 0;
  send({ t: 'gatt', conn: number, connected: true, chars: found });
  keepAwake();
  return found;
}

function onNotified(number, uuid, view) {
  const bytes = new Uint8Array(view.buffer, view.byteOffset, view.byteLength);
  if (number !== conn) return;
  notified++;
  if (joined) send({ t: 'notify', conn: number, char: uuid, bytes: toB64(bytes) });
  else log(`<- ${uuid.slice(4, 8)}: ${hex(bytes)}`);
}

function onDropped() {
  chars = new Map();
  if (hush) { hush = false; status('Monitor disconnected.'); return; }   // the game asked for it
  log('The monitor disconnected');
  status("Monitor disconnected. The game will ask for it again; if it doesn't come back, tap Connect monitor.", 'bad');
  send({ t: 'gatt', conn, connected: false, error: 'The monitor disconnected' });
}

async function fromGame(m) {
  switch (m.t) {
    case 'turn': showTurn(m); return;
    case 'video': showVideo(m); return;
    case 'whep': videoAnswer(m); return;
    case 'say': say(m.text); return;
    case 'connect':
      wanted = m.conn;
      if (!device) { status('The game is waiting for your monitor: tap Connect monitor.'); return; }
      enqueue(() => openGatt(m.conn).catch(e => {
        log(`Couldn't connect: ${e.message}`);
        status(`Couldn't connect to the monitor: ${e.message}`, 'bad');
        send({ t: 'gatt', conn: m.conn, connected: false, error: e.message });
      }));
      return;
    case 'disconnect':
      if (m.conn === conn && server && server.connected) { hush = true; server.disconnect(); }
      return;
    case 'sub': case 'read': case 'write':
      enqueue(async () => {
        try {
          const c = m.conn === conn && server && server.connected ? chars.get(m.char) : null;
          if (!c) throw new Error('Not connected to that characteristic');
          if (m.t === 'sub') { await c.startNotifications(); send({ t: 'done', id: m.id, ok: true }); log(`subscribed ${m.char.slice(4, 8)}`); }
          else if (m.t === 'read') {
            const v = await c.readValue();
            send({ t: 'done', id: m.id, ok: true, bytes: toB64(new Uint8Array(v.buffer, v.byteOffset, v.byteLength)) });
          } else {
            for (const chunk of m.chunks) await write(c, fromB64(chunk), !!m.withResponse);
            send({ t: 'done', id: m.id, ok: true });
            written += m.chunks.length;
          }
        } catch (e) {
          log(`${m.t} ${String(m.char).slice(4, 8)} failed: ${e.message}`);
          send({ t: 'done', id: m.id, ok: false, error: e.message });
        }
      });
      return;
  }
}

// Writes the way the game asked; if the monitor (or this browser) won't have it that way, the other way, from then on.
const flipped = new Set();
async function write(c, bytes, withResponse) {
  const how = flipped.has(c.uuid) ? !withResponse : withResponse;
  try { await (how ? c.writeValueWithResponse(bytes) : c.writeValueWithoutResponse(bytes)); }
  catch (e) {
    if (flipped.has(c.uuid)) throw e;
    log(`write ${how ? 'with' : 'without'} response refused (${e && e.message}); trying the other way`);
    flipped.add(c.uuid);
    await (how ? c.writeValueWithoutResponse(bytes) : c.writeValueWithResponse(bytes));
  }
}

// How much has passed through, so a quiet log isn't mistaken for a dead link.
let written = 0, notified = 0;
setInterval(() => { if (joined && server && server.connected) status(`Monitor connected. ${written} writes to it, ${notified} notifications from it.`, 'ok'); }, 1000);

// With no lobby code: subscribe to everything and read what can be read, to see what this browser can do with the monitor.
async function bluetoothTest() {
  const found = await openGatt(0);
  for (const { u, p } of found) {
    const c = chars.get(u);
    if (p.includes('r')) {
      try { const v = await c.readValue(); log(`read ${u.slice(4, 8)}: ${hex(new Uint8Array(v.buffer, v.byteOffset, v.byteLength))}`); }
      catch (e) { log(`read ${u.slice(4, 8)} failed: ${e.message}`); }
    }
    if (p.includes('n') || p.includes('i')) {
      try { await c.startNotifications(); log(`subscribed ${u.slice(4, 8)}`); }
      catch (e) { log(`subscribe ${u.slice(4, 8)} failed: ${e.message}`); }
    }
  }
  log('Bluetooth test: listening. Notifications appear below.');
}

async function keepAwake() {
  // Android drops Bluetooth from a sleeping tab.
  try { if ('wakeLock' in navigator && !wakeLock) { wakeLock = await navigator.wakeLock.request('screen'); wakeLock.onrelease = () => (wakeLock = null); } }
  catch (e) { log(`No wake lock: ${e.message}`); }
}
document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible' && server && server.connected) keepAwake(); });

// ---- the round: whose turn it is, and the buttons ------------------------------------------------

let mine = false;      // it's this player's turn: the buttons work

// turn: {up, yours, club, hole, strokes, ready} from the game; no `up` when no round is being played.
function showTurn(turn, instead) {
  const was = mine;
  mine = !!(turn && turn.up && turn.yours);
  const el = $('turn');
  if (instead) el.textContent = instead;
  else if (!turn.up) el.textContent = 'Waiting for the round to start.';
  else if (!turn.yours) el.textContent = `${turn.up} is up.`;
  else el.textContent = turn.ready ? 'Your turn: hit when ready.' : 'Your turn: wait for the game.';
  el.className = mine ? (turn.ready ? 'go' : 'wait') : '';
  const parts = [];
  if (turn && turn.up) {
    if (turn.hole) parts.push(`Hole ${turn.hole}`);
    if (turn.club) parts.push(turn.club);
    parts.push(turn.strokes === 1 ? '1 stroke so far' : `${turn.strokes || 0} strokes so far`);
  }
  $('detail').textContent = parts.join(' · ');
  $('griptext').textContent = el.textContent;   // the floating window's top bar, in full screen
  $('panel').classList.toggle('go', el.className === 'go');
  for (const b of document.querySelectorAll('#pad button')) b.disabled = !mine;
  if (!mine) stopHolding();
  if (mine && !was && navigator.vibrate) navigator.vibrate(200);
}

let saidTimer = 0;
function say(text) {
  log(`Game: ${text}`);
  $('said').textContent = text;
  $('said').hidden = false;
  clearTimeout(saidTimer);
  saidTimer = setTimeout(() => ($('said').hidden = true), 6000);
}

const press = command => { if (mine) send({ t: 'press', command }); };

// The aim buttons repeat while held, as the arrow keys do in the game.
let holding = 0;
function stopHolding() { clearTimeout(holding); clearInterval(holding); holding = 0; }
for (const b of document.querySelectorAll('#pad button')) {
  const command = b.dataset.press;
  if (!b.classList.contains('hold')) { b.onclick = () => press(command); continue; }
  b.onpointerdown = e => {
    e.preventDefault();
    stopHolding();
    press(command);
    holding = setTimeout(() => (holding = setInterval(() => press(command), 120)), 400);
  };
  for (const end of ['pointerup', 'pointerleave', 'pointercancel']) b.addEventListener(end, stopHolding);
  // A keyboard or a screen reader presses without a pointer.
  b.onclick = e => { if (e.detail === 0) press(command); };
}
showTurn(null, 'Not in a lobby yet.');

// ---- video of the game ---------------------------------------------------------------------------

let pc = null;          // the connection the video comes over
let videoIce = null;    // the STUN and TURN servers the game gave (null: there is no video)
let whepId = 0, videoTimer = 0;

// video: {on, ice} from the game, whenever that changes and whenever this page says hello.
function showVideo(m) {
  videoIce = m.on ? (m.ice || []) : null;
  if (!videoIce) { clearTimeout(videoTimer); closeVideo(); return; }
  if (pc && pc.connectionState === 'connected') return;   // still playing: the relay dropping doesn't stop the video
  startVideo();
}

function closeVideo() {
  if (pc) { const old = pc; pc = null; old.close(); }
  $('video').hidden = true;
  $('video').srcObject = null;
}

function retryVideo() {
  clearTimeout(videoTimer);
  videoTimer = setTimeout(startVideo, 3000);
}

async function startVideo() {
  clearTimeout(videoTimer);
  closeVideo();
  if (!videoIce || !joined) return;
  if (!window.RTCPeerConnection) { log('Video: this browser has no WebRTC'); return; }
  const mine = pc = new RTCPeerConnection({ iceServers: videoIce });
  mine.addTransceiver('video', { direction: 'recvonly' });
  mine.addTransceiver('audio', { direction: 'recvonly' });
  // One stream for the picture and the sound, whichever comes first.
  const stream = new MediaStream();
  mine.ontrack = e => {
    const v = $('video');
    stream.addTrack(e.track);
    if (v.srcObject !== stream) v.srcObject = stream;
    v.hidden = false;
    v.play().catch(() => {});
  };
  mine.onconnectionstatechange = () => {
    if (pc !== mine) return;
    log(`Video: ${mine.connectionState}`);
    if (['failed', 'disconnected', 'closed'].includes(mine.connectionState)) retryVideo();
  };
  try {
    await mine.setLocalDescription(await mine.createOffer());
    // The video server takes the offer whole, so this browser's addresses have to be in it: wait for them, but not for ever.
    await new Promise(done => {
      if (mine.iceGatheringState === 'complete') return done();
      const giveUp = setTimeout(done, 3000);
      mine.onicegatheringstatechange = () => { if (mine.iceGatheringState === 'complete') { clearTimeout(giveUp); done(); } };
    });
    if (pc !== mine) return;
    send({ t: 'whep', id: ++whepId, sdp: mine.localDescription.sdp });
    // No answer, or an answer that never connects (a network that needs a TURN server): try again.
    videoTimer = setTimeout(() => {
      if (pc !== mine || mine.connectionState === 'connected') return;
      log('Video: no connection yet; trying again');
      startVideo();
    }, 25000);
  } catch (e) {
    log(`Video: ${e.message}`);
    retryVideo();
  }
}

async function videoAnswer(m) {
  if (m.id !== whepId || !pc) return;   // the answer to an offer already given up on
  if (!m.sdp) { log(`Video: ${m.error || 'refused'}`); retryVideo(); return; }
  try { await pc.setRemoteDescription({ type: 'answer', sdp: m.sdp }); }
  catch (e) { log(`Video: ${e.message}`); retryVideo(); }
}

// ---- full screen: the video fills the window, with the buttons in a small window over it ---------
// The page lays this out itself (body.theater), and asks the browser for real full screen as well where there is
// such a thing; an iPhone has none for anything but a bare video, which would have no buttons.

const theater = () => document.body.classList.contains('theater');

function enterTheater() {
  if (theater() || $('video').hidden) return;
  document.body.classList.add('theater');
  setSound(true);
  $('grip').hidden = false;
  placePanel();
  const el = document.documentElement;
  if (el.requestFullscreen) el.requestFullscreen({ navigationUI: 'hide' }).catch(() => {});
  if (screen.orientation && screen.orientation.lock) screen.orientation.lock('landscape').catch(() => {});
}

function leaveTheater() {
  if (!theater()) return;
  document.body.classList.remove('theater');
  $('grip').hidden = true;
  const p = $('panel');
  p.style.left = p.style.top = '';
  if (screen.orientation && screen.orientation.unlock) { try { screen.orientation.unlock(); } catch { /* not allowed here */ } }
  if (document.fullscreenElement) document.exitFullscreen().catch(() => {});
}

// Where the floating window was left, kept for next time and always wholly on the screen.
let panelAt = null;
try { panelAt = JSON.parse(localStorage.getItem('panelAt') || 'null'); } catch { /* no storage */ }

function placePanel(x, y) {
  if (!theater()) return;
  const p = $('panel');
  if (x === undefined) {
    if (panelAt) ({ x, y } = panelAt);
    else { x = innerWidth - p.offsetWidth - 8; y = 8; }   // top right to begin with: the game's own panels are lower down
  }
  x = Math.max(0, Math.min(x, innerWidth - p.offsetWidth));
  y = Math.max(0, Math.min(y, innerHeight - $('grip').offsetHeight));
  p.style.left = `${x}px`;
  p.style.top = `${y}px`;
  return { x, y };
}

{
  const grip = $('grip');
  let from = null;   // where the drag began: the pointer, and the window's corner
  grip.onpointerdown = e => {
    if (e.target.closest('button')) return;
    const r = $('panel').getBoundingClientRect();
    from = { px: e.clientX, py: e.clientY, x: r.left, y: r.top };
    grip.setPointerCapture(e.pointerId);
    e.preventDefault();
  };
  grip.onpointermove = e => { if (from) panelAt = placePanel(from.x + e.clientX - from.px, from.y + e.clientY - from.py); };
  const drop = () => {
    if (!from) return;
    from = null;
    try { localStorage.setItem('panelAt', JSON.stringify(panelAt)); } catch { /* no storage */ }
  };
  grip.onpointerup = grip.onpointercancel = drop;
}

// Sound: a browser only plays it once the page has been tapped, so it starts off and this button (or going full screen) turns it on.
function setSound(on) {
  const v = $('video');
  v.muted = !on;
  if (on) v.play().catch(() => {});
  for (const b of [$('sound'), $('gripsound')]) { b.textContent = on ? 'Sound: on' : 'Sound: off'; b.setAttribute('aria-pressed', on); }
  $('gripsound').textContent = on ? '\u{1F50A}' : '\u{1F507}';
}
$('sound').onclick = $('gripsound').onclick = () => setSound($('video').muted);

$('fold').onclick = () => { $('panel').classList.toggle('folded'); placePanel(); };
$('unfull').onclick = leaveTheater;
$('full').onclick = enterTheater;
$('video').onclick = () => { if (!theater()) enterTheater(); };
addEventListener('resize', () => placePanel());
// Out of the browser's full screen (Esc, the back gesture): out of the page's too.
let wasFullscreen = false;
document.addEventListener('fullscreenchange', () => {
  if (wasFullscreen && !document.fullscreenElement) leaveTheater();
  wasFullscreen = !!document.fullscreenElement;
});
addEventListener('keydown', e => { if (e.key === 'Escape') leaveTheater(); });

// ---- the form ----------------------------------------------------------------------------------

function showAdvice() { $('advice').textContent = MONITORS[$('monitor').value].advice; }

$('connect').onclick = async () => {
  for (const id of ['name', 'monitor']) localStorage.setItem(`grimesgolf.${id}`, $(id).value);
  localStorage.setItem('grimesgolf.left', $('left').checked ? '1' : '');
  try {
    await pickDevice();   // has to come straight from the tap
    if ($('code').value.trim()) {
      openRelay();
      if (joined) hello();
      if (wanted) fromGame({ t: 'connect', conn: wanted });
      else status('Monitor chosen. Waiting for the game to ask for it…');
    } else await enqueue(bluetoothTest);
  } catch (e) {
    // Not every browser gives a proper error (Bluefy gives nothing when the chooser is closed).
    const text = e && e.message ? `${e.name}: ${e.message}` : `No monitor chosen (${e})`;
    log(text);
    if (!e || e.name !== 'NotFoundError') status(text, 'bad');   // NotFoundError: the chooser was cancelled
  }
};
$('copy').onclick = () => navigator.clipboard.writeText($('log').textContent);
$('clear').onclick = () => ($('log').textContent = '');
$('monitor').onchange = showAdvice;

$('code').value = location.hash.slice(1).toUpperCase();
$('name').value = localStorage.getItem('grimesgolf.name') || '';
$('monitor').value = localStorage.getItem('grimesgolf.monitor') || 'square';
$('left').checked = !!localStorage.getItem('grimesgolf.left');
showAdvice();
if (!navigator.bluetooth) { $('unsupported').hidden = false; $('connect').disabled = true; }
else if ($('code').value) openRelay();   // in the lobby straight away, so the game sees the player before the monitor is chosen
log(`Page version 10. ${navigator.userAgent}`);   // the number in index.html's script address: bump both together
