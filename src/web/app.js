'use strict';
const phone = location.search === '?phone', key = location.hash.slice(1), main = document.getElementById('main'), way = [...document.getElementById('way').children];
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => '&#' + c.charCodeAt(0) + ';');
const go = (what, text, value) => `<button class="go" data-what="${what}" data-value="${esc(value)}">${text}</button>`;
const other = (what, text) => `<button data-what="${what}">${text}</button>`;
const steps = (...l) => `<ol class="steps">${l.map(x => `<li>${x}</li>`).join('')}</ol>`;
const tv = (inside, off) => `<div aria-hidden="true"><div class="tv"><div class="${off ? 'off' : ''}">${inside}</div></div><div class="stand"></div></div>`;
const text = (...parts) => `<div class="text">${parts.join('')}</div>`;
const h = t => `<h1 tabindex="-1">${t}</h1>`;
const wait = '<div class="wait"></div>';
const where = { search: 0, tvs: 0, allow: 1, refused: 1, apps: 1, sending: 1, window: 1, 'not-set': 1, restart: 2, install: 3, samsung: 3, remove: 3, done: 4 };

const dialog = address => `<div class="dlg"><b>Developer mode</b><div><span>Developer mode</span><span class="on">On</span></div><div><span>Host PC IP</span><span class="hit">${esc(address)}</span></div></div>`;
const pad = () => `<div class="hand"><div class="pad" role="group" aria-label="Ovládač televízora">${[['1', 1], ['2', 2], ['3', 3], ['4', 4], ['5', 5], ['6', 6], ['7', 7], ['8', 8], ['9', 9], ['Späť', 'RETURN'], ['0', 0], ['', ''], ['', ''], ['▲', 'UP'], ['', ''], ['◀', 'LEFT'], ['OK', 'ENTER'], ['▶', 'RIGHT'], ['', ''], ['▼', 'DOWN'], ['', '']]
  .map(([t, k]) => k === '' ? '<span></span>' : `<button data-key="KEY_${k}" aria-label="${{ UP: 'Hore', DOWN: 'Dole', LEFT: 'Vľavo', RIGHT: 'Vpravo' }[k] || t}"${k === 'ENTER' ? ' class="go"' : ''}>${t}</button>`).join('')}</div><p class="soft">Týmto ovládaš televízor.</p></div>`;

