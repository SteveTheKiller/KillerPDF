/* Tabs that don't all fit in one row become a dropdown (see landing-tab-pick.css; family copy, keep every
   site's file identical). Load it after the script that builds the page's tabs, and before the i18n script.
   It works for the page's own tabs and for the front page's Linux distributions. The tabs stay the ones that
   open a page: picking an entry clicks its tab. A page with its tabs down the side (body.kp-side) has a
   dropdown of its own from landing-side-tabs.js. */
(function () {
  [].forEach.call(document.querySelectorAll('body:not(.kp-side) .features2 > .tabs, .lin-os'), function (strip, n) {
    var pick = document.createElement('select');
    pick.className = 'tab-pick';
    pick.hidden = true;

    function tabs() { return [].slice.call(strip.children); }
    function open(t) { return t.classList.contains('on') || t.getAttribute('aria-selected') === 'true'; }

    /* Its name is the heading over the tabs, or else the menu's link to this page. Both are translated already. */
    var section = strip.closest('[aria-labelledby]:not([role="tabpanel"])');
    var name = strip.matches('.lin-os') ? strip.parentNode.querySelector('h3')
      : section ? document.getElementById(section.getAttribute('aria-labelledby'))
      : document.querySelector('.tb-nav a.on') || document.querySelector('.tb-mcp-link');
    if (name) {
      if (!name.id) name.id = 'tab-pick-name-' + n;
      pick.setAttribute('aria-labelledby', name.id);
    }
    strip.parentNode.insertBefore(pick, strip);

    /* Hidden tabs keep their widths, so they are measured the same way whichever of the two shows. */
    function fits() {
      var css = getComputedStyle(strip), row = strip.getBoundingClientRect().width;
      /* The rects are window pixels and the padding is page pixels; landing-scale.css sets how they relate. */
      var room = row - (parseFloat(css.paddingLeft) + parseFloat(css.paddingRight)) * row / (strip.offsetWidth || 1);
      return tabs().reduce(function (sum, t) { return sum + t.getBoundingClientRect().width; }, 0) <= room + 0.5;
    }
    /* A name too long for the narrowest phones is set smaller, so it still reads whole. */
    var pen = document.createElement('canvas').getContext('2d');
    function shrink() {
      pick.style.fontSize = '';
      if (pick.hidden || pick.selectedIndex < 0) return;
      var css = getComputedStyle(pick), room = pick.clientWidth - parseFloat(css.paddingLeft) - parseFloat(css.paddingRight);
      pen.font = css.font;
      var wide = pen.measureText(pick.options[pick.selectedIndex].text).width;
      if (room > 0 && wide > room) pick.style.fontSize = Math.max(11,Math.floor(parseFloat(css.fontSize) * room / wide * 10) / 10) + 'px';
    }
    function choose() {
      var fit = fits(), held = document.activeElement;
      if (fit === pick.hidden) { shrink(); return; }
      var had = held === pick || strip.contains(held);
      pick.hidden = fit;
      strip.classList.toggle('tabs-picked', !fit);
      shrink();
      /* Turning the phone swaps the two, and the keyboard stays where it was. */
      if (had) (fit ? tabs().filter(open)[0] || strip.children[0] : pick).focus({ preventScroll: true });
    }
    function sync() {
      var all = tabs();
      while (pick.options.length > all.length) pick.remove(pick.options.length - 1);
      all.forEach(function (t, i) {
        var label = t.textContent.trim();
        if (!pick.options[i]) pick.appendChild(document.createElement('option'));
        if (pick.options[i].text !== label) pick.options[i].text = label;
        if (open(t)) pick.selectedIndex = i;
      });
      shrink();
    }
    sync();
    choose();

    pick.addEventListener('change', function () { var t = tabs()[pick.selectedIndex]; if (t) t.click(); });
    /* Picking a tab moves its class, and a language change rewrites the labels. */
    new MutationObserver(sync).observe(strip, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['class', 'aria-selected'] });
    /* A new label, a font that lands late and a turned phone all change a width. */
    var sized = new ResizeObserver(choose);
    sized.observe(strip);
    tabs().forEach(function (t) { sized.observe(t); });
  });
})();
