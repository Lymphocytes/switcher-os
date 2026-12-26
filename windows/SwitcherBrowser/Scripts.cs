namespace SwitcherBrowser;

internal static class Scripts
{
    /// <summary>
    /// Runs in every page. The D-pad (arrow keys) jumps between links and buttons like a TV browser: a glowing ring marks the
    /// one picked and the pointer is moved onto it (the browser gets "snap:x,y"), so A clicks it. Arrow keys still work
    /// normally in text boxes and full-screen video.
    /// </summary>
    public const string SpatialNav = """
(() => {
  if (window.__sb) return;
  const SEL = 'a[href],button,input:not([type=hidden]),select,textarea,summary,[role=button],[role=link],[role=tab],[role=menuitem],[role=option],[role=checkbox],[role=switch],[tabindex]:not([tabindex="-1"]),[contenteditable=""],[contenteditable=true]';
  const own = location.host === 'browser.switcher'; // its tiles light up by themselves
  let cur = null, ring = null, snapX = -1, snapY = -1;
  const visible = el => { const r = el.getBoundingClientRect(); if (r.width < 8 || r.height < 8) return false; const st = getComputedStyle(el); return st.visibility !== 'hidden' && st.display !== 'none' && st.opacity !== '0'; };
  const cands = () => [...document.querySelectorAll(SEL)].filter(e => !e.disabled && visible(e) && !e.closest('[aria-hidden=true]') && (e.tagName === 'INPUT' || !(e.parentElement && e.parentElement.closest(SEL))));
  const ensureRing = () => {
    if (ring && document.documentElement.contains(ring)) return ring;
    ring = document.createElement('div');
    ring.style.cssText = 'position:fixed;pointer-events:none;z-index:2147483647;border:3px solid #fff;border-radius:12px;box-shadow:0 0 0 3px rgba(5,10,30,.8);transition:left .12s cubic-bezier(.2,.8,.2,1),top .12s cubic-bezier(.2,.8,.2,1),width .12s,height .12s,opacity .2s;display:none';
    document.documentElement.appendChild(ring); return ring;
  };
  const draw = () => {
    const r0 = ensureRing();
    if (!cur || !document.contains(cur)) { r0.style.display = 'none'; return; }
    const r = cur.getBoundingClientRect();
    Object.assign(r0.style, { display: own ? 'none' : 'block', opacity: '1', left: (r.left - 6) + 'px', top: (r.top - 6) + 'px', width: (r.width + 6) + 'px', height: (r.height + 6) + 'px' });
  };
  const hide = () => { cur = null; if (own && document.activeElement) document.activeElement.blur(); if (ring) ring.style.display = 'none'; };
  addEventListener('scroll', draw, true); addEventListener('resize', draw);
  addEventListener('mousemove', e => { if (cur && (Math.abs(e.clientX - snapX) > 40 || Math.abs(e.clientY - snapY) > 40)) hide(); }, true);
  const center = r => ({ x: r.left + r.width / 2, y: r.top + r.height / 2 });
  const pick = dir => {
    const vh = innerHeight, all = cands();
    if (!cur || !document.contains(cur) || !visible(cur)) {
      let best = null, bs = 1e9;
      for (const e of all) { const r = e.getBoundingClientRect(); if (r.bottom < 0 || r.top > vh) continue; const s = r.top * 2 + r.left; if (s < bs) { bs = s; best = e; } }
      return best;
    }
    const cr = cur.getBoundingClientRect(), c = center(cr);
    let best = null, bs = 1e12;
    for (const e of all) {
      if (e === cur || e.contains(cur) || cur.contains(e)) continue;
      const r = e.getBoundingClientRect(), p = center(r);
      let main, side;
      if (dir === 'down') { if (r.top < cr.bottom - 4 && p.y <= c.y + 4) continue; main = p.y - c.y; side = Math.abs(p.x - c.x); }
      else if (dir === 'up') { if (r.bottom > cr.top + 4 && p.y >= c.y - 4) continue; main = c.y - p.y; side = Math.abs(p.x - c.x); }
      else if (dir === 'right') { if (r.left < cr.right - 4 && p.x <= c.x + 4) continue; main = p.x - c.x; side = Math.abs(p.y - c.y); }
      else { if (r.right > cr.left + 4 && p.x >= c.x - 4) continue; main = c.x - p.x; side = Math.abs(p.y - c.y); }
      if (main <= 0) continue;
      if ((dir === 'up' || dir === 'down') ? (p.y < -vh || p.y > 2 * vh) : (p.y < 0 || p.y > vh)) continue;
      const s = main + side * 2.2;
      if (s < bs) { bs = s; best = e; }
    }
    return best;
  };
  const snap = () => {
    if (!cur) return;
    const r = cur.getBoundingClientRect();
    snapX = r.left + Math.min(r.width / 2, 60); snapY = r.top + r.height / 2;
    try { chrome.webview.postMessage('snap:' + snapX + ',' + snapY); } catch (_) {}
  };
  const focusEl = e => {
    cur = e;
    const r = e.getBoundingClientRect();
    const far = r.top < 80 || r.bottom > innerHeight - 50;
    if (far) e.scrollIntoView({ block: 'center', behavior: 'instant' });
    else if (r.left < 0 || r.right > innerWidth) e.scrollIntoView({ block: 'nearest', inline: 'center', behavior: 'instant' });
    try { e.focus({ preventScroll: true }); } catch (_) {}
    draw(); snap(); setTimeout(() => { draw(); snap(); }, 120);
  };
  const isText = e => e && (e.matches('textarea,[contenteditable=""],[contenteditable=true]') || (e.tagName === 'INPUT' && !/^(button|submit|reset|checkbox|radio|range|color|file|image)$/i.test(e.type)));
  const DIRS = { ArrowUp: 'up', ArrowDown: 'down', ArrowLeft: 'left', ArrowRight: 'right' };
  const move = dir => {
    const n = pick(dir);
    if (n) focusEl(n);
    else if (dir === 'up' || dir === 'down') { scrollBy({ top: (dir === 'down' ? 1 : -1) * innerHeight * 0.6, behavior: 'smooth' }); setTimeout(() => { const m = pick(dir); if (m) focusEl(m); }, 380); }
  };
  addEventListener('keydown', e => {
    const dir = DIRS[e.key];
    if (!dir || e.ctrlKey || e.altKey || e.metaKey || e.shiftKey) return;
    if (document.fullscreenElement || isText(document.activeElement)) return;
    if (document.activeElement && document.activeElement.tagName === 'SELECT') return;
    if (window.top !== window) return; // inside frames the top page decides
    e.preventDefault(); e.stopImmediatePropagation();
    move(dir);
  }, true);
  window.__sb = { move, hide, focus: focusEl };
})();
""";