const screens = {
  start: () => [text(h('Dáme Moju TV do tvojho televízora'), steps('Zapni <b>televízor Samsung</b>.', `Pripoj ho na rovnakú <b>Wi-Fi</b> ako tento ${phone ? 'mobil' : 'počítač'}.`, 'Vezmi si <b>ovládač</b>.'), go('start', 'Začať')), tv('<div class="apps"><i></i><i></i><i class="hit">Moja TV</i></div>')],
  search: () => [text(h('Hľadám televízor'), wait, '<p class="soft">Trvá to len chvíľu.</p>')],
  tvs: d => [text(h(d.tvs.length ? 'Ktorý je tvoj?' : 'Televízor som nenašiel'),
    d.tvs.length ? `<div class="tvs">${d.tvs.map(t => `<button data-what="tv" data-value="${esc(t.ip)}">${esc(t.name)}<small>${esc(t.model)}, ${esc(t.ip)}</small></button>`).join('')}</div>`
      : steps('Je televízor <b>zapnutý</b>?', 'Je na <b>rovnakej Wi-Fi</b>? Sieť pre hostí nestačí.', `Ak máš v ${phone ? 'mobile' : 'počítači'} <b>VPN</b>, vypni ju.`),
    d.tvs.length ? other('search', 'Hľadať znova') : go('search', 'Hľadať znova'),
    `<details${d.wrong ? ' open' : ''}><summary>Poznám adresu televízora</summary><form class="row"><input name="ip" inputmode="decimal" autocomplete="off" aria-label="Adresa televízora" placeholder="192.168.1.30"><button>Použiť</button></form></details>`,
    d.wrong ? `<p class="bad">${esc(d.wrong)}</p>` : '')],
  allow: () => [text(h('Pozri na televízor'), steps('Na televízore vyskočí <b>otázka</b>.', 'Ovládačom vyber <b>Povoliť</b>.'), `<div class="row">${wait}<span class="soft">Čakám na televízor…</span></div>`), tv('<div class="dlg"><b>Moja TV sa chce pripojiť</b><div><span class="hit">Povoliť</span><span>Odmietnuť</span></div></div>')],
  refused: () => [text(h('Televízor spojenie nepovolil'), '<p>Skús to znova a na televízore vyber <b>Povoliť</b>.</p>', go('retry', 'Skúsiť znova'), '<details><summary>Otázka sa už neukáže</summary><p>Na televízore otvor <b>Nastavenia</b> → Všeobecné → Správca externých zariadení → Správca pripojenia zariadení → Zoznam zariadení. Pri <b>Moja TV</b> vyber <b>Povoliť</b>.</p></details>')],
  apps: d => [text(h('Otvor Aplikácie'), !d.other ? '' : `<p class="bad">${d.other === '127.0.0.1' ? 'Televízor je nastavený pre inú aplikáciu, napríklad TizenTube. Po zmene môže prestať fungovať.' : `Televízor teraz púšťa iné zariadenie (${esc(d.other)}). Po zmene doň už nič nenainštaluje.`}</p>`, steps('Na ovládači stlač <b>Domov</b>.', 'Vyber <b>Aplikácie</b> (Apps).', 'Nechaj ich <b>otvorené</b>.'), go('send', 'Mám otvorené')), tv('<div class="apps"><i></i><i class="hit">Aplikácie</i><i></i></div>')],
  sending: () => [text(h('Pozri na televízor'), '<p>Otváram tam okienko…</p>', wait)],
  window: d => [text(h('Vyplň okienko na televízore'), steps('Developer mode prepni na <b>On</b>.', `Do Host PC IP napíš:<br><span class="address">${esc(d.address)}</span>`, 'Vyber <b>OK</b>.'), `<div class="row">${go('is-set', 'Hotovo')}${other('send', 'Okienko nevidím')}</div>`, '<p class="soft">Okienko nevidíš? Najprv otvor na televízore <b>Aplikácie</b>.</p>'), `<div>${tv(dialog(d.address))}<br>${pad()}</div>`],
  'not-set': d => [text(h(d.on ? 'V televízore je iná adresa' : 'Okienko sa neuložilo'), d.on ? `<p>Televízor má: <b>${esc(d.host) || 'nič'}</b></p><p>Má tam byť:<br><span class="address">${esc(d.address)}</span></p>` : '<p>Prepínač musí byť na <b>On</b> a potom treba vybrať <b>OK</b>.</p>', go('retry', 'Nastaviť znova'))],
  restart: d => d.off ? [text(h('Televízor je vypnutý'), '<p>Keď sa sám nezapne, <b>zapni ho</b> ovládačom.</p>', `<div class="row">${wait}<span class="soft">Čakám, kým nabehne…</span></div>`, other('is-back', 'Už je zapnutý')), tv('<b class="brand">SAMSUNG</b>', true)]
    : [text(h(d.more ? 'Ešte raz, inak' : 'Reštartuj televízor'), d.more ? steps('<b>Vytiahni</b> televízor zo zásuvky.', 'Počkaj <b>30 sekúnd</b>.', 'Zapoj ho a <b>zapni</b>.') : steps('Na ovládači <b>podrž vypínač</b>.', 'Drž ho, kým neuvidíš <b>logo Samsung</b>.', 'Potom ho pusti.'), other('is-back', 'Už je zapnutý'), '<p class="soft">Krátke stlačenie nestačí.</p>'), tv('<b class="brand">SAMSUNG</b><span>teraz pusti vypínač</span>', true)],
  install: d => [text(h('Inštalujem Moju TV'), '<div class="bar"><i></i></div>', `<p id="what">${esc(d.text)}</p>`, '<p class="soft">Televízor nechaj zapnutý.</p>')],
  samsung: d => [text(h('Prihlás sa účtom Samsung'), '<p>Tvoj televízor to pri prvej inštalácii vyžaduje.</p>', phone ? steps('Ťukni na tlačidlo.', 'Prihlás sa <b>e-mailom a heslom</b>.') : steps('Klikni na tlačidlo.', 'Prihlás sa na stránke <b>Samsungu</b>.', 'Vráť sa sem.'), `<a class="btn go" target="_blank" rel="noreferrer" href="${esc(d.address)}">Prihlásiť sa</a>`, '<p class="soft">Patrí sem účet Samsung, nie TeatrO. Heslo píšeš iba na stránke Samsungu.</p>')],
  remove: () => [text(h('V televízore už Moja TV je'), '<p>Je z iného zariadenia, preto sa nedá len prepísať.</p><p>Starú treba <b>odstrániť</b>. Potom sa v nej znova prihlásiš.</p>', `<div class="row">${go('yes', 'Odstrániť a nainštalovať')}${other('no', 'Nechať starú')}</div>`)],
  done: d => [text(h('Hotovo, je tam!'), steps(d.opened ? 'Na televízore je otvorená <b>Moja TV</b>.' : 'Na televízore otvor <b>Moja TV</b>. Je v Aplikáciách.', `${phone ? 'Fotoaparátom' : 'Mobilom'} naskenuj <b>štvorcový kód</b>.`, 'Prihlás sa účtom <b>TeatrO</b> alebo <b>flexiTV</b>.'), go('close', 'Zavrieť')), tv('<div class="apps"><i></i><i></i><i class="hit">Moja TV</i></div>')],
  problem: d => [text(h('Nepodarilo sa'), `<p>${esc(d.text)}</p>`, `<div class="row">${go('start', 'Skúsiť znova')}${other('close', 'Zavrieť')}</div>`, d.detail ? `<details><summary>Podrobnosti</summary><p class="soft">${esc(d.detail)}</p></details>` : '')],
  gone: () => [text(h('Inštalátor je zatvorený'), '<p>Toto okno môžeš zavrieť.</p>')]
};

