/* Side tabs (see landing-side-tabs.css). Load it right after landing-tabs.js, which builds the tabs and
   picks one; this adds the dropdown a phone shows instead, the up and down arrow keys, and brings the
   top of the page back into view when a tab is picked from far down a long one. */
(function () {
  var wrap = document.querySelector('.kp-side.kp-tabbed .features2');
  if (!wrap) return;
  var strip = wrap.querySelector('.tabs'), stage = wrap.querySelector('.feature-stage');
  var tabs = [].slice.call(strip.querySelectorAll('.tab'));
  if (!tabs.length) return;
  strip.setAttribute('aria-orientation', 'vertical');

  /* The dropdown is named by the menu's own link to this page, which is already translated. */
  var pick = document.createElement('select'), here = document.querySelector('.tb-nav a.on');
  pick.className = 'side-pick';
  if (here) { if (!here.id) here.id = 'side-pick-name'; pick.setAttribute('aria-labelledby', here.id); }
  wrap.insertBefore(pick, strip);

  /* All parts of a chapter show, so its list of parts jumps to one, and only a long chapter keeps it. */
  [].forEach.call(stage.querySelectorAll('.t-split'), function (split) {
    var parts = split.querySelectorAll('.t-lead, .t-card, .acc-item');
    split.classList.toggle('many', parts.length > 5);
    [].forEach.call(split.querySelectorAll('.t-nav button'), function (b, n) {
      b.addEventListener('click', function () { if (parts[n]) parts[n].scrollIntoView({ block: 'start' }); });
    });
  });

  /* One entry per tab. A long chapter's parts follow theirs, set in, because a phone has no room for the
     chapter's own list of them. A chapter's intro has the chapter's name, so it needs no second entry. */
  var entries = [];
  tabs.forEach(function (t) {
    var id = t.getAttribute('data-target');
    entries.push({ tab: t });
    [].forEach.call(stage.querySelectorAll('.t-split.many > .t-nav button'), function (b) {
      if (b.closest('[data-panel]').getAttribute('data-panel') !== id || b.textContent.trim() === t.textContent.trim()) return;
      entries.push({ tab: t, part: b });
    });
  });
  entries.forEach(function () { pick.appendChild(document.createElement('option')); });

  /* A part's button also holds its shortcut and arrow, which are hidden there and left out here. */
  function name(e) {
    if (!e.part) return e.tab.textContent.trim();
    var copy = e.part.cloneNode(true);
    [].forEach.call(copy.querySelectorAll('.kbd, .chev'), function (x) { x.parentNode.removeChild(x); });
    return '\u00a0\u00a0\u00a0\u00a0' + copy.textContent.trim();
  }
  /* A name too long for the narrowest phones is set smaller, so it still reads whole (landing-tab-pick.js does the same). */
  var pen = document.createElement('canvas').getContext('2d');
  function shrink() {
    pick.style.fontSize = '';
    if (!pick.clientWidth || pick.selectedIndex < 0) return;
    var css = getComputedStyle(pick), room = pick.clientWidth - parseFloat(css.paddingLeft) - parseFloat(css.paddingRight);
    pen.font = css.font;
    var wide = pen.measureText(pick.options[pick.selectedIndex].text.trim()).width;
    if (room > 0 && wide > room) pick.style.fontSize = Math.max(11, Math.floor(parseFloat(css.fontSize) * room / wide * 10) / 10) + 'px';
  }
  function sync() {
    entries.forEach(function (e, n) {
      var label = name(e);
      if (pick.options[n].text !== label) pick.options[n].text = label;
      /* The tab's own entry, unless one of its parts is the one picked. */
      if (!e.part && e.tab.classList.contains('on') && entries[Math.max(pick.selectedIndex, 0)].tab !== e.tab) pick.selectedIndex = n;
    });
    tabs.forEach(function (t) { t.tabIndex = t.classList.contains('on') ? 0 : -1; });
    shrink();
  }
  sync();
  new ResizeObserver(shrink).observe(wrap);
  pick.addEventListener('change', shrink);
  document.fonts.ready.then(shrink);
  /* Picking a tab moves its class, and a language change rewrites the labels. */
  var watch = new MutationObserver(sync);
  watch.observe(strip, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['class'] });
  entries.forEach(function (e) { if (e.part) watch.observe(e.part, { subtree: true, childList: true, characterData: true }); });

  /* A link to a part further down its page (#part, or a Help page's ?open=N) scrolls to that part once
     the page has its final size. */
  window.addEventListener('load', function () {
    var id = decodeURIComponent(location.hash.slice(1)), part = id && document.getElementById(id);
    if (!id && new URLSearchParams(location.search).get('open') !== null) part = stage.querySelector('.on > .t-split .acc-item.on');
    part = part && part.closest('.t-card, .acc-item');
    if (!part || !stage.contains(part)) return;
    /* KillerNotes' Help names its topics after the tabs are built, so the link's tab may not be open yet. */
    if (id && !part.closest('[data-panel]').classList.contains('on')) window.kpTabs.follow(id, false);
    part.scrollIntoView({ block: 'start' });
  });

  pick.addEventListener('change', function () {
    var e = entries[pick.selectedIndex];
    e.tab.click();
    if (e.part) e.part.click();
  });
  /* A part stays picked while its text is on screen. Back up at the dropdown the chapter is picked again,
     because picking the same entry twice does nothing and that part could not be opened a second time. */
  new IntersectionObserver(function (seen) {
    if (!seen[seen.length - 1].isIntersecting) return;
    entries.forEach(function (e, n) { if (!e.part && e.tab.classList.contains('on')) pick.selectedIndex = n; });
    shrink();
  }).observe(pick);

  tabs.forEach(function (t, n) {
    t.addEventListener('click', function () {
      var top = document.querySelector('.content-scroll').getBoundingClientRect().top;
      if (stage.getBoundingClientRect().top < Math.max(top, 0)) stage.scrollIntoView({ block: 'start' });
    });
    t.addEventListener('keydown', function (e) {
      var to = { ArrowDown: (n + 1) % tabs.length, ArrowUp: (n + tabs.length - 1) % tabs.length, Home: 0, End: tabs.length - 1 }[e.key];
      if (to === undefined) return;
      e.preventDefault();
      tabs[to].click();
      tabs[to].focus();
    });
  });
})();