    /// <summary>
    /// For the music player (Documents\SwitcherOS\music\player.html, served as https://music.switcher/):
    /// stands in for the few extension APIs it uses, so the same player works here without an extension.
    /// </summary>
    public const string MusicShim = """
(() => {
  if (location.host !== 'music.switcher') return;
  const changed = [];
  const read = k => { const v = localStorage.getItem('m_' + k); return v === null ? undefined : JSON.parse(v); };
  const local = {
    get(keys) { const o = {}; (Array.isArray(keys) ? keys : [keys]).forEach(k => { const v = read(k); if (v !== undefined) o[k] = v; }); return Promise.resolve(o); },
    set(obj) { const ch = {}; for (const k in obj) { ch[k] = { oldValue: read(k), newValue: obj[k] }; localStorage.setItem('m_' + k, JSON.stringify(obj[k])); } changed.forEach(f => { try { f(ch, 'local'); } catch (_) {} }); return Promise.resolve(); },
  };
  window.chrome = window.chrome || {};
  chrome.storage = { local, onChanged: { addListener: f => changed.push(f) } };
  chrome.runtime = {
    id: 'switcher-music',
    getURL: p => location.origin + '/' + p,
    sendMessage: m => { try { chrome.webview.postMessage('music:' + JSON.stringify(m)); } catch (_) {} return Promise.resolve(); },
    onMessage: { addListener() {} },
  };
  chrome.webview.addEventListener('message', e => { if (e.data && e.data.musicCmd) local.set({ cmd: e.data.musicCmd }); });
})();
""";
}
