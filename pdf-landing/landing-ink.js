/* Shared by the seven landing sites: the highlighter ink of the Light theme. A heading stands on a marker stroke. The site's
   own stylesheet says which ones, with --marker: 1 while data-yellow-outline is on <html>.
   The shapes are those of the apps (Controls/MarkerStroke.cs in KillerUI): a heading's own words pick its stroke, so it is
   the same on every visit, and one too much like the seven before it is passed over for the next.
   What is the same on every site about thin parts and ink buttons is here too, in the style at the end. */
(function () {
  'use strict';
  var root = document.documentElement, marked = [], waiting = 0;
  var MAY = 'h1, h2, h3, h4, .acc-head, .help-cat, .eyebrow, .engine-kicker, .tb-mcp-accent, .killermcp-accent, .on-marker';
  var INKS = { red: '#FF6F61', orange: '#FF9F33', yellow: '#FFE81A', green: '#6BE45C', teal: '#38DCCB', blue: '#5CC4FF', purple: '#BB80FF', magenta: '#FF7AD0' };

  function hash(s) { var h = 2166136261; for (var i = 0; i < s.length; i++) h = Math.imul(h ^ s.charCodeAt(i), 16777619); return h >>> 0; }
  function random(q) {
    q |= 0;
    return function () {
      q = q + 0x6D2B79F5 | 0;
      var t = Math.imul(q ^ q >>> 15, 1 | q);
      t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t;
      return ((t ^ t >>> 14) >>> 0) / 4294967296;
    };
  }
  /* 0 and 1: length of the left and right end. 2 and 3: how many strands each has. 4 and 5: the shape of each end.
     6: tilt. 7 and 8: thin streaks above and below. */
  function look(key) {
    var r = random(hash(key)), rough = r() < .35, left = rough ? 1 + .2 * r() : .6 + .4 * r(), right = rough ? .55 + .15 * r() : .8 + .35 * r();
    return [left, right, .7 + .3 * r(), .7 + .3 * r(), Math.floor(r() * 6), Math.floor(r() * 6),
      (r() < .5 ? -1 : 1) * (.25 + .75 * r()), Math.floor(r() * 4), Math.floor(r() * 4)];
  }
  function alike(a, b) {
    var d = Math.abs(a[0] - b[0]) * 1.6 + Math.abs(a[1] - b[1]) * 1.6 + Math.abs(a[2] - b[2]) + Math.abs(a[3] - b[3]) + Math.abs(a[6] - b[6]) * .5;
    return d + (a[4] !== b[4] ? .35 : 0) + (a[5] !== b[5] ? .5 : 0) + (a[7] !== b[7] ? .15 : 0) + (a[8] !== b[8] ? .15 : 0) < 1;
  }
  function pick(words, near) {
    var key = words, v = look(key);
    for (var n = 1; n < 40; n++) {
      if (!near.some(function (o) { return alike(v, o); }) && !near.slice(-3).some(function (o) { return o[5] === v[5]; })) break;
      v = look(key = words + '#' + n);
    }
    return key;
  }
  /* How far the ends reach past the words. The fraying is light up to 13 px text and heavy from 20 px. */
  function reach(h, fray) { return [Math.round(4 + h * (.3 + .13 * fray)), Math.round((5 + h * (.5 + .3 * fray)) * 1.15)]; }

  /* back is for a name such as "MCP" after "Killer": the ink begins at the name, and only a few thin strands reach that far
     under the letter before it. */
  function stroke(w, h, key, fray, dx, dy, back) {
    var v = look(key), r = random(hash('ends ' + key)), path = '', k = back / 8.56;
    function u(a, b) { return a + (b - a) * r(); }
    var streaks = h >= 18, top = streaks ? Math.max(1.6, h * (.095 + .035 * fray)) : .6;
    var left = back || 3 + h * (.3 + .15 * fray), right = (4 + h * (.55 + .32 * fray)) * 1.15, tilt = v[6] * Math.min(h * .1, w * .02);
    function add(p) {
      for (var i = 0; i < p.length; i += 2)
        path += (i ? 'L' : 'M') + (p[i] + dx).toFixed(1) + ' ' + (Math.min(h, Math.max(0, p[i + 1] + tilt * (.5 - p[i] / w))) + dy).toFixed(1);
      path += 'Z';
    }
    var x0 = left, x1 = w - right, n = Math.max(3, Math.floor((x1 - x0) / 18)), body = [], i;
    for (i = 0; i <= n; i++) body.push(x0 + (x1 - x0) * i / n, top + (i === 0 || i === n ? 0 : u(-.6, .4)));
    for (i = n; i >= 0; i--) body.push(x0 + (x1 - x0) * i / n, h - top + (i === 0 || i === n ? 0 : u(-.4, .6)));
    add(body);
    var most = Math.min(9 + Math.round(2 * fray), Math.max(5, Math.round((h - 2 * top) / 2.1)));
    [0, 1].forEach(function (a) {
      var m = Math.max(4, Math.round(most * v[2 + a])), step = (h - 2 * top) / m, from = a ? x1 : x0, s = a ? 1 : -1, shape = v[4 + a];
      var long = a ? (4 + h * (.55 + .32 * fray)) * v[1] : Math.min(left, (3 + h * (.3 + .15 * fray)) * v[0]);
      var odd = r() < .5 ? 0 : 1, lone = Math.floor(r() * m);
      for (var i = 0; i < m; i++) {
        var t = i / (m - 1), c = Math.abs(2 * t - 1);
        var e = shape === 0 ? u(.2, 1) : shape === 1 ? 1.05 - .65 * t : shape === 2 ? .4 + .65 * t
          : shape === 3 ? 1.05 - .6 * c : shape === 4 ? .45 + .6 * c : i === lone ? 1.2 : u(.25, .6);
        if (shape > 0 && shape < 5) e *= i % 2 === odd ? u(.4, .6) : u(.85, 1.05);
        if (i === 0 || i === m - 1) e = Math.min(e, .85);
        var y = top + step * (i + .5);
        if (back && !a) {
          var far = from - back * Math.min(1, Math.max(.35, e)), foot = [from + 1, y + step * .5], head = [from + 1, y - step * .5];
          add(i % 2 === odd && !(shape === 5 && i === lone) ? foot.concat(from - 1.2 * k, y, head)
            : foot.concat(from - 1.4 * k, y + .55 * k, far, y + .3 * k, far, y - .3 * k, from - 1.4 * k, y - .55 * k, head));
          continue;
        }
        var tip = from + s * long * e, half = step * .53 * s, end = step * (.3 - .05 * fray) * s;
        var neck = from + s * long * Math.min(.12, e * .5);
        add([from - s, y - half, neck, y - half, tip - s, y - end, tip, y, tip - s, y + end, neck, y + half, from - s, y + half]);
      }
    });
    if (streaks) [0, 1].forEach(function (below) {
      for (var k = 0; k < v[7 + below]; k++) {
        var a = u(x0, x0 + (x1 - x0) * .7), b = Math.min(x1, a + (x1 - x0) * u(.15, .5)), t = .9, y = k % 2 === 0 ? top - .5 : .1;
        if (below) y = h - y - t;
        add([a, y + t / 2, a + 3, y, b - 3, y, b, y + t / 2, b - 3, y + t, a + 3, y + t]);
      }
    });
    return path;
  }

  /* The lines of the words in page pixels, measured from the element's own box. */
  function lines(el) {
    var box = el.getBoundingClientRect(), scale = box.width / el.offsetWidth || 1, range = document.createRange(), found = [];
    range.selectNodeContents(el);
    Array.prototype.forEach.call(range.getClientRects(), function (r) {
      if (!r.width) return;
      var one = { l: (r.left - box.left) / scale, r: (r.right - box.left) / scale, t: (r.top - box.top) / scale, b: (r.bottom - box.top) / scale };
      var last = found[found.length - 1];
      if (last && one.t < (last.t + last.b) / 2) {
        last.l = Math.min(last.l, one.l); last.r = Math.max(last.r, one.r); last.t = Math.min(last.t, one.t); last.b = Math.max(last.b, one.b);
      } else found.push(one);
    });
    return found;
  }

  function draw(m) {
    var el = m.el, w = el.offsetWidth, h = el.offsetHeight;
    if (!w || !h) return;
    var size = parseFloat(getComputedStyle(el).fontSize), fray = Math.min(1, Math.max(0, (size - 13) / 7)), path = '';
    var all = lines(el), one = all.length < 2, room = 0, back = el.matches('.tb-mcp-accent, .killermcp-accent, .mcp-wordmark *') ? size * .38 : 0;
    all.forEach(function (at, i) {
      var top = one ? 0 : Math.max(0, at.t - 1), high = one ? h : Math.min(h, at.b + 1) - top, r = reach(high, fray);
      if (back) r[0] = back;
      if (!room) room = r[1] + 8;
      path += stroke(at.r - at.l + r[0] + r[1], high, m.key + (i ? ' line ' + i : ''), fray, at.l - r[0] + room, top, back);
    });
    el.style.setProperty('--marker-room', -room + 'px');
    el.style.setProperty('--marker-stroke', 'url("data:image/svg+xml,' + encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ' +
      (w + 2 * room) + ' ' + h + '" preserveAspectRatio="none"><path d="' + path + '"/></svg>') + '")');
    el.setAttribute('data-marker', '');
  }

  function clear(m) {
    if (sizes) sizes.unobserve(m.el);
    m.el.removeAttribute('data-marker');
    m.el.style.removeProperty('--marker-room');
    m.el.style.removeProperty('--marker-stroke');
  }

  function asks(el) { return getComputedStyle(el).getPropertyValue('--marker').trim() === '1'; }

  /* Finds the headings again, after the theme, the language or the page has changed. */
  function find() {
    waiting = 0;
    var near = [], before = marked;
    marked = [];
    if (root.hasAttribute('data-yellow-outline')) Array.prototype.forEach.call(document.querySelectorAll(MAY), function (el) {
      if (!asks(el) || (el.parentElement && asks(el.parentElement))) return;
      var key = pick(el.textContent.trim(), near.slice(-7)), old = before.filter(function (m) { return m.el === el; })[0];
      near.push(look(key));
      var m = old || { el: el };
      marked.push(m);
      if (m.key !== key) { m.key = key; draw(m); }
      if (!old && sizes) sizes.observe(el);
    });
    before.forEach(function (m) { if (marked.indexOf(m) < 0) clear(m); });
  }
  function later() { if (!waiting) waiting = setTimeout(find, 60); }

  /* Draws a heading when it appears or changes its size: a tab opened, a window resized, a font loaded. */
  var sizes = window.ResizeObserver && new ResizeObserver(function (seen) {
    seen.forEach(function (s) { marked.forEach(function (m) { if (m.el === s.target) draw(m); }); });
  });

  var ink = 'html[data-yellow-outline] ', style = document.createElement('style');
  style.textContent = '[data-marker]{position:relative;isolation:isolate}' +
    '[data-marker]::before{content:"";position:absolute;inset:0 var(--marker-room);z-index:-1;pointer-events:none;background:var(--accent);' +
    '-webkit-mask:var(--marker-stroke) 0 0/100% 100% no-repeat;mask:var(--marker-stroke) 0 0/100% 100% no-repeat}' +
    /* KillerMCP's name: the stroke goes under the "Killer" before it. */
    /* The MCP page gives it no height, so the stroke would have none. The margins keep its row as high as it was. */
    ink + '.killermcp-accent{--marker:1;padding:0 3px;line-height:1!important;margin-block:-.5em!important;margin-inline-end:.2em!important;color:#24231C!important;text-shadow:none!important;-webkit-text-stroke:0!important}' +
    ':is(.tb-mcp-accent,.killermcp-accent)[data-marker]{isolation:auto}' +
    ':is(.tb-mcp-wordmark,.killermcp-wordmark):has([data-marker]){isolation:isolate}' +
    /* What is thin is dark, never ink: outlines, arrows, and the lines and words of a diagram. */
    ink + ':is(.gh-btn,.brochure-btn,.tb-store,.tb-mcp-link,.tb-more-toggle,.help-link,.sums-close,.theme-toggle:hover,.lang-toggle:hover,.mcp-store,' +
    '.lin-pkg,.lin-copy,.engine-link,.corpus-dl.secondary,.egg-toast,.kbmap-layers .on,.swatch[aria-pressed="true"]){border-color:#24231C!important}' +
    ink + '.install-steps li::before,' + ink + '.t-flow li::after,' + ink + '.t-layers>div::after{border-color:#24231C!important}' +
    ink + '.swatch[aria-pressed="true"]{box-shadow:0 0 0 2px #24231C}' +
    ink + ':is(.side-pick,.contents>summary){--accent:#24231C}' +
    ink + '.content svg [stroke="var(--accent)"]{stroke:#24231C}' +
    ink + '.content svg :is(text,tspan,marker path)[fill="var(--accent)"]{fill:#24231C}' +
    '@media(max-width:765px){' + ink + '.t-nav .on{border-color:#24231C}}' +
    ink + ':focus-visible{outline-color:#24231C!important}' +
    /* Under the mouse the ink gets paler and a dark edge appears. Pressed, it is full ink with a thicker edge. It never gets darker. */
    ink + ':is(.download-btn,.tb-dl):hover{filter:none;background:color-mix(in srgb,var(--btn) 70%,#fff);box-shadow:inset 0 0 0 1px #24231C}' +
    ink + ':is(.download-btn,.tb-dl):active{background:var(--btn);box-shadow:inset 0 0 0 2px #24231C}' +
    /* The dots of the accent menu. */
    Object.keys(INKS).map(function (name) { return ink + '.acc[data-accent="' + name + '" i]{background:' + INKS[name] + '!important;color:' + INKS[name] + '!important}'; }).join('');
  document.head.appendChild(style);
  new MutationObserver(later).observe(root, { attributes: true, attributeFilter: ['data-yellow-outline', 'lang', 'dir'] });
  new MutationObserver(later).observe(document.body, { childList: true, subtree: true, characterData: true });
  find();
})();