let now = null, shown = '', lost = 0;
function show(s) {
  const all = JSON.stringify(s);
  if (all === shown) return;
  const same = now && now.n === s.n && s.step === 'install';
  now = s; shown = all;
  if (!same) {
    const parts = screens[s.step](s.data || {});
    main.className = parts.length > 1 ? 'two' : '';
    main.innerHTML = parts.join('');
    main.querySelector('h1').focus();
    const at = where[s.step];
    if (at !== undefined || s.step === 'start') way.forEach((li, i) => { li.className = i < at ? 'ok' : i === at ? 'now' : ''; });
  }
  if (s.step === 'install') { main.querySelector('.bar i').style.width = s.data.percent + '%'; main.querySelector('#what').textContent = s.data.text; }
}
const ask = (path, body) => fetch('/api/' + path, { method: body ? 'POST' : 'GET', headers: { 'X-Key': key }, body: body && JSON.stringify(body) }).then(r => { if (!r.ok) throw new Error(r.status); return r.json(); });
async function look() {
  try { const s = await ask('state'); lost = 0; show(s); } catch (e) { if (++lost > 4) return show({ n: -1, step: 'gone' }); }
  setTimeout(look, 600);
}
async function act(what, value) {
  if (what === 'close') { try { await ask('do', { n: now.n, what }); } catch (e) { /* already gone */ } lost = 9; window.close(); return show({ n: -1, step: 'gone' }); }
  try { await ask('do', { n: now.n, what, value: value || '' }); show(await ask('state')); } catch (e) { /* the next look tells */ }
}
main.addEventListener('click', e => {
  const b = e.target.closest('button');
  if (!b) return;
  if (b.dataset.key) ask('do', { n: now.n, what: 'key', value: b.dataset.key }).catch(() => {});
  else if (b.dataset.what) { b.disabled = true; act(b.dataset.what, b.dataset.value).then(() => { b.disabled = false; }); }
});
main.addEventListener('submit', e => { e.preventDefault(); act('tv', e.target.ip.value); });
look();
