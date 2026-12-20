// Render the actual OBS browser page in Edge, with a synthetic capture frame.
// No browser automation packages or external server are required.
const http = require('http');
const fs = require('fs');
const path = require('path');
const { spawn } = require('child_process');
const edge = process.argv[2], screenshot = path.resolve(process.argv[3]);
const root = path.resolve('windows/MyVerse/Ressources/obs');
const w = 1280, h = 720, bmp = Buffer.alloc(54 + w * h * 3);
bmp.write('BM'); bmp.writeUInt32LE(bmp.length, 2); bmp.writeUInt32LE(54, 10);
bmp.writeUInt32LE(40, 14); bmp.writeInt32LE(w, 18); bmp.writeInt32LE(h, 22);
bmp.writeUInt16LE(1, 26); bmp.writeUInt16LE(24, 28); bmp.writeUInt32LE(w * h * 3, 34);
for (let i = 54; i < bmp.length; i += 3) { bmp[i] = 40; bmp[i + 1] = 30; bmp[i + 2] = 200; }
const state = { mode: 'media', media: { type: 'camera', peripherique: 'test' }, lignes: [], ref: 'Video test', theme: 'nuit' };
// Exercise the actual OBS layout with the same text at several output sizes.
const karaoke = `<!doctype html><meta charset="utf-8"><iframe src="/ecran.html?enfant=1"></iframe>
<script>
window.onload = async () => {
  const frame = document.querySelector('iframe'), win = frame.contentWindow, doc = frame.contentDocument;
  const current = doc.querySelector('#texte'), next = doc.querySelector('#texte2'), box = doc.querySelector('#scene');
  const long = 'Une longue phrase qui doit tenir sur une ligne pour que chacun puisse suivre le chant';
  const cases = [['Refrain', long], [long, 'La suite'], ['Fin']];
  let passed = 0;
  for (const [width, height] of [[1920,1080], [1280,720], [1024,768], [344,193]]) {
    frame.width = width; frame.height = height;
    for (const presentation of ['plein', 'bandeau']) for (const lignes of cases) {
      win.afficher({ mode: 'chant', karaoke: true, presentation, lignes, theme: 'nuit', taille: 1.6 });
      await new Promise(resolve => setTimeout(resolve, 25));
      await doc.fonts.ready;
      win.ajuster();
      const a = current.getBoundingClientRect(), b = next.getBoundingClientRect(), area = box.getBoundingClientRect();
      const fits = el => el.scrollWidth <= el.clientWidth + 1 &&
          el.offsetHeight <= parseFloat(win.getComputedStyle(el).lineHeight) + 1;
      if (current.textContent !== lignes[0] || next.textContent.trim() !== (lignes[1] || '') ||
          !fits(current) || !fits(next) || a.bottom > b.top + 1 || a.top < area.top - 1 || b.bottom > area.bottom + 1) {
        document.body.dataset.failure = [width,height,presentation,passed,a.width,a.height,b.width,b.height].join(',');
        return;
      }
      passed++;
    }
  }
  document.body.dataset.passed = passed;
};
</script>`;
const server = http.createServer((req, res) => {
  const url = new URL(req.url, 'http://127.0.0.1');
  res.setHeader('Cache-Control', 'no-store');
  if (url.pathname === '/karaoke') { res.setHeader('Content-Type', 'text/html; charset=utf-8'); res.end(karaoke); return; }
  if (url.pathname === '/etat.json') { res.setHeader('Content-Type', 'application/json'); res.end(JSON.stringify(state)); return; }
  if (url.pathname === '/display.jpg') { res.setHeader('Content-Type', 'image/bmp'); res.end(bmp); return; }
  const file = path.resolve(root, '.' + (url.pathname === '/' ? '/ecran.html' : url.pathname));
  if (!file.startsWith(root + path.sep)) { res.writeHead(403).end(); return; }
  try { res.end(fs.readFileSync(file)); } catch { res.writeHead(404).end(); }
});
server.listen(0, '127.0.0.1', () => {
  const profile = path.join(require('os').tmpdir(), 'siloestream-edge-' + process.pid);
  const child = spawn(edge, ['--headless', '--disable-gpu', '--no-first-run', '--no-default-browser-check', '--hide-scrollbars', '--user-data-dir=' + profile, '--window-size=1280,720', '--force-device-scale-factor=1', '--virtual-time-budget=3000', '--screenshot=' + screenshot, 'http://localhost:' + server.address().port + '/?obs=1'], { stdio: ['ignore', 'ignore', 'pipe'] });
  let log = ''; child.stderr.on('data', c => { log = (log + c).slice(-3000); });
  const timeout = setTimeout(() => { child.kill(); server.close(); console.error('OBS browser screenshot timed out. ' + log); process.exit(1); }, 60000);
  child.on('error', e => { clearTimeout(timeout); server.close(); console.error(e); process.exit(1); });
  child.on('exit', code => {
    clearTimeout(timeout);
    if (code !== 0 || !fs.existsSync(screenshot)) { server.close(); console.error(log); process.exit(1); }
    console.log('OBS browser screenshot: ' + screenshot);
    require('child_process').execFile(edge, ['--headless', '--disable-gpu', '--no-first-run', '--no-default-browser-check',
      '--user-data-dir=' + profile + '-karaoke', '--virtual-time-budget=5000', '--dump-dom',
      'http://localhost:' + server.address().port + '/karaoke'], { timeout: 60000 }, (error, dom) => {
      server.close();
      if (error || !dom.includes('data-passed="24"')) {
        console.error('OBS karaoke layout failed', error || dom.match(/<body[^>]*>/)?.[0]);
        process.exitCode = 1;
      } else console.log('OBS karaoke: 24 layouts passed');
    });
  });
});
