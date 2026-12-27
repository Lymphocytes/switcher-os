namespace SwitcherBrowser;

internal static class Scripts
{
    /// <summary>
    /// Runs in every page. The D-pad (arrow keys) jumps between links and buttons like a TV browser: a glowing ring marks the
    /// one picked and the pointer is moved onto it (the browser gets "snap:x,y"), so A clicks it. Arrow keys still work
    /// normally in full-screen video, and in a text box until they reach its edge.
    /// </summary>
    public const string SpatialNav = """
(() => {
  if (window.__sb) return;
  const SEL = 'a[href],button,input:not([type=hidden]),select,textarea,summary,[role=button],[role=link],[role=tab],[role=menuitem],[role=option],[role=checkbox],[role=switch],[tabindex]:not([tabindex="-1"]),[contenteditable=""],[contenteditable=true]';
  const own = location.host === 'browser.switcher'; // its tiles light up by themselves
  const framed = window.top !== window;
  const up = m => { try { window.parent.postMessage(m, '*'); } catch (_) {} };
  let cur = null, ring = null, snapX = -1, snapY = -1;
  // the element with the keyboard, also inside shadow DOM
  const active = () => { let e = document.activeElement; while (e && e.shadowRoot && e.shadowRoot.activeElement) e = e.shadowRoot.activeElement; return e; };
  const parentOf = n => n.parentElement || (n.getRootNode() instanceof ShadowRoot ? n.getRootNode().host : null);
  const climb = (e, f) => { for (; e; e = parentOf(e)) if (f(e)) return e; return null; };
  const inside = (e, box) => !!climb(e, x => x === box);
  const visible = el => { const r = el.getBoundingClientRect(); if (r.width < 8 || r.height < 8) return false; const st = getComputedStyle(el); return st.visibility !== 'hidden' && st.display !== 'none' && st.opacity !== '0'; };
  // everything that can be picked, also inside shadow DOM (many newer sites build their pages from it)
  const find = (root, out) => { for (const e of root.querySelectorAll('*')) { if (e.matches(SEL)) out.push(e); if (e.shadowRoot) find(e.shadowRoot, out); } return out; };
  const area = e => { const r = e.getBoundingClientRect(); return r.width * r.height; };
  // a link or button inside something clickable counts when it is its own smaller target, such as the channel name on a video card
  const nested = e => { const o = parentOf(e) && climb(parentOf(e), x => x.matches(SEL)); return !!o && !(e.tagName === 'INPUT' || (e.matches('a[href],button,select,textarea') && area(e) < area(o) * 0.6)); };
  // an open dialog, or a layer over the whole page: only what is in it can be picked
  const layer = () => {
    let e = document.elementFromPoint(innerWidth / 2, innerHeight / 2);
    while (e && e.shadowRoot) { const i = e.shadowRoot.elementFromPoint(innerWidth / 2, innerHeight / 2); if (!i || i === e) break; e = i; }
    return climb(e, x => {
      if (x === document.body || x === document.documentElement) return false;
      if (x.matches('dialog[open],[role=dialog],[role=alertdialog],[aria-modal=true]')) return true;
      const s = getComputedStyle(x), r = x.getBoundingClientRect();
      return s.position === 'fixed' && +s.zIndex >= 10 && r.width >= innerWidth * 0.9 && r.height >= innerHeight * 0.9;
    });
  };
  const cands = () => {
    const all = find(document, []).filter(e => !e.disabled && visible(e) && !climb(e, x => x.getAttribute('aria-hidden') === 'true') && !nested(e));
    const l = all.length && layer(), within = l ? all.filter(e => inside(e, l)) : [];
    return within.length ? within : all;
  };
  const ensureRing = () => {
    if (ring && document.documentElement.contains(ring)) return ring;
    ring = document.createElement('div');
    ring.style.cssText = 'position:fixed;pointer-events:none;z-index:2147483647;border:3px solid #fff;border-radius:12px;box-shadow:0 0 0 3px rgba(5,10,30,.8);transition:left .12s cubic-bezier(.2,.8,.2,1),top .12s cubic-bezier(.2,.8,.2,1),width .12s,height .12s,opacity .2s;display:none';
    document.documentElement.appendChild(ring); return ring;
  };
  const draw = () => {
    const r0 = ensureRing();
    if (!cur || !cur.isConnected) { r0.style.display = 'none'; return; }
    const r = cur.getBoundingClientRect();
    Object.assign(r0.style, { display: own ? 'none' : 'block', opacity: '1', left: (r.left - 6) + 'px', top: (r.top - 6) + 'px', width: (r.width + 6) + 'px', height: (r.height + 6) + 'px' });
  };
  const hide = () => { cur = null; if (own && !framed && document.activeElement) document.activeElement.blur(); if (ring) ring.style.display = 'none'; };
  addEventListener('scroll', draw, true); addEventListener('resize', draw);
  addEventListener('mousemove', e => { if (cur && (Math.abs(e.clientX - snapX) > 40 || Math.abs(e.clientY - snapY) > 40)) hide(); }, true);
  const center = r => ({ x: r.left + r.width / 2, y: r.top + r.height / 2 });
  const pick = dir => {
    const vh = innerHeight, all = cands();
    if (!cur || !cur.isConnected || !visible(cur) || (cur.tagName !== 'IFRAME' && !all.includes(cur))) {
      let best = null, bs = 1e9;
      for (const e of all) { const r = e.getBoundingClientRect(); if (r.bottom < 0 || r.top > vh) continue; const s = r.top * 2 + r.left; if (s < bs) { bs = s; best = e; } }
      return best;
    }
    const cr = cur.getBoundingClientRect(), c = center(cr);
    let best = null, bs = 1e12;
    for (const e of all) {
      if (e === cur || inside(cur, e)) continue;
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
  // inside a frame the page around it knows where the frame is, so it passes the spot on
  const send = (x, y) => { if (framed) up({ __sbSnap: [x, y] }); else try { chrome.webview.postMessage('snap:' + x + ',' + y); } catch (_) {} };
  const snap = () => {
    if (!cur) return;
    const r = cur.getBoundingClientRect();
    snapX = r.left + Math.min(r.width / 2, 60); snapY = r.top + r.height / 2;
    send(snapX, snapY);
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
  // the D-pad leaves a text box at its edge: up and left at the start of the text, down and right at the end. Never while its list of suggestions is open.
  const leaves = (e, dir) => {
    if (e.getAttribute('aria-expanded') === 'true' || /^(date|time|month|week|datetime-local)$/i.test(e.type || '')) return false;
    const back = dir === 'up' || dir === 'left';
    if (e.isContentEditable) {
      if (!e.textContent.trim()) return true;
      const s = getSelection(); if (!s.rangeCount || !s.isCollapsed) return false;
      const r = document.createRange(); r.selectNodeContents(e); const at = s.getRangeAt(0);
      if (back) r.setEnd(at.startContainer, at.startOffset); else r.setStart(at.endContainer, at.endOffset);
      return !r.toString().trim();
    }
    if (!e.value) return true;
    if (e.tagName === 'INPUT' && (dir === 'up' || dir === 'down')) return e.type !== 'number'; // one line: up and down have nothing to do in it
    let s = null, n = null; try { s = e.selectionStart; n = e.selectionEnd; } catch (_) {}
    if (s === null) return dir === 'left' || dir === 'right';
    return s === n && (back ? s === 0 : n === e.value.length);
  };
  const DIRS = { ArrowUp: 'up', ArrowDown: 'down', ArrowLeft: 'left', ArrowRight: 'right' };
  const move = dir => {
    const n = pick(dir);
    const se = document.scrollingElement || document.documentElement;
    const room = dir === 'down' ? se.scrollTop + innerHeight < se.scrollHeight - 2 : dir === 'up' ? se.scrollTop > 2 : false;
    if (n) focusEl(n);
    else if (framed && !room) { hide(); try { active().blur(); } catch (_) {} up({ __sbOut: dir }); } // nothing more this way: back to the page around the frame
    else if (dir === 'up' || dir === 'down') { scrollBy({ top: (dir === 'down' ? 1 : -1) * innerHeight * 0.6, behavior: 'smooth' }); setTimeout(() => { const m = pick(dir); if (m) focusEl(m); }, 380); }
  };
  addEventListener('keydown', e => {
    const dir = DIRS[e.key];
    if (!dir || e.ctrlKey || e.altKey || e.metaKey || e.shiftKey) return;
    const a = active();
    if (document.fullscreenElement || (a && a.tagName === 'SELECT')) return;
    if (framed && document.querySelector('canvas')) return; // a game in a frame needs its arrow keys
    if (isText(a)) { if (!leaves(a, dir)) return; if (!cur || !cur.isConnected) cur = a; }
    e.preventDefault(); e.stopImmediatePropagation();
    move(dir);
  }, true);
  // from frames inside this page
  const frames = root => { const o = []; for (const x of root.querySelectorAll('*')) { if (x.tagName === 'IFRAME') o.push(x); if (x.shadowRoot) o.push(...frames(x.shadowRoot)); } return o; };
  addEventListener('message', e => {
    const d = e.data; if (!d || typeof d !== 'object' || !(d.__sbSnap || d.__sbOut) || !e.source || e.source === window) return;
    const f = frames(document).find(x => x.contentWindow === e.source); if (!f) return;
    if (Array.isArray(d.__sbSnap)) {
      const r = f.getBoundingClientRect(), x = r.left + f.clientLeft + +d.__sbSnap[0], y = r.top + f.clientTop + +d.__sbSnap[1];
      if (x >= r.left && y >= r.top && x <= r.right && y <= r.bottom && active() === f) { hide(); send(x, y); } // only ever onto the frame itself
    } else if (Object.values(DIRS).includes(d.__sbOut) && (active() === f || active() === document.body)) { window.focus(); cur = f; move(d.__sbOut); if (cur === f) hide(); }
  });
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
