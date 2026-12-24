// SPDX-License-Identifier: GPL-3.0-or-later
// The hero's app window, working. It is the Windows app's own layout (src/Ui.xaml, one CSS pixel per unit) on made-up
// readings: nothing here talks to a laptop, stores anything or sends anything. Without JavaScript the picture stays.
(function () {
  'use strict';
  var host = document.getElementById('app');
  if (!host || !window.fetch || !window.CSS || !Element.prototype.closest) { return; }
  var REDUCED = window.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches;
  var VERSION = '1.5.0';

  // ------------------------------------------------------------------ small tools
  function esc(s) { return String(s).replace(/[&<>"]/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]; }); }
  function clamp(v, a, b) { return Math.max(a, Math.min(b, v)); }
  function r0(v) { return String(Math.round(v)); }
  function r1(v) { return v.toFixed(1); }
  function clock(s) { s = Math.max(0, Math.round(s)); return Math.floor(s / 60) + ':' + ('0' + s % 60).slice(-2); }
  function rng(seed) { return function () { seed = (seed * 16807 + 11) % 2147483647; return seed / 2147483647; }; }
  function node(html) { var t = document.createElement('div'); t.innerHTML = html.trim(); return t.firstChild; }
  function refs(root) { var r = {}, l = root.querySelectorAll('[data-r]'); for (var i = 0; i < l.length; i++) { r[l[i].getAttribute('data-r')] = l[i]; } return r; }
  function txt(n, s) { if (n.textContent !== s) { n.textContent = s; } }
  function show(n, on) { if (n.hidden === on) { n.hidden = !on; } }
  function attr(n, k, v) { if (n.getAttribute(k) !== String(v)) { n.setAttribute(k, v); } }
  function ico(paths, w, box) { return '<svg viewBox="' + (box || '0 0 24 24') + '" fill="none" stroke="currentColor" stroke-width="' + (w || 2.13) + '" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' + paths + '</svg>'; }
  function P(d) { return '<path d="' + d + '"/>'; }
  function F(d) { return '<path d="' + d + '" fill="currentColor" stroke="none" fill-rule="evenodd"/>'; }

  // The app's own springs, as easing curves where the browser can take them.
  function easing(f, n) { var a = []; for (var i = 0; i <= n; i++) { a.push(f(i / n).toFixed(4)); } return 'linear(' + a.join(',') + ')'; }
  function spring(dur, bounce, secs) {
    var w = 2 * Math.PI / dur, z = 1 - bounce, wd = w * Math.sqrt(Math.max(1e-6, 1 - z * z));
    return function (t) { var s = t * secs; return t >= 1 ? 1 : 1 - Math.exp(-z * w * s) * (Math.cos(wd * s) + z * w / wd * Math.sin(wd * s)); };
  }
  if (CSS.supports('transition-timing-function', 'linear(0,1)')) {
    host.style.setProperty('--slide', easing(function (t) { return t >= 1 ? 1 : 1 - Math.exp(-6.5 * t) * (Math.cos(5.5 * t) + 6.5 / 5.5 * Math.sin(5.5 * t)); }, 24));
    host.style.setProperty('--grow', easing(spring(0.40, 0.15, 0.7), 40));
    host.style.setProperty('--shrink', easing(spring(0.32, 0.001, 0.55), 40));
  }

  // ------------------------------------------------------------------ what the pretend laptop is set to
  var MODES = ['Eco', 'Balanced', 'Performance'], ACC = ['#2FBF8F', '#3F8CFF', '#E2572C'], GPUW = ['base', 'boost', 'max'];
  var LT = ['#5BCDA7', '#659EF3', '#E8805F'], DK = ['#299E77', '#376DBE', '#B34726'];
  var MODETIP = ['Windows efficiency mode · GPU base power', 'Default thermal policy · GPU boost', 'Performance thermal policy · GPU max'];
  var CEIL = 57, FLOOR = 18, TEMPS = [30, 40, 50, 60, 70, 80, 90], VENDOR = [23, 23, 23, 25, 39, 46, 49];
  var IDLE = [
    { ct: 45, cl: 21, mhz: 1.9, cw: 8, gt: 50, gw: 7, f: [22, 20] },
    { ct: 51, cl: 33, mhz: 2.8, cw: 15, gt: 57, gw: 11, f: [28, 26] },
    { ct: 59, cl: 38, mhz: 3.9, cw: 27, gt: 63, gw: 16, f: [36, 34] }];
  var GAME = [
    { ct: 69, cl: 41, mhz: 2.9, cw: 22, gt: 67, gw: 55, f: [38, 36], fps: 57 },
    { ct: 84, cl: 46, mhz: 4.2, cw: 38, gt: 76, gw: 105, f: [50, 50], fps: 86 },
    { ct: 88, cl: 52, mhz: 4.6, cw: 54, gt: 80, gw: 115, f: [54, 54], fps: 95 }];
  function profile() { return { fan: 'auto', f1: 30, f2: 30, curve: VENDOR.slice(), gcurve: VENDOR.slice(), linked: true, floor: FLOOR, ramp: 5, tdp: 0 }; }
  var S = {
    page: 'home', mode: 1, prof: [profile(), profile(), profile()], ecoCool: false, maxCool: false, stopAfter: 0, manualLink: true, curveGpu: false,
    light: 1, colours: ['#2E6BFF', '#33A5E6', '#5FCBE0', '#F2ECE6'], level: 100, speed: 3, gran: 2,
    ov: { on: true, always: false, layout: 1, size: 1, spot: 0, shade: 80, priv: true, show: { fps: 1, low: 1, ft: 1, cpu: 1, gpu: 1, fan: 1 } },
    key: 1, suppress: true, hotkeys: true, gpu: 3, ecoBat: false, sync: true, guard: true, gfx: 0, hz: 1, lowHz: false, driver: true, tray: true, pill: true, lightPage: true, autostart: true, poll: 2, autoUpd: true,
    gd: { cpu: 98, fan: 'max', hold: '1 min' }
  };
  var KEYS = {
    eco: { n: 'Eco', m: 'Ctrl+Alt', c: 'E', w: 'eco' }, balanced: { n: 'Balanced', m: 'Ctrl+Alt', c: 'B', w: 'balanced' }, performance: { n: 'Performance', m: 'Ctrl+Alt', c: 'P', w: 'performance' },
    max: { n: 'Max fan', m: 'Ctrl+Alt', c: 'M', w: 'max fan' }, cycle: { n: 'Cycle modes', m: 'Shift', c: 'F11', w: 'cycles' }, bench: { n: 'Benchmark', m: 'Ctrl+Alt', c: 'R', w: 'benchmark' }, overlay: { n: 'Overlay', m: 'Ctrl+Alt', c: 'O', w: 'overlay' }
  };
  function keyText(k) { return !k.c ? '' : (k.m ? k.m + '+' : '') + k.c; }
  function cur() { return S.prof[S.mode]; }
  // live readings
  var L = { ct: 51, gt: 57, cl: 33, gl: 0, mhz: 2.8, gmhz: 0.6, cw: 15, gw: 11, f: [28, 26], amb: 41, trail: [], ring: [], maxAt: 0, coolAt: 0 };
  function now() { return performance.now(); }
  function interp(ys, x) {
    if (x <= TEMPS[0]) { return ys[0]; }
    for (var i = 1; i < TEMPS.length; i++) { if (x <= TEMPS[i]) { return Math.round(ys[i - 1] + (x - TEMPS[i - 1]) / (TEMPS[i] - TEMPS[i - 1]) * (ys[i] - ys[i - 1])); } }
    return ys[ys.length - 1];
  }
  function wanted() {
    var p = cur(), b = (gaming() ? GAME : IDLE)[S.mode].f, hot = Math.max(L.ct, L.gt), a;
    if (p.fan === 'max') { return [CEIL, CEIL]; }
    if (p.fan === 'manual') { return [p.f1, p.f2]; }
    if (p.fan === 'custom') {
      a = p.linked ? [interp(p.curve, hot), interp(p.curve, hot)] : [interp(p.curve, L.ct), interp(p.gcurve, L.gt)];
      return a.map(function (v) { return p.floor > FLOOR ? Math.max(p.floor, v) : v; });
    }
    return S.ecoCool && S.mode === 0 ? [b[0] + 6, b[1] + 6] : b;
  }
  function gaming() { return B.phase === 'Warming' || B.phase === 'Countdown' || B.phase === 'Measuring' || B.phase === 'Finishing'; }
  function step(fast) {
    var g = gaming(), b = (g ? GAME : IDLE)[S.mode], p = cur(), w = wanted(), k = fast || 0.3, i;
    var n = function (a) { return (Math.random() - 0.5) * a; };
    for (i = 0; i < 2; i++) { L.f[i] += Math.sign(w[i] - L.f[i]) * Math.min(fast ? 2 : 5, Math.abs(w[i] - L.f[i])); }
    var cool = ((L.f[0] + L.f[1]) - (b.f[0] + b.f[1])) / 2 * 0.36;
    L.ct = clamp(L.ct + (b.ct + p.tdp * 0.3 - cool - L.ct) * k + n(1.1), 36, 97);
    L.gt = clamp(L.gt + (b.gt + p.tdp * 0.2 + (S.gpu < 3 ? (S.gpu - S.mode) * 2 : 0) - cool - L.gt) * k + n(0.7), 38, 86);
    L.cl = clamp(b.cl + n(9), 3, 99); L.mhz = Math.max(0.8, b.mhz + n(0.4)); L.cw = Math.max(4, b.cw + p.tdp * (g ? 0.6 : 0.2) + n(3));
    L.gw = Math.max(4, b.gw + p.tdp * (g ? 0.4 : 0) + n(g ? 5 : 1.6)); L.gl = g ? 96 + n(4) : 0; L.gmhz = g ? 2.1 + n(0.1) : 0.6;
    if (Math.random() < 0.15) { L.amb = clamp(L.amb + (Math.random() < 0.5 ? -1 : 1), 40, 43); }
    L.trail.push(L.ct); if (L.trail.length > 8) { L.trail.shift(); }
    if (p.fan === 'max') {
      if (S.stopAfter && now() - L.maxAt > S.stopAfter * 60000) { setFan('auto'); }
      if (S.maxCool) { if (L.ct < 60 && L.gt < 60) { L.coolAt = L.coolAt || now(); if (now() - L.coolAt > 120000) { setFan('auto'); } } else { L.coolAt = 0; } }
    }
  }
  function trend() {
    var t = L.trail, h = Math.floor(t.length / 2), a = 0, b = 0, i;
    if (t.length < 4) { return 'steady'; }
    for (i = 0; i < h; i++) { a += t[i]; } for (i = h; i < t.length; i++) { b += t[i]; }
    var d = b / (t.length - h) - a / h;
    return d > 0.8 ? 'rising' : d < -0.8 ? 'falling' : 'steady';
  }
  function setMode(i) { if (i === S.mode) { return; } S.mode = i; L.trail = []; accent(); refresh(); }
  function setFan(f) { var p = cur(); if (f === 'max' && p.fan !== 'max') { L.maxAt = now(); L.coolAt = 0; } p.fan = f; refresh(); }
  function pct(l) { return Math.round(100 * l / CEIL) + '%'; }

  // ------------------------------------------------------------------ controls
  function seg(at, labels, kind, tips, pick) {
    var el = node('<div class="a-seg ' + kind + '" role="group"><i class="p"></i></div>'), pill = el.firstChild, b = [], sel = -1;
    labels.forEach(function (t, i) {
      var n = node('<button type="button" aria-pressed="false">' + esc(t) + '</button>');
      if (tips && tips[i]) { n.title = tips[i]; }
      n.addEventListener('click', function () { if (i !== sel) { me.select(i, true); pick(i); } });
      el.appendChild(n); b.push(n);
    });
    at.appendChild(el);
    var me = {
      el: el, buttons: b,
      place: function () { if (sel < 0) { pill.style.width = 0; return; } pill.style.width = b[sel].offsetWidth + 'px'; pill.style.transform = 'translateX(' + b[sel].offsetLeft + 'px)'; },
      select: function (i, anim) {
        if (i === sel) { return; }
        var first = sel < 0;
        sel = i;
        b.forEach(function (n, k) { n.className = k === i ? 'on' : ''; attr(n, 'aria-pressed', k === i); });
        if (!anim || first) { el.classList.add('still'); me.place(); void pill.offsetWidth; el.classList.remove('still'); } else { me.place(); }
      }
    };
    return me;
  }
  function links(at, labels, cls, tips, pick) {
    var el = node('<div class="a-links ' + (cls || '') + '" role="group"></div>'), line = node('<i class="u"></i>'), b = [], sel = -1;
    labels.forEach(function (t, i) {
      var n = node('<button type="button" aria-pressed="false">' + esc(t) + '</button>');
      if (tips && tips[i]) { n.title = tips[i]; }
      n.addEventListener('click', function () { me.select(i, true); pick(i); });
      el.appendChild(n); b.push(n);
    });
    el.appendChild(line); at.appendChild(el);
    var me = {
      el: el, buttons: b,
      place: function () { line.style.width = b[sel].offsetWidth + 'px'; line.style.transform = 'translateX(' + b[sel].offsetLeft + 'px)'; },
      select: function (i, anim) {
        if (i === sel) { return; }
        sel = i;
        b.forEach(function (n, k) { n.className = k === i ? 'on' : ''; attr(n, 'aria-pressed', k === i); });
        if (!anim) { el.classList.add('still'); me.place(); void line.offsetWidth; el.classList.remove('still'); } else { me.place(); }
      }
    };
    return me;
  }
  function slider(label, min, max, stp, input) {
    var n = node('<input type="range" class="a-sl" min="' + min + '" max="' + max + '" step="' + stp + '" aria-label="' + esc(label) + '">');
    function paint() { n.style.setProperty('--p', (n.value - min) / (max - min)); }
    n.addEventListener('input', function () { paint(); input(+n.value); });
    n.set = function (v) { if (+n.value !== v || !n.style.getPropertyValue('--p')) { n.value = v; paint(); } };
    return n;
  }
  function toggle(label, small, get, set) {
    var n = node('<button type="button" role="switch" class="a-sw' + (small ? ' s' : '') + '" aria-label="' + esc(label) + '"></button>');
    n.sync = function () { attr(n, 'aria-checked', !!get()); };
    n.addEventListener('click', function () { set(!get()); n.sync(); });
    n.sync();
    return n;
  }
  function put(slot, n) { slot.parentNode.replaceChild(n, slot); return n; }
  function link(n, f) { n.addEventListener('click', f); }

  // ------------------------------------------------------------------ the window
  var RING = 'M12 3.5 A8.5 8.5 0 1 0 12 20.5 A8.5 8.5 0 1 0 12 3.5 Z', DOT = 'M12 8.6 A3.4 3.4 0 1 0 12 15.4 A3.4 3.4 0 1 0 12 8.6 Z';
  var FANS = 'M11.00 8.90 C8.00 7.20 7.60 3.20 11.20 2.30 C15.40 1.60 18.60 4.20 18.40 8.00 C16.40 6.90 13.60 7.20 12.60 8.80 C12.10 8.70 11.50 8.70 11.00 8.90 Z M15.18 12.68 C18.16 10.94 21.82 12.59 20.80 16.16 C19.31 20.14 15.45 21.62 12.26 19.54 C14.22 18.36 15.36 15.79 14.47 14.12 C14.81 13.74 15.11 13.22 15.18 12.68 Z M9.82 14.42 C9.84 17.86 6.58 20.21 4.00 17.54 C1.29 14.26 1.95 10.18 5.34 8.46 C5.38 10.74 7.04 13.01 8.93 13.08 C9.09 13.56 9.39 14.08 9.82 14.42 Z';
  var FANDOT = 'M12 10 A2 2 0 1 0 12 14 A2 2 0 1 0 12 10 Z';
  var KBD = 'M2.5 8 A2.5 2.5 0 0 1 5 5.5 H19 A2.5 2.5 0 0 1 21.5 8 V16 A2.5 2.5 0 0 1 19 18.5 H5 A2.5 2.5 0 0 1 2.5 16 Z M6.8 9.9 H6.81 M10.3 9.9 H10.31 M13.7 9.9 H13.71 M17.2 9.9 H17.21 M6.8 14.1 H6.81 M10.3 14.1 H13.7 M17.2 14.1 H17.21';
  var PENCIL = 'M3 17.25V21h3.75L17.81 9.94l-3.75-3.75L3 17.25zM20.71 7.04a1 1 0 0 0 0-1.41l-2.34-2.34a1 1 0 0 0-1.41 0l-1.83 1.83 3.75 3.75 1.83-1.83z', TICK = 'M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z';
  var LEFT = 'M15 5 L8 12 L15 19', RIGHT = 'M9 5 L16 12 L9 19';
  function gear() {
    var s = '', st = 2 * Math.PI / 8;
    for (var i = 0; i < 8; i++) { [[.06, 10], [.44, 10], [.56, 7.6], [.94, 7.6]].forEach(function (a, k) { var t = (i + a[0]) * st; s += (i + k ? 'L' : 'M') + (12 + a[1] * Math.cos(t)).toFixed(2) + ' ' + (12 + a[1] * Math.sin(t)).toFixed(2) + ' '; }); }
    return s + 'Z M8.6 12 A3.4 3.4 0 1 0 15.4 12 A3.4 3.4 0 1 0 8.6 12 Z';
  }
  var NAV = [
    ['home', 'Home', ico(P(RING) + F(DOT))], ['fans', 'Fans', ico(F(FANS) + F(FANDOT))], ['keyboard', 'Keyboard', ico(P(KBD))],
    ['bench', 'Benchmark', ico(P('M4.2 17.5 A8.5 8.5 0 1 1 19.8 17.5 M12 13.5 L16.2 9.3') + F('M12 12 A1.5 1.5 0 1 0 12 15 A1.5 1.5 0 1 0 12 12 Z'))],
    ['overlay', 'Overlay', ico(F('M12 2.6 L21.8 8.6 L12 14.6 L2.2 8.6 Z') + P('M3.2 14.4 L12 19.5 L20.8 14.4'))], ['settings', 'Settings', ico(F(gear()))]];
  var box = node('<div class="app-box"><div class="app-win" role="group" aria-label="Ohman, a working copy with made-up readings">' +
    '<div class="a-rail"><i class="a-railpill"></i><button type="button" class="a-mark" aria-label="Home"><i></i></button><div class="a-nav"></div><div class="a-nav b"></div></div>' +
    '<div class="a-toast" role="status"></div></div></div>');
  var win = box.firstChild, rail = win.firstChild, pill = rail.firstChild, toastEl = win.lastChild, navs = {}, pages = {}, size = [460, 541], scale = 1, narrow = false, closed = false;
  NAV.forEach(function (n) {
    var b = node('<button type="button" title="' + n[1] + '" aria-label="' + n[1] + '">' + n[2] + '</button>');
    b.addEventListener('click', function () { go(n[0]); });
    rail.querySelector(n[0] === 'settings' ? '.a-nav.b' : '.a-nav').appendChild(b); navs[n[0]] = b;
  });
  link(rail.querySelector('.a-mark'), function () { go('home'); });
  function page(name, html, cls) {
    var p = node('<div class="a-page ' + (cls || '') + '">' + html + '</div>');
    win.insertBefore(p, toastEl); pages[name] = { el: p, r: refs(p) };
    return pages[name].r;
  }
  function accent() {
    [win, float].forEach(function (n) { n.style.setProperty('--ac', ACC[S.mode]); n.style.setProperty('--ac-lt', LT[S.mode]); n.style.setProperty('--ac-dk', DK[S.mode]); });
  }
  function resize(w, h, anim) {
    var grow = h * w > size[0] * size[1];
    if (w === size[0] && h === size[1] && anim) { return; }
    [box, win].forEach(function (n) { n.classList.remove('move-grow', 'move-shrink'); if (anim && !REDUCED) { n.classList.add(grow ? 'move-grow' : 'move-shrink'); } });
    size = [w, h];
    win.style.width = w + 'px'; win.style.height = h + 'px';
    win.style.transform = scale === 1 ? '' : 'scale(' + scale + ')';
    box.style.width = Math.round(w * scale * 100) / 100 + 'px'; box.style.height = Math.round(h * scale * 100) / 100 + 'px';
    placePill(anim);
  }
  function placePill(anim) {
    var y = S.page === 'settings' ? size[1] - 20 - 2 - 42 : navs[S.page].offsetTop + 49;
    if (!anim) { pill.classList.add('still'); }
    pill.style.transform = 'translateY(' + y + 'px)';
    if (!anim) { void pill.offsetWidth; pill.classList.remove('still'); }
  }
  function measure(anim) {
    if (closed) { return; }
    var el = pages[S.page].el;
    resize(S.page === 'keyboard' && !narrow ? 700 : 460, Math.round(el.offsetHeight + (el.lag || 0)), anim);
  }
  function fit() {
    var room = host.clientWidth, was = scale + '|' + narrow;
    narrow = room < 640; scale = Math.min(1, room / 460);
    if (!narrow && room < 700) { narrow = true; }
    win.classList.toggle('narrow', narrow); granSeg.place();
    if (was !== scale + '|' + narrow || !box.style.width) { pages.keyboard.el.classList.toggle('wide', !narrow); layKeys(); measure(false); placeFloat(); }
  }
  function go(name) {
    if (name === S.page) { return; }
    var old = pages[S.page].el, next = pages[name].el;
    navs[S.page].className = ''; navs[name].className = 'on'; attr(navs[S.page], 'aria-current', false); attr(navs[name], 'aria-current', 'page');
    stopListening();
    S.page = name;
    Object.keys(pages).forEach(function (k) { pages[k].el.classList.remove('in', 'out', 'on'); });
    if (!REDUCED) { old.classList.add('out'); setTimeout(function () { old.classList.remove('out'); }, 130); next.classList.add('in'); }
    next.classList.add('on');
    refresh(); measure(true);
  }
  var toastT;
  function toast(s) { toastEl.textContent = s; toastEl.classList.add('on'); clearTimeout(toastT); toastT = setTimeout(function () { toastEl.classList.remove('on'); }, 1900); }
  function onlyReal() { toast('That one needs the real app'); }

  // ------------------------------------------------------------------ home
  var H, homeSeg, homeFans, slPower;
  function buildHome() {
    var big = function (id, unit, cls, cap) { return '<div><div class="a-big"><span data-r="' + id + '">--</span><u class="' + cls + '">' + unit + '</u></div><div class="a-cap" data-r="' + id + 'c">' + cap + '</div></div>'; };
    H = page('home', '<div class="a-head"><span class="a-title" data-r="title"></span><span class="a-mono" data-r="status"></span></div>' +
      '<div class="a-quad">' + big('ct', '°C', 'd', 'CPU') + big('gt', '°C', 'd', 'GPU') + big('f1', ' rpm', '', 'CPU fan') + big('f2', ' rpm', '', 'GPU fan') + '</div>' +
      '<div style="margin-top:24px" data-r="seg"></div>' +
      '<div class="a-row" style="margin-top:24px"><span class="a-lab">Fans</span><i data-r="fans"></i></div>' +
      '<div class="a-slrow"><span class="a-lab" title="What OMEN Gaming Hub calls Smart Performance Gain: a bigger shared CPU + GPU power budget">Power gain</span><i data-r="power"></i><span class="a-val" style="width:46px" data-r="powerv"></span></div>' +
      '<button type="button" class="a-light" data-r="light"><span><span class="a-lab">Lighting</span><span class="a-cap" data-r="lightsub"></span></span><span class="a-kbdmini" data-r="mini"></span><b>→</b></button>' +
      '<div class="a-foot" style="margin-top:26px"><span class="a-mono"><i class="a-dot"></i>Transcend 14 · 2 fans</span><span class="a-mono">AC · 100%</span></div>');
    homeSeg = seg(H.seg, MODES, '', MODETIP, setMode);
    var f = document.createElement('div'); put(H.fans, f);
    homeFans = links(f, ['Auto', 'Max', 'Manual'], '', ['This model\'s own curve', 'Both fans at full speed', 'Your own levels or curve, on the Fans page'], function (i) {
      if (i < 2) { setFan(i ? 'max' : 'auto'); return; }
      if (cur().fan === 'auto' || cur().fan === 'max') { cur().fan = 'manual'; }
      go('fans');
    });
    slPower = put(H.power, slider('Power gain', 0, 15, 5, function (v) { cur().tdp = v; txt(H.powerv, '+' + v + ' W'); }));
    link(H.light, function () { go('keyboard'); });
    H.light.addEventListener('pointerenter', function () { miniLive = true; }); H.light.addEventListener('pointerleave', function () { miniLive = false; });
  }
  function lightName() { return ['Off', 'Static · 4 zones', 'Breathe · 4 zones', 'Cycle · 4 zones', 'Wave · 4 zones', 'Windows Dynamic Lighting'][S.light]; }
  function tint(t) { return t >= 98 ? 'var(--danger)' : t >= 88 ? 'var(--warn)' : ''; }
  function drawHome() {
    var p = cur(), g = S.gpu === 3 ? S.mode : S.gpu;
    txt(H.title, MODES[S.mode]); txt(H.status, 'GPU ' + GPUW[g] + ' · ambient ' + L.amb + '°');
    txt(H.ct, r0(L.ct)); txt(H.gt, r0(L.gt)); H.ct.style.color = tint(L.ct); H.gt.style.color = tint(L.gt);
    txt(H.f1, r0(L.f[0] * 100)); txt(H.f2, r0(L.f[1] * 100));
    txt(H.ctc, 'CPU · ' + r0(L.cl) + '% · ' + r1(L.mhz) + ' GHz · ' + r0(L.cw) + ' W'); txt(H.gtc, 'GPU · ' + r0(L.gl) + '% · ' + r0(L.gw) + ' W');
    homeSeg.select(S.mode, true);
    if (homeFans.buttons[2].textContent !== (p.fan === 'custom' ? 'Curve' : 'Manual')) { homeFans.buttons[2].textContent = p.fan === 'custom' ? 'Curve' : 'Manual'; homeFans.place(); }
    homeFans.select(p.fan === 'auto' ? 0 : p.fan === 'max' ? 1 : 2, true);
    slPower.set(p.tdp); txt(H.powerv, '+' + p.tdp + ' W'); txt(H.lightsub, lightName()); show(H.light, S.lightPage);
  }

  // ------------------------------------------------------------------ fans
  var FA, fanSeg, whichSeg, stopSeg, slFloor, slRamp, slF1, slF2, tg = {}, curve = {}, FANMODES = ['auto', 'max', 'custom', 'manual'];
  function buildFans() {
    var big = function (id, unit, cls, cap) { return '<div><div class="a-big"><span data-r="' + id + '">--</span><u class="' + cls + '">' + unit + '</u></div><div class="a-cap" data-r="' + id + 'c">' + cap + '</div></div>'; };
    var row = function (label, slot, tip) { return '<div class="a-row" style="margin-top:20px"><span class="a-lab"' + (tip ? ' title="' + tip + '"' : '') + '>' + label + '</span><i data-r="' + slot + '"></i></div>'; };
    var sl = function (label, slot, tip) { return '<div class="a-slrow"><span class="a-lab"' + (tip ? ' title="' + tip + '"' : '') + '>' + label + '</span><i data-r="' + slot + '"></i><span class="a-val" data-r="' + slot + 'v"></span></div>'; };
    FA = page('fans', '<div class="a-head"><span class="a-title">Fans</span><span class="a-mono" data-r="status"></span></div><div style="margin-top:24px" data-r="seg"></div>' +
      '<div data-r="curveb" style="margin-top:24px"><div class="a-row"><span class="a-row" style="gap:14px"><span class="a-lab" data-r="ctitle"></span><span data-r="which"></span></span><span class="a-mono" style="font-size:11.5px;color:var(--desc)" data-r="chint"></span></div><svg class="a-curve" data-r="svg" viewBox="0 0 350 240"></svg></div>' +
      '<div class="a-quad" data-r="maxb">' + big('m1', ' rpm', '', 'CPU fan') + big('m2', ' rpm', '', 'GPU fan') + big('mt', '°C', 'd', 'CPU') + big('mm', ' min', '', 'Running at max') + '</div>' +
      '<div class="a-quad" data-r="manb" style="margin-bottom:-18px">' + big('p1', '%', 'd', 'CPU fan') + big('p2', '%', 'd', 'GPU fan') + '</div>' +
      '<div data-r="oauto" class="a-row" style="margin-top:24px"><span class="a-lab">Cooler fans in Eco</span><i data-r="eco"></i></div>' +
      '<div data-r="ocurve" style="margin-top:4px">' + row('Link GPU fan to CPU curve', 'link', 'On: one curve, both fans follow the hotter chip. Off: a curve per fan.') + sl('Floor', 'floor', 'The lowest speed the curve may hold, whatever the temperature') + sl('Ramp delay', 'ramp', 'How long the curve has to want the fans before they start, and how gently they climb after') + '</div>' +
      '<div data-r="omax" style="margin-top:4px"><div class="a-row" style="margin-top:20px"><div><div class="a-lab">Back to Auto when cool</div><div class="a-cap" style="margin-top:3px">Below 60° for 2 minutes</div></div><i data-r="cool"></i></div>' + row('Stop after', 'stop') + '</div>' +
      '<div data-r="oman" style="margin-top:4px">' + sl('CPU fan', 'f1') + sl('GPU fan', 'f2') + row('Move both together', 'both') +
      '<div class="a-cap" style="margin-top:20px;color:var(--hex);font-size:11.5px;white-space:nowrap;letter-spacing:-.15px"><i class="a-dot" style="background:var(--warn)"></i>Ohman forces max fan when the CPU stays above 98° for a minute</div></div>' +
      '<div class="a-foot"><span class="a-mono" data-r="applied"></span><span class="a-mono" data-r="right"></span><button type="button" class="a-link" data-r="act"></button></div>');
    fanSeg = seg(FA.seg, ['Auto', 'Max', 'Curve', 'Manual'], '', null, function (i) { setFan(FANMODES[i]); measure(true); });
    whichSeg = links(FA.which, ['CPU', 'GPU'], '', null, function (i) { S.curveGpu = !!i; refresh(); }); whichSeg.el.style.gap = '12px';
    tg.eco = put(FA.eco, toggle('Cooler fans in Eco', 0, function () { return S.ecoCool; }, function (v) { S.ecoCool = v; }));
    tg.link = put(FA.link, toggle('Link GPU fan to CPU curve', 0, function () { return cur().linked; }, function (v) { var p = cur(); p.linked = v; if (!v) { p.gcurve = p.curve.slice(); } else { S.curveGpu = false; } refresh(); }));
    slFloor = put(FA.floor, slider('Floor', FLOOR, 45, 1, function (v) { cur().floor = v; refresh(); }));
    slRamp = put(FA.ramp, slider('Ramp delay', 1, 10, 1, function (v) { cur().ramp = v; txt(FA.rampv, v + ' s'); }));
    tg.cool = put(FA.cool, toggle('Back to Auto when cool', 0, function () { return S.maxCool; }, function (v) { S.maxCool = v; L.coolAt = 0; }));
    var st = document.createElement('div'); put(FA.stop, st);
    stopSeg = seg(st, ['15m', '30m', '60m', 'Never'], 'r', null, function (i) { S.stopAfter = [15, 30, 60, 0][i]; L.maxAt = now(); refresh(); });
    var both = function (a) { return function (v) { var p = cur(); if (S.manualLink) { var d = v - p[a]; p.f1 = clamp(p.f1 + d, FLOOR, CEIL); p.f2 = clamp(p.f2 + d, FLOOR, CEIL); } p[a] = v; refresh(); }; };
    slF1 = put(FA.f1, slider('CPU fan', FLOOR, CEIL, 1, both('f1'))); slF2 = put(FA.f2, slider('GPU fan', FLOOR, CEIL, 1, both('f2')));
    tg.both = put(FA.both, toggle('Move both together', 0, function () { return S.manualLink; }, function (v) { S.manualLink = v; }));
    link(FA.act, function () {
      var p = cur();
      if (p.fan === 'auto') { p.curve = VENDOR.slice(); p.fan = 'custom'; refresh(); measure(true); } else { if (S.curveGpu && !p.linked) { p.gcurve = VENDOR.slice(); } else { p.curve = VENDOR.slice(); } refresh(); }
    });
    buildCurve();
  }
  var X0 = 30, X1 = 343, PT = 20, PH = 196;
  function cx(t) { return X0 + (t - 30) / 60 * (X1 - X0); }
  function cy(l) { return PT + PH * (1 - l / CEIL); }
  function buildCurve() {
    var g = '', i;
    [100, 75, 50, 25, 0].forEach(function (p) { var y = Math.round(cy(CEIL * p / 100)) + 0.5; g += '<path d="M30 ' + y + 'H343" stroke="#292623"/><text x="22" y="' + (clamp(y - 6.5, PT, PT + PH - 13) + 10.2) + '" font-size="10" text-anchor="end" fill="#847F7B">' + p + '</text>'; });
    TEMPS.forEach(function (t, k) { var x = Math.round(cx(t)) + 0.5; g += '<path d="M' + x + ' 20V216" stroke="#211D1A"/><text x="' + (k === 0 ? X0 : k === 6 ? X1 : x) + '" y="236.5" font-size="10.5" text-anchor="' + (k === 0 ? 'start' : k === 6 ? 'end' : 'middle') + '" fill="#847F7B">' + t + '°</text>'; });
    g += '<path data-c="area" fill="var(--ac)" fill-opacity=".12"/><path data-c="line" fill="none" stroke="var(--ac)" stroke-width="2.5" stroke-linejoin="round" stroke-linecap="round"/><path data-c="floor" fill="none" stroke="var(--ac)" stroke-opacity=".56" stroke-dasharray="4 3"/><g data-c="hs">';
    for (i = 0; i < 7; i++) { g += '<g class="hd" tabindex="0" role="slider" aria-valuemin="0" aria-valuemax="100" aria-label="Fan speed at ' + TEMPS[i] + '°"><rect x="' + (cx(TEMPS[i]) - 22) + '" y="8" width="44" height="222" fill="transparent"/><circle class="h" cx="' + cx(TEMPS[i]) + '" r="4.5"/></g>'; }
    g += '</g><g data-c="live" style="pointer-events:none"><path data-c="lv" stroke="#847F7B" stroke-dasharray="3 4"/><circle class="halo" data-c="halo" r="5"/><circle data-c="ld" r="4" fill="var(--ac)" stroke="#FCFAF9" stroke-width="2"/><rect data-c="lb" y="0" height="16" rx="5" fill="#312D2A"/><text data-c="lt" y="11.6" font-size="10" text-anchor="middle" fill="#EDEAE8"></text></g>';
    FA.svg.innerHTML = g;
    var l = FA.svg.querySelectorAll('[data-c]'); for (i = 0; i < l.length; i++) { curve[l[i].getAttribute('data-c')] = l[i]; }
    curve.h = [].slice.call(FA.svg.querySelectorAll('.hd'));
    var drag = -1;
    function legal(v) { v = clamp(v, 0, CEIL); return v * 2 < FLOOR ? 0 : Math.max(FLOOR, v); }
    function move(i, lvl, all) {
      var c = levels(), k, d;
      lvl = legal(lvl);
      if (lvl === c[i]) { return; }
      if (all) { d = lvl - c[i]; for (k = 0; k < 7; k++) { c[k] = legal(c[k] + d); } }
      else { c[i] = lvl; for (k = i + 1; k < 7; k++) { if (c[k] < lvl) { c[k] = lvl; } } for (k = i - 1; k >= 0; k--) { if (c[k] > lvl) { c[k] = lvl; } } }
      refresh();
    }
    function at(e) { var r = FA.svg.getBoundingClientRect(); return Math.round((1 - ((e.clientY - r.top) * 240 / r.height - PT) / PH) * CEIL); }
    curve.h.forEach(function (n, i) {
      n.addEventListener('pointerdown', function (e) { if (cur().fan !== 'custom' || e.button) { return; } drag = i; n.setPointerCapture(e.pointerId); n.lastChild.setAttribute('r', 6); move(i, at(e), e.shiftKey); e.preventDefault(); });
      n.addEventListener('pointermove', function (e) { if (drag === i) { move(i, at(e), e.shiftKey); } });
      var up = function () { drag = -1; n.lastChild.setAttribute('r', 4.5); };
      n.addEventListener('pointerup', up); n.addEventListener('pointercancel', up);
      n.addEventListener('pointerenter', function () { n.lastChild.setAttribute('r', 6); }); n.addEventListener('pointerleave', function () { if (drag !== i) { n.lastChild.setAttribute('r', 4.5); } });
      n.addEventListener('keydown', function (e) { var d = e.key === 'ArrowUp' || e.key === 'ArrowRight' ? 1 : e.key === 'ArrowDown' || e.key === 'ArrowLeft' ? -1 : 0; if (d && cur().fan === 'custom') { e.preventDefault(); var v = levels()[i]; move(i, d < 0 && v === FLOOR ? 0 : d > 0 && v === 0 ? FLOOR : v + d, e.shiftKey); } });
    });
  }
  function levels() { var p = cur(); return p.fan === 'auto' ? VENDOR : S.curveGpu && !p.linked ? p.gcurve : p.curve; }
  function drawFans() {
    var p = cur(), f = p.fan, c = levels(), lv = f === 'auto' || f === 'custom', i;
    txt(FA.status, r0(L.f[0] * 100) + ' / ' + r0(L.f[1] * 100) + ' rpm · ' + pct(Math.max(L.f[0], L.f[1])));
    fanSeg.select(FANMODES.indexOf(f), true);
    show(FA.curveb, lv); show(FA.maxb, f === 'max'); show(FA.manb, f === 'manual'); show(FA.oauto, f === 'auto'); show(FA.ocurve, f === 'custom'); show(FA.omax, f === 'max'); show(FA.oman, f === 'manual');
    show(FA.act, lv); show(FA.right, !lv); txt(FA.act, f === 'auto' ? 'Edit as curve' : 'Reset curve');
    txt(FA.applied, f === 'max' ? 'Loud · ambient ' + L.amb + '°' : 'Applied to ' + MODES[S.mode]);
    txt(FA.right, f === 'max' ? (KEYS.max.c ? keyText(KEYS.max) + ' toggles' : '') : 'CPU ' + r0(L.ct) + '° · GPU ' + r0(L.gt) + '°');
    Object.keys(tg).forEach(function (k) { tg[k].sync(); });
    if (lv) {
      txt(FA.ctitle, f === 'auto' ? 'This model\'s curve' : p.linked ? 'CPU curve' : 'Fan curve'); show(FA.which, f === 'custom' && !p.linked); whichSeg.select(S.curveGpu ? 1 : 0, true);
      txt(FA.chint, f === 'auto' ? 'read-only' : p.linked ? 'drag a point · shift-drag moves all' : 'shift-drag moves all');
      var d = c.map(function (l, k) { return cx(TEMPS[k]).toFixed(1) + ' ' + cy(l).toFixed(1); });
      attr(curve.line, 'd', 'M' + d.join('L')); attr(curve.area, 'd', 'M30 216L' + d.join('L') + 'L343 216Z');
      attr(curve.floor, 'd', f === 'custom' && p.floor > FLOOR ? 'M30 ' + (Math.round(cy(p.floor)) + 0.5) + 'H343' : 'M0 0');
      curve.hs.style.display = f === 'custom' ? '' : 'none';
      for (i = 0; i < 7; i++) { attr(curve.h[i].lastChild, 'cy', cy(c[i]).toFixed(1)); attr(curve.h[i], 'aria-valuenow', Math.round(100 * c[i] / CEIL)); }
      var g = f === 'custom' && !p.linked && S.curveGpu, t = f === 'custom' && p.linked ? Math.max(L.ct, L.gt) : g ? L.gt : L.ct, l = L.f[g ? 1 : 0], x = Math.round(cx(clamp(t, 30, 90))) + 0.5, y = cy(l);
      var s = r0(t) + '° → ' + pct(l), w = s.length * 6 + 14, bx = clamp(x - w / 2, X0, X1 - w);
      attr(curve.lv, 'd', 'M' + x + ' 20V216');
      [curve.ld, curve.halo].forEach(function (n) { attr(n, 'cx', x); attr(n, 'cy', y.toFixed(1)); });
      attr(curve.lb, 'x', bx); attr(curve.lb, 'width', w); attr(curve.lt, 'x', bx + w / 2); txt(curve.lt, s);
      slFloor.set(p.floor); txt(FA.floorv, p.floor <= FLOOR ? 'off' : pct(p.floor)); slRamp.set(p.ramp); txt(FA.rampv, p.ramp + ' s');
    }
    if (f === 'max') {
      txt(FA.m1, r0(L.f[0] * 100)); txt(FA.m2, r0(L.f[1] * 100)); txt(FA.m1c, 'CPU fan · ' + pct(L.f[0])); txt(FA.m2c, 'GPU fan · ' + pct(L.f[1])); txt(FA.mt, r0(L.ct)); txt(FA.mtc, 'CPU · ' + trend());
      var m = (now() - L.maxAt) / 60000;
      txt(FA.mm, S.stopAfter ? r0(Math.ceil(Math.max(0, S.stopAfter - m))) : r0(Math.floor(m))); txt(FA.mmc, S.stopAfter ? 'Until it stops' : 'Running at max');
      stopSeg.select([15, 30, 60, 0].indexOf(S.stopAfter), true);
    }
    if (f === 'manual') {
      txt(FA.p1, pct(p.f1).slice(0, -1)); txt(FA.p2, pct(p.f2).slice(0, -1)); txt(FA.p1c, p.f1 * 100 + ' rpm · CPU fan'); txt(FA.p2c, p.f2 * 100 + ' rpm · GPU fan');
      slF1.set(p.f1); slF2.set(p.f2); txt(FA.f1v, pct(p.f1)); txt(FA.f2v, pct(p.f2));
    }
  }

  // ------------------------------------------------------------------ keyboard
  var LAY = [], K, kbdTabs, granSeg, selected = {}, miniKeys = [], bigKeys = [], miniLive = false, phase = 0, frame = null, slLevel, slLevel2, slSpeed, hue, shade;
  [['Esc', 'F1', 'F2', 'F3', 'F4', 'F5', 'F6', 'F7', 'F8', 'F9', 'F10', 'F11', 'F12', 'Del'], ['`', '1', '2', '3', '4', '5', '6', '7', '8', '9', '0', '-', '=', '⌫:2.2'], ['Tab:1.5', 'Q', 'W', 'E', 'R', 'T', 'Y', 'U', 'I', 'O', 'P', '[', ']', '\\:1.7'],
    ['Caps:1.8', 'A', 'S', 'D', 'F', 'G', 'H', 'J', 'K', 'L', ';', '\'', 'Enter:2.4'], ['Shift:2.3', 'Z', 'X', 'C', 'V', 'B', 'N', 'M', ',', '.', '/', 'Shift:2.9'], ['Ctrl', 'Fn', 'Win', 'Alt', ' :6.4', 'Alt', 'Ctrl', '◀', '▲▼', '▶']].forEach(function (row, y) {
    var x = 0;
    row.forEach(function (s) {
      var c = s.lastIndexOf(':'), w = c > 0 ? +s.slice(c + 1) : 1, t = c > 0 ? s.slice(0, c) : s, mid = x + w / 2;
      LAY.push({ t: t, x: x, y: y, w: w, z: 'WASD'.indexOf(t) >= 0 && t.length === 1 ? 3 : mid < 5.9 ? 2 : mid < (y === 5 ? 11.4 : 13.25) ? 1 : 0 }); x += w;
    });
  });
  var UNITS = 15.4, ZN = ['right', 'middle', 'left', 'wasd'];
  function rgb(h) { return [parseInt(h.slice(1, 3), 16), parseInt(h.slice(3, 5), 16), parseInt(h.slice(5, 7), 16)]; }
  function hex(c) { return '#' + c.map(function (v) { return ('0' + Math.round(v).toString(16)).slice(-2); }).join(''); }
  function hsl(h, s, l) { var f = function (n) { var k = (n + h / 30) % 12, a = s * Math.min(l, 1 - l); return 255 * (l - a * Math.max(-1, Math.min(k - 3, 9 - k, 1))); }; return [f(0), f(8), f(4)]; }
  function hueOf(c) { var m = Math.max(c[0], c[1], c[2]), n = Math.min(c[0], c[1], c[2]), d = m - n; if (!d) { return 0; } var h = m === c[0] ? (c[1] - c[2]) / d % 6 : m === c[1] ? (c[2] - c[0]) / d + 2 : (c[0] - c[1]) / d + 4; return (h * 60 + 360) % 360; }
  function mix(a, b, t) { t = clamp(t, 0, 1); return a.map(function (v, i) { return v + (b[i] - v) * t; }); }
  function zones() {
    var base = S.colours.map(rgb), h, k;
    if (S.light === 2) { k = 0.15 + 0.85 * (0.5 + 0.5 * Math.sin(phase * 1.6)); return base.map(function (c) { return c.map(function (v) { return v * k; }); }); }
    if (S.light === 3) { h = hsl((phase * 25) % 360, 1, 0.5); return [h, h, h, h]; }
    if (S.light === 4) { return [2, 1, 0, 0].map(function (p) { return hsl(((phase * 25 - p * 70) % 360 + 360) % 360, 1, 0.5); }); }
    return base;
  }
  function keyColour(k, z) {
    if (S.light > 1 && k.z !== 3) { var t = (k.x + k.w / 2) / UNITS * 3 - 0.5, i = Math.floor(t), o = [2, 1, 0]; return mix(z[o[clamp(i, 0, 2)]], z[o[clamp(i + 1, 0, 2)]], t - i); }
    return z[k.z];
  }
  function paintKeys(list, mini) {
    var lit = S.light > 0 && S.light < 5, z = zones(), lv = 0.35 + 0.65 * S.level / 100, any = !mini && hoverZone !== null;
    LAY.forEach(function (k, i) {
      var c = lit ? keyColour(k, z).map(function (v) { return v * lv; }) : mini ? [43, 40, 38] : [31, 28, 26], n = list[i], out = any && k.z !== hoverZone && S.gran !== 3 && !selected[k.z];
      if (mini) { n.style.fill = hex(c); return; }
      var dark = lit && (0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]) / 255 > 0.62, leg = lit ? (dark ? 'rgba(0,0,0,' + (out ? .22 : .5) + ')' : 'rgba(255,255,255,' + (out ? .36 : .8) + ')') : S.light === 5 ? '#A29D99' : '#847F7B';
      if (out) { c = mix([22, 19, 17], c, 0.32); }
      n.style.backgroundColor = hex(c); if (n.leg !== leg) { n.leg = leg; n.style.color = leg; }
      var cl = selected[k.z] ? 'sel' : any && !out ? 'hov' : ''; if (n.className !== cl) { n.className = cl; }
    });
  }
  function layKeys() {
    var w = narrow ? 350 : 590, u = (w + 5) / UNITS, pitch = narrow ? 34 : 39;
    K.map.style.height = 6 * pitch - 5 + 'px';
    LAY.forEach(function (k, i) { var s = bigKeys[i].style; s.left = k.x * u + 'px'; s.top = k.y * pitch + 'px'; s.width = k.w * u - 5 + 'px'; s.height = pitch - 5 + 'px'; });
  }
  var hoverZone = null;
  function strip(cells, colour, pick) {
    var n = node('<div class="a-strip" role="group"></div>'), i, down = false, mark = node('<b hidden></b>');
    for (i = 0; i < cells; i++) { n.appendChild(document.createElement('i')); } n.appendChild(mark);
    function at(e) { var r = n.getBoundingClientRect(); pick(colour(clamp(Math.floor((e.clientX - r.left) / r.width * cells), 0, cells - 1))); }
    n.addEventListener('pointerdown', function (e) { down = true; n.setPointerCapture(e.pointerId); at(e); e.preventDefault(); });
    n.addEventListener('pointermove', function (e) { if (down) { at(e); } });
    n.addEventListener('pointerup', function () { down = false; }); n.addEventListener('pointercancel', function () { down = false; });
    n.draw = function (c) {
      var best = -1, bd = 1201;
      for (var j = 0; j < cells; j++) { var q = colour(j); n.children[j].style.background = hex(q); if (c) { var d = Math.pow(q[0] - c[0], 2) + Math.pow(q[1] - c[1], 2) + Math.pow(q[2] - c[2], 2); if (d < bd) { bd = d; best = j; } } }
      show(mark, best >= 0); mark.style.left = best * 100 / cells + '%'; mark.style.width = 100 / cells + '%';
    };
    return n;
  }
  function selZones() { return [2, 1, 0, 3].filter(function (z) { return selected[z]; }); }
  function oneColour() { var z = selZones(); return z.length && z.every(function (i) { return S.colours[i].toLowerCase() === S.colours[z[0]].toLowerCase(); }) ? rgb(S.colours[z[0]]) : null; }
  function paintSel(c) { if (!selZones().length) { selected = { 0: 1, 1: 1, 2: 1, 3: 1 }; } selZones().forEach(function (z) { S.colours[z] = hex(c); }); refresh(); }
  function buildKeyboard() {
    var sun = ico('<circle cx="12" cy="12" r="4.2"/><path d="M12 2.5v2.4M12 19.1v2.4M2.5 12h2.4M19.1 12h2.4M5.3 5.3 7 7M17 17l1.7 1.7M5.3 18.7 7 17M17 7l1.7-1.7"/>', 1.8), pal = ico(P('M12 3a9 9 0 0 0 0 18c1.6 0 2.1-1 1.6-2.2-.6-1.6.3-2.8 2-2.8h2.2c1.9 0 3.2-1.3 3.2-3.6C21 7 17 3 12 3Z M8 10.5h.01M11.5 7.6h.01M15.8 9h.01M7.7 14.6h.01'), 1.8);
    K = page('keyboard', '<div class="a-head"><span class="a-title">Keyboard</span><span class="a-mono" data-r="status"></span></div><div data-r="tabs"></div>' +
      '<div class="a-row" data-r="select" style="margin-top:22px"><span class="a-row" style="gap:10px;font-size:13px;color:var(--seg)">Select<span data-r="gran"></span></span><span class="a-mono" style="color:var(--desc)" data-r="sel"></span></div>' +
      '<div class="a-kbd" data-r="map"></div><div class="a-edit"><div class="a-pick" data-r="pick"><div style="align-self:center"><div class="a-hexrow" title="Colour">' + pal + '<div class="a-hexbox"><i data-r="chip"></i><em>#</em><input data-r="hex" maxlength="6" spellcheck="false" autocomplete="off" aria-label="Colour, hex"></div></div>' +
      '<div class="a-hexrow" data-r="lv1" title="Brightness" style="height:26px;margin-top:6px">' + sun + '<i data-r="level"></i><span class="a-mono" style="width:34px;text-align:right;font-size:11.5px;color:var(--hex)" data-r="levelv"></span></div></div><div><i data-r="hue"></i><i data-r="shade"></i></div></div>' +
      '<div class="a-two" data-r="fx"><div class="a-row"><span class="a-lab">Speed</span><i data-r="speed"></i><span class="a-val" data-r="speedv"></span></div><div class="a-row"><span class="a-lab">Brightness</span><i data-r="level2"></i><span class="a-val" data-r="level2v"></span></div></div>' +
      '<div data-r="info"><div style="font-size:13px;color:var(--sub)" data-r="infot"></div><button type="button" class="a-link" style="font-size:13px;margin-top:10px" data-r="win">Open Windows lighting settings</button></div></div>', 'wide');
    kbdTabs = links(K.tabs, ['Off', 'Static', 'Breathe', 'Cycle', 'Wave', 'Windows'], 't', [null, null, 'The zone colours pulse', 'Every zone through the spectrum together', 'The spectrum runs across the board'], function (i) { S.light = i; if (i !== 1 && i !== 2) { selected = {}; hoverZone = null; } refresh(); measure(true); });
    granSeg = seg(K.gran, ['Key', 'Row', 'Zone', 'All'], 'r', null, function (i) { S.gran = i; selected = {}; refresh(); });
    [0, 1].forEach(function (i) { granSeg.buttons[i].disabled = true; granSeg.buttons[i].title = 'This keyboard lights in zones, not per key'; });
    var mini = '';
    LAY.forEach(function (k) {
      var n = document.createElement('span'); n.textContent = k.t; K.map.appendChild(n); bigKeys.push(n);
      mini += '<rect x="' + (k.x * 146.5 / UNITS).toFixed(2) + '" y="' + k.y * 9.5 + '" width="' + (k.w * 146.5 / UNITS - 1.5).toFixed(2) + '" height="8" rx="2"/>';
    });
    H.mini.innerHTML = '<svg width="145" height="55.5" viewBox="0 0 145 55.5" aria-hidden="true">' + mini + '</svg>'; miniKeys = [].slice.call(H.mini.firstChild.children);
    function zoneAt(e) {
      var r = K.map.getBoundingClientRect(), s = (narrow ? 350 : 590) / r.width, x = (e.clientX - r.left) * s, y = (e.clientY - r.top) * s, u = ((narrow ? 350 : 590) + 5) / UNITS, p = narrow ? 34 : 39, best = null, bd = 122;
      LAY.forEach(function (k) { var dx = Math.max(k.x * u - x, 0, x - (k.x + k.w) * u + 5), dy = Math.max(k.y * p - y, 0, y - (k.y + 1) * p + 5), d = dx * dx + dy * dy; if (d < bd) { bd = d; best = k; } });
      return best ? best.z : null;
    }
    K.map.addEventListener('pointermove', function (e) { if (e.pointerType === 'touch' || S.light < 1 || S.light > 2) { return; } var z = zoneAt(e); if (z !== hoverZone) { hoverZone = z; paintKeys(bigKeys); } });
    K.map.addEventListener('pointerleave', function () { if (hoverZone !== null) { hoverZone = null; paintKeys(bigKeys); } });
    K.map.addEventListener('click', function (e) { var z = zoneAt(e); if (z === null || S.light < 1 || S.light > 2) { return; } if (S.gran === 3) { selected = { 0: 1, 1: 1, 2: 1, 3: 1 }; } else { if (!e.ctrlKey && !e.metaKey) { selected = {}; } selected[z] = 1; } refresh(); });
    var lv = function (v) { S.level = v; refresh(); };
    slLevel = put(K.level, slider('Brightness', 5, 100, 5, lv)); slLevel2 = put(K.level2, slider('Brightness', 5, 100, 5, lv)); slSpeed = put(K.speed, slider('Speed', 1, 5, 1, function (v) { S.speed = v; refresh(); }));
    hue = put(K.hue, strip(36, function (i) { return hsl(i * 10, .85, .55); }, paintSel));
    shade = put(K.shade, strip(30, function (i) { var c = oneColour(), t = i / 29; return hsl(c ? shadeHue : 210, .28 + t * .6, .95 - t * .76); }, paintSel));
    K.hex.addEventListener('input', function () { var t = K.hex.value.replace('#', ''); if (/^[0-9a-f]{6}$/i.test(t)) { paintSel(rgb('#' + t)); } });
    link(K.win, onlyReal);
  }
  var shadeHue = 210;
  function drawKeyboard() {
    var i = S.light, pick = i === 1 || i === 2, fx = i > 1 && i < 5, z = selZones(), c = oneColour(), h = c && hueOf(c);
    kbdTabs.select(i, true); granSeg.select(S.gran, true);
    txt(K.status, ['backlight off', '4 zones · static', '4 zones · breathe', '4 zones · cycle · own colours', '4 zones · wave · own colours', 'windows lighting'][i]);
    show(K.select, pick); show(K.pick, pick); show(K.fx, fx); show(K.lv1, pick && !fx); show(K.info, i === 0 || i === 5); show(K.win, i === 5);
    K.fx.style.marginTop = pick ? '18px' : 0; K.map.classList.toggle('pick', pick);
    txt(K.infot, i ? 'Windows Dynamic Lighting has the keyboard. Its colours and effects come from Windows settings.' : 'The backlight is off. Pick a mode to turn it back on, or press the keyboard backlight key.');
    txt(K.sel, !z.length ? 'Click the map to select' : S.gran === 3 ? 'whole keyboard' : z.length === 4 ? 'every zone' : z.map(function (q) { return ZN[q]; }).join(' + '));
    slLevel.set(S.level); slLevel2.set(S.level); slSpeed.set(S.speed); txt(K.levelv, S.level + '%'); txt(K.level2v, S.level + '%'); txt(K.speedv, String(S.speed));
    if (pick) { if (c) { shadeHue = Math.max(c[0], c[1], c[2]) - Math.min(c[0], c[1], c[2]) > 2 ? h : shadeHue; } K.chip.style.background = c ? hex(c) : '#2C2825'; if (document.activeElement !== K.hex) { K.hex.value = c ? hex(c).slice(1) : ''; } hue.draw(c); shade.draw(c); }
    paintKeys(bigKeys);
  }

  // ------------------------------------------------------------------ benchmark
  var GN = ['FPS', 'CPU temperature', 'GPU temperature', 'CPU power', 'GPU power', 'CPU clock', 'GPU load', 'Fans'], GC = ['', 'var(--cpu)', 'var(--gpu)', 'var(--cpu)', 'var(--gpu)', 'var(--cpu)', 'var(--gpu)', 'var(--fan)'], SPAN = [10, 6, 6, 8, 8, .4, 10, 400], UN = ['', '°C', '°C', ' W', ' W', ' GHz', '%', ''];
  var WARM = ['auto', '2:00', 'skip'], MEAS = ['0:30', '1:00', '3:00'], MSEC = [30, 60, 180];
  var B = { phase: 'Idle', warm: 0, meas: 1, view: 'dash', gi: 0, shown: null, game: 'Cyberpunk 2077', runsGame: null, layout: 0 }, BE, runs = [], stepEls = [], benchT = 0;
  function run(game, mode, day, avg, low, low01, sec, res, o) {
    o = o || {};
    var r = { id: runs.length + 1, game: game, mode: mode, day: day, avg: avg, low: low, low01: low01, sec: sec, res: res, hz: 120, warm: o.warm || 200, flag: o.flag || '', set: o.set === undefined ? 'High · DLSS Quality · RT off' : o.set };
    r.s = samples(r, sec); runs.push(r); return r;
  }
  function samples(r, n) {
    var g = GAME[r.mode], q = rng(r.id * 7919 + 13), out = [], i;
    for (i = 0; i < n; i++) { out.push(sample(g, r.avg, i, n, q)); }
    return out;
  }
  function sample(g, avg, i, n, q) {
    var up = 1 - Math.exp(-i / Math.max(12, n) * 6), dip = q() < .2 ? q() * avg * .055 : 0, f = g.f[0];
    return [avg * 1.005 + (q() - .5) * avg * .044 - dip - (q() < .008 ? avg * .03 : 0), g.ct - 6 + up * 7 + (q() - .5) * 2, g.gt - 6 + up * 7 + (q() - .5) * 1.4, g.cw + (q() - .5) * 4, g.gw + (q() - .5) * 6, g.mhz + (q() - .5) * .2, 96 + (q() - .5) * 5, f * 100 + Math.round((q() - .3) * 2.4) * 100];
  }
  run('Cyberpunk 2077', 0, '2 Oct', 57, 52, 21, 60, '1800p'); run('Elden Ring', 1, '3 Oct', 60, 57, 38, 60, '1800p', { set: 'High' }); run('Valorant', 1, '3 Oct', 208, 151, 96, 60, '1800p', { set: 'High' }); run('Cyberpunk 2077', 1, '2 Oct', 80, 73, 24, 180, '1800p');
  run('Cyberpunk 2077', 2, '4 Oct', 94, 86, 30, 60, '1800p', { flag: 'thermal guard' }); run('Valorant', 2, '5 Oct', 231, 168, 104, 60, '1800p', { set: 'High' }); run('Cyberpunk 2077', 1, '6 Oct', 87, 77, 27, 30, '1600p'); run('Cyberpunk 2077', 1, '6 Oct', 87, 77, 26, 30, '1600p');
  run('Cyberpunk 2077', 2, '6 Oct', 95, 87, 31, 180, '1800p'); run('Cyberpunk 2077', 1, '6 Oct', 86, 79, 26, 180, '1800p');
  B.shown = null;
  function newest() { return runs[runs.length - 1]; }
  function before(r) { return runs.filter(function (o) { return o !== r && o.id < r.id && o.game === r.game && o.mode === r.mode && o.res === r.res; }); }
  function mean(a, k) { var s = 0; a.forEach(function (v) { s += v[k]; }); return a.length ? s / a.length : 0; }
  function peak(a, k) { var m = -1e9; a.forEach(function (v) { m = Math.max(m, v[k]); }); return m; }
  function delta(d) { d = Math.round(d); return d > 0 ? '+' + d : d < 0 ? '−' + -d : '±0'; }
  function dcol(d) { d = Math.round(d); return d > 0 ? '#7FD49A' : d < 0 ? '#F9A04A' : 'var(--foot)'; }
  // One line graph, for the page and for the share card.
  function plot(vals, o) {
    var W = o.w, H = o.h, n = vals.length, lo = Infinity, hi = -Infinity, s = '';
    if (n < 2) { return ''; }
    vals.forEach(function (v) { lo = Math.min(lo, v); hi = Math.max(hi, v); }); if (o.ref) { lo = Math.min(lo, o.ref); hi = Math.max(hi, o.ref); }
    var span = Math.max(o.span, hi - lo), m = (hi + lo) / 2; lo = m - span * .62; hi = m + span * .55;
    var X = function (i) { return (i / (Math.max(o.slots || n, n) - 1) * W).toFixed(1); }, Y = function (v) { return (4 + (1 - (v - lo) / (hi - lo)) * (H - 6)).toFixed(1); };
    if (o.grid) { for (var g = Math.ceil(lo / 5) * 5; g < hi; g += 5) { s += '<path d="M0 ' + Y(g) + 'H' + W + '" stroke="#292623" stroke-width="' + o.k + '"/><text x="' + (W + 14) + '" y="' + (+Y(g) + 7) + '" font-size="17" fill="#847F7B">' + g + '</text>'; } }
    var d = vals.map(function (v, i) { return X(i) + ' ' + Y(v); }).join('L');
    s += '<path d="M' + X(0) + ' ' + H + 'L' + d + 'L' + X(n - 1) + ' ' + H + 'Z" fill="' + o.c + '" fill-opacity=".12"/><path d="M' + d + '" fill="none" stroke="' + o.c + '" stroke-width="' + (1.4 * (o.k || 1)) + '" stroke-linejoin="round"/>';
    if (o.ref) { s += '<path d="M0 ' + (Math.round(Y(o.ref)) + .5) + 'H' + W + '" stroke="#908B87" stroke-width="' + (o.k || 1) + '" stroke-dasharray="' + (o.k ? 3 * o.k + ' ' + 4 * o.k : '3 4') + '"/>'; }
    return s;
  }
  function buildBench() {
    var act = function (id, cls) { return '<button type="button" class="a-act ' + (cls || '') + '" data-r="' + id + '"></button>'; }, back = function (id, t, right) { return '<div class="a-head" style="min-height:24px"><span class="a-row"><button type="button" class="a-back" aria-label="Back" data-r="' + id + '">' + ico(P(LEFT), 2.8, '3 3.5 17 17') + '</button><span class="a-title">' + t + '</span></span><span class="a-mono" data-r="' + right + '"></span></div>'; };
    var arrows = function (id) { return '<button type="button" class="a-arrow" aria-label="Previous graph" data-r="' + id + 'l">' + ico(P(LEFT), 3, '3 3.5 17 17') + '</button><button type="button" class="a-arrow" aria-label="Next graph" data-r="' + id + 'r">' + ico(P(RIGHT), 3, '4 3.5 17 17') + '</button>'; };
    var tile = function (id, t) { return '<div><h6>' + t + '</h6><p><span data-r="' + id + '"></span><u data-r="' + id + 'u"></u></p><div class="t" data-r="' + id + 't"></div></div>'; };
    BE = page('bench', '<div data-r="dash"><div class="a-head"><span class="a-title" data-r="title"></span><span class="a-mono"><i class="a-dot" data-r="sdot" style="margin-right:7px"></i><span data-r="status"></span></span></div>' +
      '<div class="a-steps" data-r="steps"></div><button type="button" class="a-meta" data-r="meta" title="The game\'s own settings for this run: click to edit"><span data-r="metat"></span><svg viewBox="3 3 18 18"><path d="' + PENCIL + '"/></svg></button><input class="a-metabox" data-r="metabox" maxlength="80" aria-label="The game\'s settings" hidden>' +
      '<div class="a-board" data-r="board"><div class="a-hero"><div><div class="n"><span data-r="fps"></span><u> fps</u></div><div class="a-mono"><span data-r="low"></span> 1% low · <span data-r="low01" style="color:var(--tx)"></span> 0.1%</div></div><div class="r"><div class="a-recent" data-r="recent"></div><div class="a-mono" data-r="delta"></div></div></div>' +
      '<div class="a-chart" data-r="chart"><div class="h"><span data-r="gname"></span><b><span data-r="gval"></span><u data-r="gunit"></u></b><span class="a-dots" data-r="dots">' + GN.map(function () { return '<i></i>'; }).join('') + '</span>' + arrows('g') + '</div><svg class="g" data-r="svg" viewBox="0 0 350 96"></svg><div class="u m" data-r="under"></div></div>' +
      '<div class="a-wait" data-r="wait">' + ico(P('M6.5 8.5 H17.5 A4 4 0 0 1 21.5 12.5 V14.5 A3 3 0 0 1 16.4 16.6 L15 15.2 H9 L7.6 16.6 A3 3 0 0 1 2.5 14.5 V12.5 A4 4 0 0 1 6.5 8.5 Z M7.5 11 V14 M6 12.5 H9 M15.5 12 H15.6 M17.5 13.5 H17.6'), 1.4) + '<div><div>Switch to your game</div><div class="a-cap">It starts once a game in front is drawing</div></div></div>' +
      '<div class="a-tiles">' + tile('tc', 'CPU') + tile('tg', 'GPU') + tile('tp', 'POWER') + tile('tf', 'FANS') + '</div></div>' +
      '<div class="a-btns" data-r="btns">' + act('main') + act('side', 'mid') + '</div><div class="a-benchfoot" data-r="foot"><span class="a-mono" data-r="footl"></span><span><button type="button" class="a-link a-mlink" data-r="skip">Skip</button><button type="button" class="a-link a-mlink" data-r="stop">Stop</button></span></div></div>' +
      '<div data-r="runs">' + back('rback', 'Runs', 'rtotal') + '<div class="a-games" data-r="games"></div><div class="a-best"><div><div class="a-big" data-r="best"></div><div class="a-cap" data-r="bestc"></div></div><div><div class="a-big" data-r="last"></div><div class="a-cap" data-r="lastc"></div></div></div><div class="a-bars"><svg data-r="bars" viewBox="0 0 350 78"></svg></div><div class="a-runs" data-r="list"></div><div class="a-benchfoot"><span class="a-mono">fps avg / 1% low</span><button type="button" class="a-link a-mlink" data-r="csv" title="Every run as a spreadsheet, in Documents\\Ohman">Export CSV</button></div></div>' +
      '<div data-r="share" class="a-share">' + back('sback', 'Share', 'ssize') + '<div class="a-well"><div class="a-cardbox" data-r="card"></div></div><div class="a-row"><span class="a-lab" style="font-size:14px">Layout</span><i data-r="lay"></i></div><div class="a-row" data-r="sgraph"><span class="a-lab" style="font-size:14px">Graph</span><span><span data-r="sname"></span>' + arrows('s') + '</span></div><div class="a-btns">' + act('copy', 'pri') + act('save', 'mid') + '</div></div>');
    for (var i = 0; i < 3; i++) { (function (i) { var n = node('<button type="button"><span class="t"><i></i></span><span></span><b></b></button>'); BE.steps.appendChild(n); stepEls.push(n); link(n, function () { if (B.phase !== 'Idle' || B.shown || i > 1) { return; } if (i) { B.meas = (B.meas + 1) % 3; } else { B.warm = (B.warm + 1) % 3; } drawBench(); }); })(i); }
    var flip = function (d) { return function () { commitMeta(); B.gi = (B.gi + d + 8) % 8; drawBench(); }; };
    link(BE.gl, flip(-1)); link(BE.gr, flip(1)); link(BE.sl, flip(-1)); link(BE.sr, flip(1));
    link(BE.main, function () { commitMeta(); if (B.shown) { B.view = 'share'; draw(); } else { startRun(); } });
    link(BE.side, function () { commitMeta(); if (B.shown && B.shown === newest()) { startRun(); } else { B.shown = null; B.view = 'runs'; draw(); } });
    link(BE.rback, function () { B.view = 'dash'; draw(); }); link(BE.sback, function () { B.view = 'dash'; draw(); });
    link(BE.skip, function () { if (B.phase === 'Warming') { B.phase = 'Countdown'; B.t = 0; draw(); } }); link(BE.stop, function () { stopRun(); });
    link(BE.csv, onlyReal); link(BE.copy, onlyReal); link(BE.save, onlyReal);
    BE.copy.innerHTML = 'Copy<em>to the clipboard</em>'; BE.save.textContent = 'Save';
    var ly = document.createElement('div'); put(BE.lay, ly); layLinks = links(ly, ['Summary', 'Graphs', 'Square'], '', null, function (i) { B.layout = i; draw(); });
    link(BE.meta, function () { BE.metabox.value = B.shown.set; show(BE.meta, false); show(BE.metabox, true); BE.metabox.focus(); BE.metabox.select(); measure(true); });
    BE.metabox.addEventListener('keydown', function (e) { if (e.key === 'Enter') { commitMeta(); } else if (e.key === 'Escape') { BE.metabox.value = B.shown.set; commitMeta(); } e.stopPropagation(); });
    BE.metabox.addEventListener('blur', commitMeta);
  }
  var layLinks;
  function draw() { drawBench(); if (S.page === 'bench') { measure(true); } }
  function commitMeta() { if (BE.metabox.hidden || !B.shown) { return; } B.shown.set = BE.metabox.value.trim(); show(BE.metabox, false); show(BE.meta, true); draw(); }
  function startRun() {
    if (B.phase !== 'Idle') { return; }
    B.phase = 'Waiting'; B.t = 0; B.warmSec = 0; B.got = 0; B.live = []; B.wt = []; B.shown = null; B.view = 'dash'; B.gi = 1; B.q = rng(Date.now() % 100000 + 7); B.target = MSEC[B.meas];
    B.fps = GAME[S.mode].fps + cur().tdp * .25 + (cur().fan === 'max' ? 1.5 : 0) + (Math.random() - .5) * 3; B.mode = S.mode;
    clearInterval(benchT); benchT = setInterval(benchTick, 100); draw();
  }
  function stopRun() { if (B.phase === 'Idle') { return; } clearInterval(benchT); B.phase = 'Idle'; B.gi = 0; toast('Benchmark stopped'); refresh(); draw(); }
  // The clock runs fast: nobody waits three minutes on a website.
  function benchTick() {
    if (!seen || document.hidden) { return; }
    B.t += .1;
    var was = B.phase, i;
    if (B.phase === 'Waiting') { if (B.t > 2) { B.phase = WARM[B.warm] === 'skip' ? 'Countdown' : 'Warming'; B.t = 0; } }
    else if (B.phase === 'Warming') {
      B.warmSec += B.warm ? 2.4 : 3; step(.045); B.wt.push(L.ct);
      if (B.warmSec >= (B.warm ? 120 : 200)) { B.phase = 'Countdown'; B.t = 0; }
    } else if (B.phase === 'Countdown') { step(.05); if (B.t > 3) { B.phase = 'Measuring'; B.gi = 0; B.t = 0; } }
    else if (B.phase === 'Measuring') {
      step(.06); B.got = Math.min(B.target, B.got + B.target / 100);
      while (B.live.length < Math.floor(B.got)) { var v = sample(GAME[B.mode], B.fps, B.live.length, B.target, B.q); v[1] = L.ct; v[2] = L.gt; v[7] = L.f[0] * 100; B.live.push(v); }
      if (B.got >= B.target) { B.phase = 'Finishing'; B.t = 0; }
    } else if (B.phase === 'Finishing' && B.t > .7) {
      clearInterval(benchT); B.phase = 'Idle';
      var a = mean(B.live, 0), d = new Date(), r = { id: newest().id + 1, game: B.game, mode: B.mode, day: d.getDate() + ' ' + 'Jan Feb Mar Apr May Jun Jul Aug Sep Oct Nov Dec'.split(' ')[d.getMonth()], avg: a, low: a * .915, low01: a * .31, sec: B.target, res: '1800p', hz: 120, warm: B.warmSec, flag: '', set: 'High · DLSS Quality · RT off', s: B.live };
      runs.push(r); B.shown = r; B.gi = 0;
      if (S.page !== 'bench') { toast('Benchmark done: ' + r0(r.avg) + ' fps'); }
    }
    if (B.phase !== was) { refresh(); draw(); } else if (S.page === 'bench') { drawBench(); }
  }
  function setStep(i, label, value, p, cls) { var n = stepEls[i]; n.className = cls; n.firstChild.firstChild.style.width = clamp(p, 0, 1) * 100 + '%'; txt(n.children[1], label); txt(n.children[2], value); n.title = cls === 'click' ? 'Click to change' : ''; }
  function tileSet(id, v, u, parts) { txt(BE[id], v); txt(BE[id + 'u'], u); var h = parts.map(function (p) { return '<i style="width:' + (clamp(p[0], 0, 1) * 100).toFixed(1) + '%;background:' + p[1] + '"></i>'; }).join(''); if (BE[id + 't'].last !== h) { BE[id + 't'].last = h; BE[id + 't'].innerHTML = h; } }
  function drawBench() {
    var ph = B.phase, idle = ph === 'Idle'; if (!idle) { B.view = 'dash'; }
    show(BE.dash, B.view === 'dash'); show(BE.runs, B.view === 'runs'); show(BE.share, B.view === 'share');
    if (B.view === 'runs') { drawRuns(); return; }
    if (B.view === 'share') { drawShare(); return; }
    var r = idle ? B.shown || newest() : null, res = idle && B.shown, live = ph === 'Measuring' || ph === 'Finishing', warm = ph === 'Warming' || ph === 'Countdown', wait = ph === 'Waiting', mc = r && res ? ACC[r.mode] : 'var(--ac)', left = Math.max(1, Math.ceil(3 - B.t));
    txt(BE.title, res ? r.game : idle || wait ? 'Benchmark' : B.game);
    txt(BE.status, res ? MODES[r.mode] + ' · ' + r.res + ' ' + r.hz + ' Hz' : idle ? (runs.length ? 'last · ' + r.game : 'no runs yet') : wait ? 'waiting for a game' : ph === 'Warming' ? 'warming up ' + clock(B.warmSec) : ph === 'Countdown' ? 'measuring in ' + left : 'measuring · ' + clock(B.target - B.got) + ' left');
    show(BE.sdot, !!res || !idle); BE.sdot.style.background = mc;
    if (res) { setStep(0, 'warmed', clock(r.warm), 1, 'dim'); setStep(1, 'measured', clock(r.sec), 1, 'dim'); setStep(2, 'card', 'ready', 1, ''); }
    else if (idle) { setStep(0, 'warm up', WARM[B.warm], 0, 'click'); setStep(1, 'measure', MEAS[B.meas], 0, 'click'); setStep(2, 'card', '', 0, 'dim'); }
    else if (wait) { setStep(0, 'warm up', 'waiting', 0, ''); setStep(1, 'measure', MEAS[B.meas], 0, ''); setStep(2, 'card', '', 0, 'dim'); }
    else if (warm) { setStep(0, ph === 'Countdown' ? 'warmed' : 'warm up', clock(B.warmSec), ph === 'Countdown' ? 1 : B.warmSec / (B.warm ? 120 : 300), ph === 'Countdown' ? 'dim' : ''); setStep(1, 'measure', ph === 'Countdown' ? 'in ' + left : MEAS[B.meas], 0, ''); setStep(2, 'card', '', 0, 'dim'); }
    else { setStep(0, 'warmed', clock(B.warmSec), 1, 'dim'); setStep(1, 'measuring', clock(B.got), B.got / B.target, ''); setStep(2, 'card', ph === 'Finishing' ? 'making' : '', 0, 'dim'); }
    show(BE.meta, !!res && BE.metabox.hidden); if (!res) { show(BE.metabox, false); } else { txt(BE.metat, r.set || 'Add the game\'s settings'); }
    show(BE.chart, !wait); show(BE.wait, wait); BE.board.style.opacity = idle && !res && r ? .55 : 1;
    var s = r ? r.s : live ? B.live : [], g = B.gi, avg = r ? r.avg : live && s.length > 2 ? mean(s, 0) : 0, low = r ? r.low : avg * .915, low01 = r ? r.low01 : avg * .31;
    txt(BE.fps, avg ? r0(avg) : warm ? r0(B.fps) : '--'); BE.fps.style.color = avg ? '' : 'var(--sub)'; txt(BE.low, avg ? r0(low) : '--'); BE.low.style.color = r ? ACC[r.mode] : 'var(--ac)'; txt(BE.low01, avg ? r0(low01) : '--');
    var key = r || { id: 1e9, game: B.game, mode: B.mode, res: '1800p' }, prev = before(key), bars = prev.map(function (o) { return o.avg; }); if (avg) { bars.push(avg); }
    if (!idle || r) { drawRecent(bars.slice(-4), !!avg, r ? ACC[r.mode] : 'var(--ac)'); }
    var dl = '';
    if (r && prev.length) { var pr = prev[prev.length - 1]; dl = '<span style="color:' + dcol(Math.round(r.avg) - Math.round(pr.avg)) + '">' + delta(Math.round(r.avg) - Math.round(pr.avg)) + ' fps</span> vs ' + pr.day; }
    else if (r) { dl = '<span style="color:var(--tx)">first in this setup</span>'; } else { dl = live ? (avg ? 'so far' : 'counting frames') : warm ? 'warming up, not counted' : 'waiting for a game'; }
    if (BE.delta.last !== dl) { BE.delta.last = dl; BE.delta.innerHTML = dl; }
    // the graph
    for (var i = 0; i < 8; i++) { BE.dots.children[i].style.background = i === g ? 'var(--ac)' : ''; }
    txt(BE.gname, GN[g]);
    var vals = r || live ? s.map(function (v) { return v[g]; }) : g === 1 ? B.wt || [] : [], head = '--', un = '', u = '', f = function (v) { return g === 5 ? r1(v) : r0(v); };
    if (r || live) { head = s.length ? f(g === 0 ? avg : r ? mean(s, g) : vals[vals.length - 1]) : '--'; un = UN[g]; }
    else if (g === 1) { head = r0(L.ct); un = UN[1]; } else if (g === 2) { head = r0(L.gt); un = UN[2]; } else if (g === 0) { head = r0(B.fps || 0); }
    if (g === 0) { u = avg ? 'frame time <b>' + r1(1000 / avg) + ' ms</b> · p99 ' + r1(1000 / low) + ' · stutter 1.6%' : warm ? 'now, not counted' : ''; }
    else if (g === 7 && s.length) { u = '<b>' + r0(mean(s, 7)) + '</b> CPU fan · ' + r0(mean(s, 7) - 40) + ' GPU fan'; }
    else if (g === 6 && s.length) { u = '<b>2.1</b> GHz'; }
    else if (g === 1 && warm) { var q = B.wt, sl = q.length > 12 ? (q[q.length - 1] - q[q.length - 10]) * 2.2 : 9; u = '<span style="color:var(--ac)">settling&nbsp; </span>' + (ph === 'Countdown' || Math.abs(sl) < 2.5 ? 'nearly settled' : 'still rising'); }
    else if (vals.length > 1) { u = '<b>' + f(peak(s, g)) + '</b> peak' + (r && g < 3 ? ' · ' + r0(s[s.length - 1][g]) + ' at the end' : ''); }
    txt(BE.gval, head); txt(BE.gunit, un); if (BE.under.last !== u) { BE.under.last = u; BE.under.innerHTML = u; }
    var pk = [r ? r.id : ph + vals.length, g, S.mode].join('|');
    if (BE.svg.last !== pk) { BE.svg.last = pk; BE.svg.innerHTML = plot(vals, { w: 350, h: 96, span: SPAN[g], c: g ? GC[g] : r ? ACC[r.mode] : 'var(--ac)', slots: live ? B.target : r ? 0 : 100, ref: vals.length && avg ? (g === 0 ? low : r && g < 3 ? peak(s, g) : 0) : 0 }); }
    var c = r ? [mean(s, 1), mean(s, 2), mean(s, 3), mean(s, 4), mean(s, 7)] : [L.ct, L.gt, L.cw, L.gw, L.f[0] * 100], tot = Math.round(c[2]) + Math.round(c[3]), sc = Math.max(150, tot * 1.15);
    tileSet('tc', r0(c[0]), '°C', [[c[0] / 100, 'var(--cpu)']]); tileSet('tg', r0(c[1]), '°C', [[c[1] / 100, 'var(--gpu)']]); tileSet('tp', r0(tot), ' W', [[c[2] / sc, 'var(--cpu)'], [c[3] / sc, 'var(--gpu)']]); tileSet('tf', r0(c[4]), ' rpm', [[c[4] / 5700, 'var(--fan)']]);
    // the bottom
    show(BE.btns, idle); show(BE.foot, !idle);
    if (idle) {
      var mk = res ? 'Share card<em>pick a layout</em>' : ico(F('M7 4.5 L19.5 12 L7 19.5 Z'), 0, '5 4 16 16') + 'Start<em>' + esc(keyText(KEYS.bench)) + '</em>', sk = res ? (r === newest() ? 'Run again' : 'Back') : ico(P('M4 6 H20 M4 12 H20 M4 18 H14'), 2.6, '3 3 18 18') + runs.length;
      if (BE.main.last !== mk) { BE.main.last = mk; BE.main.innerHTML = mk; BE.main.className = 'a-act' + (res ? ' pri' : ''); } if (BE.side.last !== sk) { BE.side.last = sk; BE.side.innerHTML = sk; BE.side.title = res ? '' : 'Past runs'; }
      BE.main.style.setProperty('--ac', res ? ACC[r.mode] : ''); if (!res) { BE.main.style.removeProperty('--ac'); }
    } else {
      txt(BE.footl, wait ? (KEYS.bench.c ? keyText(KEYS.bench) + ' in the game stops it' : 'Ohman stays in the tray meanwhile') : ph === 'Warming' ? (B.warm ? 'counts only while the game is in front' : 'until temperatures settle · cap 5:00') : ph === 'Countdown' ? 'hands on the game' : String(Math.round(B.got * B.fps)).replace(/\B(?=(\d{3})+$)/g, ',') + ' frames so far');
      show(BE.skip, ph === 'Warming'); show(BE.stop, ph !== 'Finishing'); txt(BE.stop, wait ? 'Cancel' : 'Stop');
    }
  }
  function drawRecent(b, last, col) {
    var hi = Math.max.apply(null, b.concat(1)), h = '';
    for (var i = 0; i < 4; i++) { var v = b[i - (4 - b.length)]; h += v === undefined ? '<span class="e"></span>' : '<span style="height:' + Math.max(4, v / hi * 46).toFixed(1) + 'px' + (last && i === 3 ? ';background:' + col : '') + '"><em' + (last && i === 3 ? ' style="color:var(--tx)"' : '') + '>' + r0(v) + '</em></span>'; }
    if (BE.recent.last !== h) { BE.recent.last = h; BE.recent.innerHTML = h; }
  }
  function drawRuns() {
    var games = [], all = runs.slice().reverse();
    all.forEach(function (r) { if (games.indexOf(r.game) < 0) { games.push(r.game); } });
    if (games.indexOf(B.runsGame) < 0) { B.runsGame = games[0]; }
    txt(BE.rtotal, all.length + (all.length === 1 ? ' run · ' : ' runs · ') + games.length + (games.length === 1 ? ' game' : ' games'));
    BE.games.innerHTML = '';
    games.forEach(function (g) { var n = node('<button type="button" class="' + (g === B.runsGame ? 'on' : '') + '">' + esc(g) + '</button>'); link(n, function () { B.runsGame = g; draw(); }); BE.games.appendChild(n); });
    var mine = all.filter(function (r) { return r.game === B.runsGame; }); BE.list.innerHTML = ''; if (!mine.length) { return; }
    var best = mine.reduce(function (a, r) { return r.avg > a.avg ? r : a; }), dot = function (m) { return '<i class="a-pt" style="color:' + ACC[m] + '">● </i>'; };
    var dd = function (r) { var p = before(r); return p.length ? Math.round(r.avg) - Math.round(p[p.length - 1].avg) : null; }, d = dd(mine[0]);
    BE.best.innerHTML = r0(best.avg) + '<u> fps</u>'; BE.last.innerHTML = r0(mine[0].avg) + '<u> fps</u>'; BE.bestc.innerHTML = dot(best.mode) + 'Best · <b>' + r0(best.low) + '</b> low · ' + best.day;
    BE.lastc.innerHTML = dot(mine[0].mode) + 'Last · <b>' + r0(mine[0].low) + '</b> low' + (d === null ? '' : ' · <span style="color:' + dcol(d) + '">' + delta(d) + ' fps</span>');
    var bs = mine.slice(0, 7).reverse(), hi = Math.max.apply(null, bs.map(function (r) { return r.avg; })) * 1.12, slot = 350 / Math.max(bs.length, 5), w = Math.min(34, slot - 14), s = '<path d="M0 62.5H350" stroke="#272320"/>';
    bs.forEach(function (r, i) { var h = r.avg / hi * 50, x = i * slot + (slot - w) / 2; s += '<rect x="' + x + '" y="' + (62 - h) + '" width="' + w + '" height="' + h + '" rx="3" fill="' + ACC[r.mode] + '" opacity="' + (i === bs.length - 1 ? 1 : .6) + '"/><text x="' + (x + w / 2) + '" y="' + (62 - h - 8) + '" font-size="10" fill="#C9C4C0">' + r0(r.avg) + '</text><text x="' + (x + w / 2) + '" y="74" font-size="9" fill="#7E7976">' + r.day + '</text>'; });
    BE.bars.innerHTML = s;
    mine.forEach(function (r) {
      var e = dd(r), n = node('<div><button type="button" class="a-run"><span class="n">' + r0(r.avg) + '<u> / ' + r0(r.low) + '</u></span><span><span class="l">' + dot(r.mode) + MODES[r.mode] + '<u> · ' + r.day + '</u></span><span class="a-mono">' + clock(r.sec) + ' · ' + r.res + (r.flag ? ' · <span style="color:var(--warntx)">' + r.flag + '</span>' : '') + '</span></span><span class="d" style="color:' + dcol(e || 0) + '">' + (e ? delta(e) : '') + '</span></button><button type="button" class="a-bin" title="Delete this run" aria-label="Delete this run">' + ico(P('M5 7 H19 M10 7 V5 H14 V7 M7 7 L8 19 H16 L17 7 M10.5 10.5 V15.5 M13.5 10.5 V15.5'), 1.9) + '</button></div>'), bin = n.lastChild;
      link(n.firstChild, function () { B.shown = r; B.view = 'dash'; B.gi = 0; draw(); });
      link(bin, function () { if (!bin.classList.contains('ask')) { bin.classList.add('ask'); bin.textContent = 'delete'; bin.title = 'Click again to delete'; return; } if (runs.length === 1) { return; } runs.splice(runs.indexOf(r), 1); toast('Run deleted'); draw(); });
      n.addEventListener('mouseleave', function () { if (bin.classList.contains('ask')) { drawRuns(); } });
      BE.list.appendChild(n);
    });
  }
  function drawShare() {
    var r = B.shown, l = B.layout, sq = l === 2, H = sq ? 1080 : 1350, k = sq ? 302 / 1080 : 302 / 1350, ac = ACC[r.mode], s = r.s, g = B.gi, h = '';
    layLinks.select(l, true); txt(BE.ssize, '1080 × ' + H + ' PNG'); show(BE.sgraph, l !== 1); txt(BE.sname, GN[g]);
    BE.card.style.width = 1080 * k + 2 + 'px'; BE.card.style.height = H * k + 2 + 'px'; BE.copy.style.setProperty('--ac', ac);
    var at = function (x, y, size, css, t) { return '<div style="left:' + x + 'px;top:' + (y - size * .65).toFixed(1) + 'px;font-size:' + size + 'px;' + css + '">' + t + '</div>'; }, rt = function (x, y, size, css, t) { return '<div style="right:' + x + 'px;top:' + (y - size * .65).toFixed(1) + 'px;font-size:' + size + 'px;' + css + '">' + t + '</div>'; };
    var dia = function (z) { return '<i style="display:inline-block;width:' + z + 'px;height:' + z + 'px;border-radius:2px;background:' + ac + ';transform:rotate(45deg);margin:0 ' + z + 'px 0 3px"></i>'; }, year = new Date().getFullYear();
    var fr = String(Math.round(r.avg * r.sec)).replace(/\B(?=(\d{3})+$)/g, ','), p = before(r), d = p.length ? Math.round(r.avg) - Math.round(p[p.length - 1].avg) : null, res = r.res === '1600p' ? '2560×1600' : '2880×1800';
    h += at(72, 88, 23, 'color:#96918D', dia(12) + MODES[r.mode] + ' mode' + (sq ? ' · ' + r.day + ' ' + year : '')) + at(70, sq ? 152 : l ? 140 : 156, sq ? 68 : l ? 60 : 72, 'font-weight:600;white-space:nowrap', esc(r.game)) + at(72, sq ? 216 : l ? 202 : 224, 25, 'color:#96918D', res + ' · ' + r.hz + ' Hz' + (r.set ? ' · ' + esc(r.set) : ''));
    h += rt(72, sq ? 98 : 93, 31, 'font-weight:600', dia(16) + 'ohman');
    var chip = 'background:#1B1815;border-radius:8px;padding:8px 14px;font-family:Ohman Mono,monospace;';
    if (!sq) { h += '<div style="left:72px;top:' + (l ? 230 : 255) + 'px;display:flex;gap:12px;font-size:19px"><span style="' + chip + 'color:#A8A3A0">' + r.day + ' ' + year + '</span>' + (d === null ? '' : '<span style="' + chip + 'color:' + dcol(d) + '">' + delta(d) + ' fps vs ' + p[p.length - 1].day + '</span>') + '</div>'; }
    var gbox = function (y, hh, top) {
      var v = s.map(function (q) { return q[g]; }), c = g ? { 'var(--cpu)': '#E8B34A', 'var(--gpu)': '#A98BF2', 'var(--fan)': '#A8A3A0' }[GC[g]] : ac;
      return '<div class="bx" style="left:72px;top:' + y + 'px;width:936px;height:' + hh + 'px">' + at(32, 40, 23, '', GN[g] + ' over ' + clock(r.sec) + ' measured' + (r.warm ? ', after ' + clock(r.warm) + ' warm-up' : '')) + rt(32, 40, 18, 'color:#96918D', '<span style="color:' + c + '">—</span> ' + (g ? GN[g] : 'FPS&nbsp;&nbsp; ┄ 1% low')) + '<svg style="left:32px;top:' + top + 'px" width="816" height="' + (hh - top - 28) + '" fill="none" font-family="Ohman Mono,monospace">' + plot(v, { w: 816, h: hh - top - 28, span: SPAN[g], c: c, k: 1.7, ref: g ? 0 : r.low, grid: !g }) + '</svg></div>';
    };
    if (l === 0) {
      h += at(66, 434, 236, 'font-weight:600;letter-spacing:-4px;line-height:1.3', r0(r.avg)) + at(401 + (r.avg > 99 ? 130 : 0), 492, 108, 'font-weight:600;color:' + ac, r0(r.low)) + at(574 + (r.avg > 99 ? 200 : 0), 492, 108, 'font-weight:600;color:#A8A3A0', r0(r.low01));
      var lb = 'font-family:Ohman Mono,monospace;letter-spacing:3px;color:#96918D'; h += at(76, 562, 17, lb, 'AVERAGE FPS') + at(405 + (r.avg > 99 ? 130 : 0), 562, 17, lb, '1% LOW') + at(578 + (r.avg > 99 ? 200 : 0), 562, 17, lb, '0.1% LOW');
      h += gbox(614, 288, 70);
      [[r0(mean(s, 1)), '°', 'CPU temperature · peak ' + r0(peak(s, 1)) + '°'], [r0(mean(s, 2)), '°', 'GPU temperature · peak ' + r0(peak(s, 2)) + '°'], [r0(mean(s, 3) + mean(s, 4)), ' W', 'CPU + GPU power'], [(r.avg / (mean(s, 3) + mean(s, 4))).toFixed(2), '', 'Frames per watt'], ['1.6', '%', 'Time in stutters'], [r0(mean(s, 7)), ' rpm', 'Fans, average']].forEach(function (t, i) { var x = 72 + (i % 3) * 312, y = i < 3 ? 974 : 1094; h += at(x, y, 46, 'font-weight:600', t[0] + '<span style="font-size:20px;font-weight:400;color:#96918D">' + t[1] + '</span>') + at(x, y + 47, 19, 'color:#A29D99', t[2]); });
    } else if (l === 1) {
      var bx = function (i, x, y, w, hh, sub) { var c = i ? { 'var(--cpu)': '#E8B34A', 'var(--gpu)': '#A98BF2', 'var(--fan)': '#A8A3A0' }[GC[i]] : ac, v = s.map(function (q) { return q[i]; }), top = i ? 56 : 66; return '<div class="bx" style="left:' + x + 'px;top:' + y + 'px;width:' + w + 'px;height:' + hh + 'px">' + at(22, 32, 19, '', GN[i] + '<span style="color:#96918D;font-size:16px"> · ' + sub + '</span>') + rt(22, 32, 32, 'font-weight:600', (i === 5 ? r1 : r0)(i ? mean(s, i) : r.avg) + '<span style="font-size:18px;font-weight:400;color:#96918D">' + (i === 7 ? ' rpm' : i ? UN[i].replace('C', '') : ' fps') + '</span>') + '<svg style="left:22px;top:' + top + 'px" width="' + (w - 44) + '" height="' + (hh - top - 16) + '" fill="none" font-family="Ohman Mono,monospace">' + plot(v, { w: i ? w - 44 : w - 100, h: hh - top - 16, span: SPAN[i], c: c, k: 1.7, ref: i ? (i < 3 ? peak(s, i) : 0) : r.low, grid: !i }) + '</svg></div>'; };
      h += bx(0, 72, 310, 936, 306, '1% low ' + r0(r.low) + ' · 0.1% low ' + r0(r.low01) + ' · stutter 1.6%');
      [1, 2, 3, 4, 5, 6].forEach(function (i) { h += bx(i, i % 2 ? 72 : 547, 630 + Math.floor((i - 1) / 2) * 141, 461, 127, i === 6 ? '2.1 GHz' : 'peak ' + (i === 5 ? r1 : r0)(peak(s, i)) + UN[i].replace('C', '')); });
      h += bx(7, 72, 1053, 936, 127, 'of 5700 rpm');
    } else {
      h += at(66, 362, 226, 'font-weight:600;letter-spacing:-4px', r0(r.avg)) + at(392 + (r.avg > 99 ? 130 : 0), 402, 118, 'font-weight:600;color:' + ac, r0(r.low)); var l2 = 'font-family:Ohman Mono,monospace;letter-spacing:3px;color:#96918D'; h += at(76, 478, 17, l2, 'AVERAGE FPS') + at(396 + (r.avg > 99 ? 130 : 0), 478, 17, l2, '1% LOW') + gbox(524, 376, 74);
    }
    var fy = sq ? 966 : 1240; h += '<div style="left:72px;top:' + (fy - 36) + 'px;width:936px;height:2px;background:#272320"></div>' + at(72, fy, 17, 'font-family:Ohman Mono,monospace;color:#847F7B', 'OMEN Transcend 14 · RTX 4070 Laptop · Intel Core Ultra 9 185H') + at(72, fy + 30, 17, 'font-family:Ohman Mono,monospace;color:#847F7B', 'AC · ' + fr + ' frames · Ohman ' + VERSION) + rt(72, fy + 30, 17, 'font-family:Ohman Mono,monospace;color:#847F7B', 'ohmanapp.github.io');
    var key = h.length + '|' + r.id + l + g; if (BE.card.last !== key) { BE.card.last = key; BE.card.innerHTML = '<div class="sc" style="height:' + H + 'px;transform:scale(' + k + ')">' + h + '</div>'; }
  }

  // ------------------------------------------------------------------ overlay
  var ITEMS = [['fps', 'FPS'], ['low', '1% low'], ['ft', 'Frame time'], ['cpu', 'CPU'], ['gpu', 'GPU'], ['clk', 'Clocks'], ['fan', 'Fans'], ['ram', 'RAM'], ['vram', 'VRAM'], ['bat', 'Battery'], ['time', 'Time']], SPOTS = ['Top left', 'Top middle', 'Top right', 'Bottom left', 'Bottom middle', 'Bottom right'];
  var O, ovTabs, laySeg, sizeSeg, slClear, spotBtns = [], chipBtns = {}, panels = [], arranged = -1, float = node('<div class="ov float" hidden aria-hidden="true"></div>'), pinned = false, FT = (function () { var q = rng(12), a = []; for (var i = 0; i < 100; i++) { a.push(7 + q() * 1.5); } a[13] = 12.6; a[14] = 9.4; a[37] = 15.8; a[38] = 10.2; a[41] = 11.6; a[66] = 13.1; a[88] = 11.2; return a; })();
  function ftGraph(w, h) { var lo = 7.75 * .55, hi = 7.75 * 2.6; return '<svg width="' + w + '" height="' + h + '"><path d="M' + FT.map(function (v, i) { return (w * i / 99).toFixed(1) + ' ' + (h - clamp((v - lo) / (hi - lo), 0, 1) * h).toFixed(1); }).join('L') + '" fill="none" stroke="color-mix(in srgb,var(--ac),#fff 12%)" stroke-width="1.4" stroke-linejoin="round" stroke-linecap="round"/></svg>'; }
  function piece(k, t, room, c) { return '<span class="' + k + '"' + (room ? ' data-room="' + room + '"' : '') + (c ? ' style="color:' + c + '"' : '') + '>' + t + '</span>'; }
  function heat(t) { return t >= 98 ? '#FF7A6E' : t >= 88 ? '#F9A04A' : ''; }
  function ovRows() {
    var s = S.ov.show, r = [];
    if (s.cpu) { r.push([piece('L', 'CPU', '', 'var(--cpu,#E8B34A)'), piece('V', r0(L.ct) + '°', '00°', heat(L.ct))].concat(s.clk ? [piece('D', r1(L.mhz) + ' GHz', '0.0 GHz')] : [], piece('D', r0(L.cw) + ' W', '00 W'), piece('D', r0(L.cl) + '%', '00%'))); }
    if (s.gpu) { r.push([piece('L', 'GPU', '', 'var(--gpu,#A98BF2)'), piece('V', r0(L.gt) + '°', '00°', heat(L.gt))].concat(s.clk ? [piece('D', r1(L.gmhz) + ' GHz', '0.0 GHz')] : [], piece('D', r0(L.gw) + ' W', '000 W'), piece('D', r0(L.gl) + '%', '00%'))); }
    if (s.fan) { r.push([piece('L', 'FAN'), piece('V', r0(Math.max(L.f[0], L.f[1]) * 100), '0000'), piece('D', 'rpm')]); }
    if (s.ram) { r.push([piece('L', 'RAM'), piece('V', '11.4', '00.0'), piece('D', 'of 32 GB')]); }
    if (s.vram) { r.push([piece('L', 'VRAM'), piece('V', '1.2', '0.0'), piece('D', 'of 8 GB')]); }
    if (s.bat) { r.push([piece('L', 'BAT'), piece('V', '100%', '00%'), piece('D', 'plugged in')]); }
    if (s.time) { r.push([piece('L', 'TIME'), piece('V', new Date().toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' }))]); }
    return r;
  }
  function ovInto(n, layout, game) {
    var s = S.ov.show, h = '', rows = ovRows(), fps = game && s.fps, low = game && s.low, ft = game && s.ft, f = game === 'blank' ? ['--', '--', '--'] : ['142', '118', '7.0'];
    if (!layout) {
      var gr = []; if (fps) { gr.push(piece('V', f[0], '000') + piece('L', 'FPS')); } if (low) { gr.push(piece('L', '1%') + piece('V', f[1], '000')); }
      h = '<i class="dm"></i>' + gr.concat(ft ? [ftGraph(74, 16) + piece('D', f[2] + ' ms', '00.0 ms')] : [], rows.map(function (r) { return r.join(''); })).map(function (g, i) { return (i ? '<i class="rl"></i>' : '') + '<span class="gp"' + (g.indexOf('<svg') === 0 ? ' style="align-items:center"' : '') + '>' + g + '</span>'; }).join('');
    } else {
      var pair = function (v, u, b) { return '<span style="position:absolute;right:0;bottom:' + b + 'px;display:flex;gap:5px;align-items:baseline;line-height:14px"><span class="V">' + v + '</span><span class="D" style="font-size:12.5px">' + u + '</span></span>'; };
      if (fps || low) { h += '<div class="big"><b>' + (fps ? f[0] : f[1]) + '<u>' + (fps ? 'fps' : '1% low') + '</u></b>' + (fps && low ? pair(f[1], '1% low', ft ? 15 : -3) : '') + (ft ? pair(f[2], 'ms', -3) : '') + '</div>'; }
      else if (ft) { h += '<div style="position:relative;height:22px"><span class="L" style="position:absolute;left:0;top:1px">FRAME TIME</span>' + pair(f[2], 'ms', 7) + '</div>'; }
      if (ft) { h += '<div style="margin:' + (fps || low ? 11 : 0) + 'px 0 8px">' + ftGraph(0, 26) + '</div>'; } else if (fps || low) { h += '<div style="height:8px"></div>'; }
      if (rows.length) {
        var cols = 0; rows.forEach(function (r) { cols = Math.max(cols, /CPU|GPU/.test(r[0]) ? r.length - 2 : 1); });
        if (fps || low || ft) { h += '<div class="hr" style="margin:3px 0 7px"></div>'; }
        h += '<div class="rows" style="grid-template-columns:auto 1fr' + ' auto'.repeat(cols) + '">' + rows.map(function (r) { var t = /CPU|GPU/.test(r[0]) && r.length - 2 === cols; return r.map(function (p, i) { return '<span style="' + (i < 2 ? 'grid-column:' + (i + 1) + (i ? ';margin-left:-2px' : '') : t ? 'text-align:right;justify-self:end' : 'grid-column:3/-1;justify-self:end') + '">' + p + '</span>'; }).join(''); }).join('') + '</div>';
      }
    }
    var key = h + layout + S.ov.shade; if (n.last === key) { return false; } n.last = key;
    n.innerHTML = h; n.classList.toggle('line', !layout); n.classList.toggle('card', !!layout); n.classList.toggle('bare', S.ov.shade < 45); n.style.background = 'rgba(15,13,11,' + S.ov.shade / 100 + ')';
    if (layout && ft) { var w = n.clientWidth - 32, g = n.querySelector('svg'); g.parentNode.innerHTML = ftGraph(w, 26); }
    return true;
  }
  function placeFloat() {
    if (float.hidden) { return; }
    var k = [.85, 1, 1.25][S.ov.size], w = float.offsetWidth * k, h = float.offsetHeight * k, W = document.documentElement.clientWidth, HH = window.innerHeight, m = Math.max(8, HH / 72), c = S.ov.spot % 3;
    float.style.transform = 'scale(' + k + ')'; float.style.left = Math.max(0, c === 0 ? m : c === 1 ? (W - w) / 2 : W - m - w) + 'px'; float.style.top = (S.ov.spot < 3 ? m : HH - m - h) + 'px';
  }
  // Over the page it does what it does over the desktop: on its own page it shows where it will sit, "Always" keeps it there.
  function drawFloat() {
    var o = S.ov, on = o.on && !closed && seen && touched && !narrow && window.innerWidth >= 900, prev = S.page === 'overlay', any = Object.keys(o.show).some(function (k) { return o.show[k]; }), rows = any && ovRows().length, vis = on && any && (prev || ((o.always || pinned) && (rows || pinned)));
    if (!prev && B.phase !== 'Idle') { vis = false; }
    show(float, !!vis); if (vis) { ovInto(float, o.layout, prev ? true : !rows ? 'blank' : false); placeFloat(); }
  }
  function buildOverlay() {
    O = page('overlay', '<div class="a-head"><span class="a-title">Overlay</span><span class="a-mono" data-r="status"></span></div><div data-r="tabs"></div><div class="a-stage" data-r="stage"><div class="a-ovstrip"><div class="ov" aria-hidden="true"></div></div><div class="ov" aria-hidden="true"></div><div class="a-spots" data-r="spots"></div></div>' +
      '<div data-r="under" class="a-under"><div class="a-sec" style="margin:16px 0 0">SHOWS</div><div class="a-chips" data-r="chips"></div><div class="a-set" style="margin-top:14px"><div class="a-lab">Transparency</div><i data-r="clear"></i></div>' +
      '<div class="a-set"><div><div class="a-lab">Keep out of recordings</div><div class="a-sub">Screenshots and streams leave it out</div></div><i data-r="priv"></i></div><div class="a-set" style="padding-bottom:8px"><div><div class="a-lab">Show or hide</div><div class="a-sub" data-r="keysub"></div></div><button type="button" class="a-keys" data-r="keys" aria-label="Change the shortcut"></button></div></div>');
    panels = [O.stage.querySelector('.a-ovstrip .ov'), O.stage.children[1]];
    ovTabs = links(O.tabs, ['Off', 'In-game', 'Always'], 't', [null, 'Comes up by itself when a game is in front. The shortcut brings it up anywhere', 'On the desktop as well'], function (i) { S.ov.on = i > 0; if (i) { S.ov.always = i === 2; } pinned = false; refresh(); });
    laySeg = seg(O.stage, ['Line', 'Card'], 'c', ['One slim strip', 'The FPS big, the rest in rows'], function (i) { S.ov.layout = i; refresh(); });
    sizeSeg = seg(O.stage, ['S', 'M', 'L'], 'c', ['Small', 'Medium', 'Large'], function (i) { S.ov.size = i; refresh(); });
    SPOTS.forEach(function (t, i) { var n = node('<button type="button" title="' + t + '" aria-label="' + t + '"><i></i></button>'); link(n, function () { S.ov.spot = i; refresh(); }); O.spots.appendChild(n); spotBtns.push(n); });
    ITEMS.forEach(function (t) { var n = node('<button type="button">' + t[1] + '</button>'); link(n, function () { if (S.ov.show[t[0]]) { delete S.ov.show[t[0]]; } else { S.ov.show[t[0]] = 1; } refresh(); }); O.chips.appendChild(n); chipBtns[t[0]] = n; });
    slClear = put(O.clear, slider('Transparency', 0, 100, 1, function (v) { S.ov.shade = 100 - v; refresh(); }));
    tg.priv = put(O.priv, toggle('Keep out of recordings', 0, function () { return S.ov.priv; }, function (v) { S.ov.priv = v; }));
    link(O.keys, function () { listen('overlay'); });
  }
  function arrange(l) {
    if (l === arranged) { return; }
    var line = !l, first = arranged < 0, anim = !first && !REDUCED && S.page === 'overlay', by = line ? 99 : -99, st = O.stage, u = O.under;
    arranged = l;
    st.classList.remove('a-glide-g', 'a-glide-s'); if (anim) { st.classList.add(line ? 'a-glide-s' : 'a-glide-g'); }
    var pos = function (n, x, y, w, h) { n.style.left = x + 'px'; n.style.top = y + 'px'; n.style.width = w + 'px'; n.style.height = h + 'px'; };
    pos(laySeg.el, line ? 0 : 220, line ? 39 : 0, 130, 36); pos(sizeSeg.el, line ? 140 : 220, line ? 39 : 46, 130, 36); pos(O.spots, line ? 280 : 220, line ? 39 : 92, line ? 70 : 130, line ? 36 : 82);
    st.style.height = (line ? 75 : 174) + 'px';
    u.className = 'a-under'; if (anim) { u.style.transform = 'translateY(' + by + 'px)'; void u.offsetHeight; u.classList.add(line ? 's' : 'g'); } u.style.transform = '';
    if (!first) { measure(true); }
  }
  function drawOverlay() {
    var o = S.ov, l = o.layout, line = !l, n = panels[l], any = Object.keys(o.show).length;
    txt(O.status, !o.on ? 'off' : o.always ? 'on the desktop too' : 'borderless or windowed games');
    ovTabs.select(!o.on ? 0 : o.always ? 2 : 1, true); laySeg.select(l, true); sizeSeg.select(o.size, true);
    spotBtns.forEach(function (b, i) { b.className = i === o.spot ? 'on' : ''; }); ITEMS.forEach(function (t) { chipBtns[t[0]].className = o.show[t[0]] ? 'on' : ''; attr(chipBtns[t[0]], 'aria-pressed', !!o.show[t[0]]); });
    slClear.set(100 - o.shade); arrange(l);
    ovInto(n, l, true);
    var w = n.offsetWidth, h = n.offsetHeight, f = Math.min(1, (line ? 350 : 206) / w, 174 / h), z = line ? clamp(f, .6, .78) : f * [.8, .9, 1][o.size];
    panels[0].parentNode.style.webkitMaskImage = panels[0].parentNode.style.maskImage = line && f < .6 ? 'linear-gradient(90deg,#000 280px,transparent 350px)' : '';
    n.style.transform = (line ? 'translateY(' + (27 - h * z) / 2 + 'px) ' : '') + 'scale(' + z + ')';
    panels.forEach(function (p, i) { p.style.opacity = i !== l || !any ? 0 : o.on ? 1 : .45; });
    if (S.listening !== 'overlay') { txt(O.keysub, KEYS.overlay.c ? 'Click the keys to change them' : 'No shortcut set'); keyCaps(O.keys, KEYS.overlay); }
  }

  // ------------------------------------------------------------------ shortcuts
  function keyCaps(at, k) { var h = k.c ? keyText(k).split('+').map(function (t) { return '<span class="a-cap2">' + esc(t) + '</span>'; }).join('') : '<span class="a-cap2">Set</span>'; if (at.last !== h) { at.last = h; at.innerHTML = h; } }
  function listen(id) {
    stopListening(); S.listening = id;
    var at = id === 'overlay' && S.page === 'overlay' ? O.keys : hkCells[id]; at.last = ''; at.innerHTML = '<span class="a-cap2 wait">Press keys…</span>';
    if (at === O.keys) { txt(O.keysub, 'Esc keeps the old one, Backspace removes it'); }
  }
  function stopListening() { if (!S.listening) { return; } S.listening = null; if (O.keys) { O.keys.last = ''; } drawHotkeys(); }
  document.addEventListener('keydown', function (e) {
    if (closed || !seen || !touched || e.isComposing) { return; }
    var c = /^Key[A-Z]$/.test(e.code) ? e.code.slice(3) : /^Digit\d$/.test(e.code) ? e.code.slice(5) : /^F\d+$/.test(e.code) ? e.code : '', m = [e.ctrlKey && 'Ctrl', e.altKey && 'Alt', e.shiftKey && 'Shift', e.metaKey && 'Win'].filter(Boolean).join('+'), id = S.listening;
    if (id) {
      if (e.key === 'Tab') { stopListening(); refresh(); return; }
      e.preventDefault(); e.stopPropagation();
      if (e.key === 'Escape') { stopListening(); refresh(); return; }
      if (e.key === 'Backspace') { KEYS[id].c = ''; stopListening(); refresh(); return; }
      if (!c) { return; }
      if (!m && c.length < 2) { toast('Hold Ctrl, Alt, Shift or Win with it, or use an F-key'); return; }
      Object.keys(KEYS).forEach(function (k) { if (k !== id && KEYS[k].c === c && KEYS[k].m === m) { KEYS[k].c = ''; } });
      KEYS[id].m = m; KEYS[id].c = c; stopListening(); refresh(); return;
    }
    if (!S.hotkeys || !c || /^(INPUT|TEXTAREA)$/.test(e.target.tagName) && e.target.type !== 'range') { return; }
    Object.keys(KEYS).forEach(function (k) {
      if (KEYS[k].c !== c || KEYS[k].m !== m) { return; }
      e.preventDefault();
      if (k === 'eco' || k === 'balanced' || k === 'performance') { setMode(['eco', 'balanced', 'performance'].indexOf(k)); }
      if (k === 'cycle') { setMode((S.mode + 1) % 3); }
      if (k === 'max') { setFan(cur().fan === 'max' ? 'auto' : 'max'); if (S.page === 'fans') { measure(true); } }
      if (k === 'bench') { if (B.phase === 'Idle') { go('bench'); startRun(); } else { stopRun(); } }
      if (k === 'overlay') { if (!S.ov.on) { S.ov.on = true; pinned = true; } else if (S.page !== 'overlay' && !S.ov.always && !pinned) { pinned = true; } else { S.ov.on = false; pinned = false; } refresh(); }
    });
  });

  // ------------------------------------------------------------------ settings
  var ST, hkCells = {}, keySeg, gpuSeg, gfxSeg, hzSeg, pollSeg, hkOpen = false, gdOpen = false;
  function buildSettings() {
    var opt = function (name, sub, slot, o) { o = o || {}; return '<div class="a-opt"' + (o.id ? ' data-r="' + o.id + '"' : '') + '><div class="a-row"><div><div class="a-lab"' + (o.nid ? ' data-r="' + o.nid + '"' : '') + '>' + name + '</div>' + (sub === null ? '' : '<div class="a-sub' + (o.mono ? ' m" style="font-size:11px' : '') + '"' + (o.sid ? ' data-r="' + o.sid + '"' : '') + '>' + sub + '</div>') + (o.more || '') + '</div>' + (o.mid || '') + '<i data-r="' + slot + '"></i></div>' + (o.after || '') + '</div>'; }, pen = function (id, tip) { return '<button type="button" class="a-pencil" data-r="' + id + '" title="' + tip + '" aria-label="' + tip + '"></button>'; };
    ST = page('settings', '<div class="a-head"><span class="a-title">Settings</span><span class="a-mono">board 8C58</span></div><div class="a-scroll"><div class="a-sec first">OMEN KEY</div><div class="a-lab">The OMEN key</div><div style="margin-top:8px" data-r="key"></div><div class="a-row" style="margin-top:8px"><span class="a-cap"><i class="a-dot"></i>OMEN key auto-detected</span><button type="button" class="a-link" data-r="learn" title="Click, then press the key you want to bind">Relearn</button></div><input class="a-field" data-r="cmd" maxlength="500" placeholder="Command line, e.g. steam://open/bigpicture" aria-label="Command the OMEN key starts" hidden>' +
      '<div style="height:12px"></div>' + opt('Take over the OMEN key', 'Stops the vendor key handler and its logon task', 'suppress') + opt('Hotkeys', '', 'hotkeys', { sid: 'hksub', mono: 1, mid: pen('hkpen', 'Change the shortcuts'), after: '<div data-r="hkpanel" style="margin:8px 0 -4px" hidden></div>' }) +
      '<div class="a-sec">POWER</div>' + opt('GPU power', 'Follows the mode', 'gpu', { sid: 'gpusub' }) + opt('Eco on battery', 'Restores your mode when plugged in', 'ecobat') + opt('Sync Windows power mode', 'Efficiency · Balanced · Best performance', 'sync') + opt('Thermal guard', null, 'guard', { mid: pen('gdpen', 'Change the rule'), more: '<div class="a-guard" data-r="gd"></div><div class="a-sub" style="margin-top:6px" data-r="gdrel"></div>' }) +
      '<div class="a-sec">DISPLAY</div>' + opt('Graphics', 'Takes effect after a restart', 'gfx', { sid: 'gfxsub' }) + opt('Refresh rate', 'Built-in display', 'hz') + opt('Lowest refresh rate on battery', 'Back to your choice when plugged in', 'lowhz') + '<div class="a-sec">DRIVER</div>' + opt('Hardware driver', 'PawnIO 2.2.0 · CPU temperature and power limits', 'driver') +
      '<div class="a-sec">APP</div>' + opt('Temperature in the tray', 'CPU temperature drawn on the tray icon', 'tray') + opt('Benchmark progress', 'Warm-up, countdown and result over the game', 'pill') + opt('Keyboard lighting controls', 'Turn off for a white-only backlight. Fn still switches it', 'lightpage') + opt('Start with Windows', 'Scheduled task, no prompt at logon', 'autostart') + opt('Sensor refresh', 'While the window is open. Faster costs a little battery', 'poll') +
      '<div class="a-opt"><div class="a-row"><div><div class="a-lab">Uninstall</div><div class="a-sub">Resets to default then quits</div></div><button type="button" class="a-link last" data-r="reset">Reset</button></div></div>' + opt('Check for updates', VERSION + ' · checked today', 'autoupd', { sid: 'updsub', mono: 1, mid: '<button type="button" class="a-link" data-r="upd">Check now</button>' }) + '</div>' +
      '<div class="a-sfoot"><button type="button" class="a-link" data-r="diag">Diagnostics</button><button type="button" class="a-link" data-r="issue">Report Issue</button><button type="button" class="a-link" data-r="log">Log</button><button type="button" class="a-link x" data-r="exit">Exit Ohman</button><a href="https://github.com/P4R1H/Ohman" title="Star Ohman on GitHub" aria-label="Star Ohman on GitHub">' + ico(P('M12 3.2 L14.7 8.9 L20.9 9.7 L16.4 14 L17.5 20.2 L12 17.2 L6.5 20.2 L7.6 14 L3.1 9.7 L9.3 8.9 Z'), 1.8, '2 1.7 20 20') + '</a></div>', 'a-settings');
    var host2 = function (slot) { var d = document.createElement('div'); d.style.flex = 'none'; return put(ST[slot], d); };
    keySeg = seg(ST.key, ['Cycle', 'Panel', 'Max fan', 'Run', 'Off'], 'c', ['Next mode', 'Open this window', 'Toggle max fan', 'Start a command of your choice', null], function (i) { S.key = i; refresh(); });
    gpuSeg = seg(host2('gpu'), ['Base', 'Boost', 'Max', 'Auto'], 'r', null, function (i) { S.gpu = i; refresh(); });
    gfxSeg = seg(host2('gfx'), ['Hybrid', 'Discrete'], 'r', null, function (i) { S.gfx = i; txt(ST.gfxsub, i ? 'Discrete after the next restart' : 'Takes effect after a restart'); });
    hzSeg = seg(host2('hz'), ['60', '120 Hz'], 'r', null, function (i) { S.hz = i; }); hzSeg.buttons.forEach(function (b) { b.style.fontFamily = '"Ohman Mono",monospace'; b.style.fontSize = '11.5px'; });
    pollSeg = seg(host2('poll'), ['0.5s', '1s', '2s'], 'r', null, function (i) { S.poll = i; });
    [['suppress', 'suppress', 'Take over the OMEN key'], ['hotkeys', 'hotkeys', 'Hotkeys'], ['ecobat', 'ecoBat', 'Eco on battery'], ['sync', 'sync', 'Sync Windows power mode'], ['guard', 'guard', 'Thermal guard'], ['lowhz', 'lowHz', 'Lowest refresh rate on battery'], ['driver', 'driver', 'Hardware driver'], ['tray', 'tray', 'Temperature in the tray'], ['pill', 'pill', 'Benchmark progress'], ['lightpage', 'lightPage', 'Keyboard lighting controls'], ['autostart', 'autostart', 'Start with Windows'], ['autoupd', 'autoUpd', 'Check for updates by itself']].forEach(function (t) {
      put(ST[t[0]], toggle(t[2], 1, function () { return S[t[1]]; }, function (v) { S[t[1]] = v; refresh(); }));
    });
    [ST.learn, ST.diag, ST.issue, ST.log].forEach(function (n) { link(n, onlyReal); });
    link(ST.reset, function () { location.hash = ''; toast('That one needs the real app'); }); link(ST.upd, function () { txt(ST.updsub, VERSION + ' · just now'); }); link(ST.exit, close);
    link(ST.hkpen, function () { hkOpen = !hkOpen; stopListening(); drawSettings(); }); link(ST.gdpen, function () { gdOpen = !gdOpen; drawSettings(); });
  }
  function drawHotkeys() {
    var g = {}, o = [], add = function (m, t) { if (!g[m]) { g[m] = []; o.push(m); } g[m].push(t); }, a = KEYS.eco, b = KEYS.balanced, p = KEYS.performance;
    if (a.c && b.c && p.c && a.m === b.m && b.m === p.m && (a.c + b.c + p.c).length === 3) { add(a.m, a.c + '/' + b.c + '/' + p.c + ' modes'); } else { [a, b, p].forEach(function (k) { if (k.c) { add(k.m, k.c + ' ' + k.w); } }); }
    ['max', 'bench', 'overlay', 'cycle'].forEach(function (k) { if (KEYS[k].c) { add(KEYS[k].m, KEYS[k].c + ' ' + KEYS[k].w); } });
    txt(ST.hksub, o.map(function (m) { return (g[m].length > 1 ? (m ? m + ': ' : '') : m ? m + '+' : '') + g[m].join(', '); }).concat(S.key < 4 ? 'Fn+F12 ' + ['cycles', 'Ohman', 'max fan', 'runs a command'][S.key] : []).join(' · '));
    if (!ST.hkpanel.firstChild) { ['eco', 'balanced', 'performance', 'max', 'cycle', 'bench', 'overlay'].forEach(function (k) { var n = node('<button type="button" class="a-hkrow"><span>' + KEYS[k].n + '</span><span></span></button>'); link(n, function () { listen(k); }); hkCells[k] = n.lastChild; ST.hkpanel.appendChild(n); }); }
    Object.keys(hkCells).forEach(function (k) { if (S.listening !== k) { var h = '<span class="a-cap2"' + (KEYS[k].c ? '' : ' style="color:var(--desc)"') + '>' + (esc(keyText(KEYS[k])) || 'none') + '</span>'; if (hkCells[k].last !== h || !hkCells[k].firstChild || hkCells[k].firstChild.className.indexOf('wait') > 0) { hkCells[k].last = h; hkCells[k].innerHTML = h; } } });
  }
  function drawSettings() {
    keySeg.select(S.key, true); show(ST.cmd, S.key === 3); gpuSeg.select(S.gpu, true); gfxSeg.select(S.gfx, true); hzSeg.select(S.hz, true); pollSeg.select(S.poll, true);
    txt(ST.gpusub, ['Neither', 'PPAB', 'Custom TGP + PPAB', 'Follows the mode'][S.gpu]);
    drawHotkeys(); show(ST.hkpanel, hkOpen);
    [[ST.hkpen, hkOpen], [ST.gdpen, gdOpen]].forEach(function (t) { var h = '<svg viewBox="3 3 18 18"><path d="' + (t[1] ? TICK : PENCIL) + '"/></svg>'; if (t[0].last !== h) { t[0].last = h; t[0].innerHTML = h; } });
    show(ST.gdpen, S.guard); show(ST.gd, S.guard); show(ST.gdrel, S.guard);
    if (ST.gd.className !== (gdOpen ? 'a-guard edit' : 'a-guard')) { ST.gd.className = gdOpen ? 'a-guard edit' : 'a-guard'; }
    var k = JSON.stringify(S.gd) + gdOpen;
    if (ST.gd.last !== k) {
      ST.gd.last = k; ST.gd.innerHTML = 'When CPU <button type="button">' + S.gd.cpu + '°</button> for a minute, turn fans <button type="button">' + S.gd.fan + '</button> for <button type="button">' + S.gd.hold + '</button>'; txt(ST.gdrel, 'Lets go once the CPU is under ' + (S.gd.cpu - 13) + '°');
      var vals = { cpu: [90, 92, 95, 98], fan: ['max', '5100 rpm', '4600 rpm', '4000 rpm'], hold: ['30 s', '1 min', '2 min', '5 min'] };
      ['cpu', 'fan', 'hold'].forEach(function (f, i) { var n = ST.gd.querySelectorAll('button')[i]; n.tabIndex = gdOpen ? 0 : -1; link(n, function () { if (!gdOpen) { return; } var a = vals[f]; S.gd[f] = a[(a.indexOf(S.gd[f]) + 1) % a.length]; drawSettings(); }); });
    }
  }
  // Closing it leaves the tray behind, and the tray brings it back.
  var tray;
  function close() {
    closed = true; win.style.opacity = 0; win.style.pointerEvents = 'none'; if (B.phase !== 'Idle') { stopRun(); } drawFloat();
    setTimeout(function () { win.style.visibility = 'hidden'; tray = node('<button type="button" class="a-tray"><i></i>Open Ohman</button>'); box.appendChild(tray); link(tray, function () { box.removeChild(tray); closed = false; win.style.visibility = ''; win.style.opacity = ''; win.style.pointerEvents = ''; go('home'); }); }, 170);
  }

  // ------------------------------------------------------------------ all of it together
  var DRAW = { home: drawHome, fans: drawFans, keyboard: drawKeyboard, bench: drawBench, overlay: drawOverlay, settings: drawSettings }, seen = true, touched = false;
  function refresh() {
    if (navs.keyboard.hidden === S.lightPage) { navs.keyboard.hidden = !S.lightPage; placePill(true); }
    DRAW[S.page](); if (S.page === 'home') { paintKeys(miniKeys, true); }
    drawFloat();
  }
  buildHome(); buildFans(); buildKeyboard(); buildBench(); buildOverlay(); buildSettings();
  pages.home.el.classList.add('on'); navs.home.className = 'on'; attr(navs.home, 'aria-current', 'page');
  win.addEventListener('pointerdown', function () { touched = true; }, true); win.addEventListener('focusin', function () { touched = true; });

  function start() {
    var pic = host.querySelector('.shot'), note = document.querySelector('.app-note');
    host.appendChild(box); document.body.appendChild(float); accent();
    box.style.visibility = 'hidden'; box.style.position = 'absolute';
    // every page is drawn once while hidden, so that its pills and lines have somewhere to start from
    Object.keys(DRAW).forEach(function (k) { S.page = k; DRAW[k](); }); S.page = 'home';
    fit(); refresh(); measure(false);
    if (pic) { host.removeChild(pic); }
    box.style.position = ''; box.style.visibility = ''; if (note) { note.hidden = false; }
    window.addEventListener('resize', function () { fit(); drawFloat(); });
    if (window.IntersectionObserver) { new IntersectionObserver(function (e) { seen = e[e.length - 1].isIntersecting; drawFloat(); }).observe(box); }
    var last = 0, lastFx = 0;
    setInterval(function () {
      var t = now(); if (closed || !seen || document.hidden) { return; }
      if (t - last >= [500, 1000, 2000][S.poll] - 60 && !gaming()) { last = t; step(); refresh(); }
      if (S.light > 1 && S.light < 5 && !REDUCED) { phase += Math.min(.25, (t - lastFx) / 1000) * [.35, .6, 1, 1.6, 2.4][S.speed - 1]; if (S.page === 'keyboard') { paintKeys(bigKeys); } else if (S.page === 'home' && miniLive) { paintKeys(miniKeys, true); } }
      lastFx = t;
    }, 120);
  }
  var f = document.fonts;
  if (!f || !f.load) { start(); return; }
  Promise.all(['400 14px "Ohman Sans"', '500 14px "Ohman Sans"', '600 14px "Ohman Sans"', '400 11px "Ohman Mono"', '500 11px "Ohman Mono"'].map(function (s) { return f.load(s); })).then(start, start);
})();
