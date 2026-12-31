// Goes through the app in the emulator: node drive.cjs fake|try <folder for pictures>
const { execFileSync } = require('child_process'), fs = require('fs'), WebSocket = require('ws'), assert = require('assert');
const [kind, out] = process.argv.slice(2), app = 'io.github.peterlinuxoss.mojatv', wait = ms => new Promise(r => setTimeout(r, ms));
const adb = (...a) => execFileSync('adb', a, { maxBuffer: 1 << 26 }), sh = (...a) => adb('shell', ...a).toString();
let n = 0; fs.mkdirSync(out, { recursive: true });
const shot = name => fs.writeFileSync(`${out}/${kind}-${String(++n).padStart(2, '0')}-${name}.png`, adb('exec-out', 'screencap', '-p'));
async function until(what, body, ms = 60000) { const end = Date.now() + ms; let last; for (;;) { try { const v = await body(); if (v) return v; } catch (e) { last = e; } if (Date.now() > end) throw new Error('waited for ' + what + (last ? ': ' + last.message : '')); await wait(300); } }
async function pages() { const pid = sh('pidof', app).trim(); adb('forward', 'tcp:9222', 'localabstract:webview_devtools_remote_' + pid); return (await fetch('http://127.0.0.1:9222/json')).json(); }
async function js(match, code) {
  const p = (await pages()).find(x => x.url && x.url.includes(match)); if (!p) throw new Error('no page ' + match);
  const w = new WebSocket(p.webSocketDebuggerUrl, { perMessageDeflate: false });
  try {
    await new Promise((y, no) => { w.on('open', y); w.on('error', no); });
    const r = await new Promise((y, no) => { w.on('message', m => { const d = JSON.parse(m); if (d.id === 1) y(d); }); setTimeout(() => no(new Error('silent page')), 8000); w.send(JSON.stringify({ id: 1, method: 'Runtime.evaluate', params: { expression: code, userGesture: true, returnByValue: true, awaitPromise: true } })); });
    if (r.result.exceptionDetails) throw new Error(JSON.stringify(r.result.exceptionDetails).slice(0, 400));
    return r.result.result.value;
  } finally { w.close(); }
}
const own = '/?phone', h1 = () => js(own, "document.querySelector('h1').textContent"), at = (t, ms) => until(t, async () => (await h1()).includes(t), ms);
const click = t => js(own, `[...document.querySelectorAll('button,a')].find(b=>b.textContent.includes(${JSON.stringify(t)})).click()`);
const tv = m => fetch('http://127.0.0.1:8001/test/' + encodeURIComponent(JSON.stringify(m || {}))).then(r => r.json());
const fits = async () => { const w = await js(own, '[document.documentElement.scrollWidth, innerWidth]'); assert.ok(w[0] <= w[1] + 1, 'wider than the phone: ' + w); };
async function look(name) { await wait(700); shot(name); await fits(); console.log('OK   ' + name); }

