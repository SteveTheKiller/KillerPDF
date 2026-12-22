/* Keyboard and screen reader support for the MCP page's tabs. Family copy, keep every site's file identical.
   Load right after landing-tabs.js, which builds the strip and exposes window.kpTabs. */
(function () {
  var strip = document.querySelector('.features2 .tabs');
  if (!strip || !window.kpTabs) return;
  var tabs = [].slice.call(strip.querySelectorAll('.tab'));

  tabs.forEach(function (t) {
    var id = t.getAttribute('data-target'), panel = document.getElementById(id);
    if (!panel) return;
    t.id = 'tab-' + id;
    t.setAttribute('aria-controls', id);
    panel.setAttribute('role', 'tabpanel');
    panel.setAttribute('aria-labelledby', t.id);
  });

  /* Only the open tab is a Tab stop; the arrows reach the others. */
  function stops() {
    tabs.forEach(function (t) { t.tabIndex = t.getAttribute('aria-selected') === 'true' ? 0 : -1; });
  }
  new MutationObserver(stops).observe(strip, { subtree: true, attributes: true, attributeFilter: ['aria-selected'] });
  stops();

  strip.addEventListener('keydown', function (e) {
    var at = tabs.indexOf(document.activeElement), last = tabs.length - 1, to;
    if (at < 0 || e.altKey || e.ctrlKey || e.metaKey) return;
    /* KillerBench's kb.js swaps the arrows itself right to left and marks the event. */
    var step = getComputedStyle(strip).direction === 'rtl' && !e.kbFlipped ? -1 : 1;
    if (e.key === 'ArrowRight') to = at + step;
    else if (e.key === 'ArrowLeft') to = at - step;
    else if (e.key === 'Home') to = 0;
    else if (e.key === 'End') to = last;
    else return;
    e.preventDefault();
    to = to < 0 ? last : to > last ? 0 : to;
    tabs[to].click();
    tabs[to].focus();
  });

  /* A link to a section inside a tab opens the tab on load; this also scrolls to the section. */
  var want = decodeURIComponent(location.hash.slice(1));
  if (want && !tabs.some(function (t) { return t.getAttribute('data-target') === want; })) window.kpTabs.follow(want, true);
}());
