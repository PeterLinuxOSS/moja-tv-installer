// A made-up television on the network, for the app in the emulator (it sees this computer as 10.0.2.2).
// It answers as a real one up to the installation itself, which it breaks off.
const http = require('http'), https = require('https'), net = require('net'), fs = require('fs'), { WebSocketServer } = require('ws');
const tv = { dev: false, host: '', off: false, keys: '', names: [], sdb: 0 };
const api = (q, r) => {
  if (q.url.startsWith('/test/')) { const m = JSON.parse(decodeURIComponent(q.url.slice(6)) || '{}'); Object.assign(tv, m); r.end(JSON.stringify(tv)); return; }
  if (tv.off) { q.socket.destroy(); return; }
  r.setHeader('content-type', 'application/json');
  r.end(JSON.stringify({ device: { name: 'Skúšobná TV', modelName: 'QE55TEST', id: 'uuid:test', developerMode: tv.dev ? '1' : '0', developerIP: tv.host, TokenAuthSupport: 'true', PowerState: 'on' } }));
};
http.createServer(api).listen(8001, '0.0.0.0');
const s = https.createServer({ key: fs.readFileSync('key.pem'), cert: fs.readFileSync('cert.pem') }, api).listen(8002, '0.0.0.0');
new WebSocketServer({ server: s }).on('connection', (w, q) => {
  const u = new URL(q.url, 'https://x');
  tv.names.push(Buffer.from(u.searchParams.get('name') || '', 'base64').toString() + ' ' + (u.searchParams.get('token') || '-'));
  setTimeout(() => w.send(JSON.stringify({ event: 'ms.channel.connect', data: { token: '12345678', id: 'a', clients: [] } })), 2500);
  w.on('message', m => { const k = JSON.parse(m).params; if (k && k.DataOfCmd) tv.keys += k.DataOfCmd.replace('KEY_', '') + ' '; });
});
net.createServer(c => { tv.sdb++; c.on('error', () => {}); setTimeout(() => c.destroy(), 200); }).listen(26101, '0.0.0.0');