(async () => {
  // Right after the start the phone still changes its mind which network to use.
  let net = '', since = Date.now(); await until('one network', () => { const x = (sh('dumpsys', 'connectivity').match(/Active default network: (\S+)/) || [])[1]; if (x !== net) { net = x; since = Date.now(); } return /^\d+$/.test(net) && Date.now() - since > 12000; }, 90000);
  sh('am', 'force-stop', app); sh('logcat', '-c'); sh('am', 'start', '-W', '-n', sh('cmd', 'package', 'resolve-activity', '--brief', app).trim().split(/\s+/).pop());
  await at('Dáme Moju TV', 90000); await look('start');
  // One real touch, to see that the page lies where Android thinks it does.
  let tree = ''; try { sh('uiautomator', 'dump', '/sdcard/u.xml'); tree = sh('cat', '/sdcard/u.xml'); } catch { /* a slow phone */ } const x = tree.match(/text="Začať"[^>]*bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"/);
  if (x) sh('input', 'tap', (+x[1] + +x[3]) >> 1, (+x[2] + +x[4]) >> 1); else { console.log('note: button not in the accessibility tree'); await click('Začať'); }
  await at('Ktorý je tvoj', 60000); await look('tvs');
  await click(kind === 'fake' ? 'QE65Q90R' : 'QE55TEST');
  await at('Pozri na televízor'); await look('allow');
  await at('Otvor Aplikácie'); await look('apps'); await click('Mám otvorené');
  await at('Vyplň okienko'); await look('window');
  if (kind === 'try') {
    const t = await tv(); assert.strictEqual(t.keys.trim(), '1 2 3 4 5'); assert.deepStrictEqual(t.names, ['Moja TV -']);
    const mine = await js(own, "document.querySelector('.address').textContent"); console.log('OK   own address ' + mine); assert.ok(/^10\.0\.2\.1[56]$/.test(mine), mine);
    await click('Hotovo'); await at('Reštartuj'); await look('restart');
    await tv({ off: true }); await at('Televízor je vypnutý'); await look('off');
    await tv({ off: false, dev: true, host: mine }); await at('Inštalujem', 30000); await look('install');
    await at('Nepodarilo sa', 180000); await look('problem');
    const why = await js(own, "document.querySelector('main').textContent"); console.log(why); assert.ok(why.includes('Televízor neodpovedá'), why); assert.ok((await tv()).sdb > 0);
    // The permission given by the TV is remembered.
    await tv({ dev: false, names: [] }); await click('Skúsiť znova'); await at('Ktorý je tvoj', 60000); await click('QE55TEST'); await at('Otvor Aplikácie'); assert.deepStrictEqual((await tv()).names, ['Moja TV 12345678']); console.log('OK   permission remembered');
  } else {
    await js(own, "document.querySelector('.pad').scrollIntoView({block:'end'})"); await look('pad');
    await click('Hotovo'); await at('Reštartuj'); await look('restart');
    await at('Televízor je vypnutý'); await at('Prihlás sa účtom Samsung', 60000); await look('samsung');
    await click('Prihlásiť sa'); await until('Samsung page', async () => (await pages()).some(p => /samsung\.com/.test(p.url)), 60000); await wait(9000); shot('samsung-page');
    // Back leaves the sign-in, not the app; the button opens it again.
    sh('input', 'keyevent', '4'); await wait(1500);
    if ((await pages()).some(p => /samsung\.com/.test(p.url))) { sh('input', 'keyevent', '4'); await wait(1500); }
    assert.ok(!(await pages()).some(p => /samsung\.com/.test(p.url)), 'sign-in still open'); await at('Prihlás sa účtom'); console.log('OK   back closes the sign-in');
    await click('Prihlásiť sa'); await until('Samsung page', async () => (await pages()).some(p => /samsung\.com/.test(p.url)), 60000); await wait(5000);
    // What Samsung's page does at the end: it posts the answer to this phone.
    await js('samsung.com', `(()=>{const f=document.createElement('form');f.method='POST';f.action='http://localhost:4794/signin/callback';for(const [k,v] of [['state','accountcheckdogeneratedstatetext'],['code',JSON.stringify({access_token:'x',userId:'y'})]]){const i=document.createElement('input');i.type='hidden';i.name=k;i.value=v;f.append(i)}document.body.append(f);HTMLFormElement.prototype.submit.call(f)})()`);
    await at('už Moja TV je', 30000); await wait(2500); assert.strictEqual((await pages()).filter(p => /4794|samsung\.com/.test(p.url)).length, 0, 'sign-in still open'); await look('remove');
    // Out of the app and back: nothing is lost.
    sh('input', 'keyevent', '3'); await wait(1500); sh('am', 'start', '-n', sh('cmd', 'package', 'resolve-activity', '--brief', app).trim().split(/\s+/).pop()); await wait(1500); await at('už Moja TV je');
    await click('Odstrániť'); await at('Hotovo, je tam', 60000); await look('done');
    sh('cmd', 'uimode', 'night', 'yes'); await wait(3000); shot('dark'); sh('cmd', 'uimode', 'night', 'no');
    await wait(2000); await click('Zavrieť'); await wait(3000); assert.ok(!sh('dumpsys', 'activity', 'activities').match(new RegExp('topResumedActivity.*' + app)), 'app still open'); console.log('OK   close');
  }
  const log = sh('logcat', '-d', '-b', 'crash'); assert.ok(!log.includes(app), log.slice(0, 2000));
  console.log(kind + ' passed');
})().catch(e => { try { shot('failed'); console.log(sh('logcat', '-d').split('\n').filter(l => /mojatv|mono|DOTNET|AndroidRuntime|chromium/i.test(l)).slice(-60).join('\n')); } catch { /* no phone */ } console.log('FAIL ' + e.stack); process.exit(1); });
