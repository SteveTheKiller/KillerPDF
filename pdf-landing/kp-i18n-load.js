/* Arabic, Hebrew, Persian, Urdu, Hindi and Indonesian live in their own files under i18n/, so a visitor
   downloads only the language they read. Loaded right after kp-i18n.js: a saved choice is written in
   synchronously here, before kp-site-info.js and kp.js run, and kp.js loads the files on a later switch. */
(function () {
  'use strict';
  var VERSION = '10';
  var SEPARATE = ['ar', 'he', 'fa', 'ur', 'hi', 'id'];
  var RTL = ['ar', 'he', 'fa', 'ur'];
  /* The engine guide pages sit one folder down, so the files are found next to this script, not the page. */
  var me = document.currentScript && document.currentScript.getAttribute('src');
  var base = me ? me.replace(/[^\/]*$/, '') : '';
  function sources(lang) {
    return ['site', 'help'].map(function (part) { return base + 'i18n/' + lang + '-' + part + '.js?v=' + VERSION; });
  }
  window.KPDF_LANG_FILES = {
    separate: SEPARATE,
    rtl: RTL,
    has: function (lang) { return SEPARATE.indexOf(lang) >= 0; },
    isRtl: function (lang) { return RTL.indexOf(lang) >= 0; },
    load: function (lang, done) {
      if (!window.I18N || SEPARATE.indexOf(lang) < 0 || window.I18N[lang]) { done(); return; }
      var list = sources(lang), left = list.length;
      list.forEach(function (src) {
        var script = document.createElement('script');
        script.src = src;
        script.onload = script.onerror = function () {
          left -= 1;
          if (left) return;
          if (window.KILLER_PRIVACY) window.KILLER_PRIVACY.add(lang);
          if (window.I18N[lang] && window.KPDF_SITE_INFO && window.KPDF_SITE_INFO.prepare) window.KPDF_SITE_INFO.prepare(lang);
          done();
        };
        document.head.appendChild(script);
      });
    }
  };
  var saved = null;
  try { saved = localStorage.getItem('kpdf-lang'); } catch (e) {}
  if (saved && SEPARATE.indexOf(saved) >= 0 && window.I18N && !window.I18N[saved]) {
    document.documentElement.setAttribute('dir', RTL.indexOf(saved) >= 0 ? 'rtl' : 'ltr');
    document.documentElement.setAttribute('lang', saved);
    document.write(sources(saved).map(function (src) { return '<script src="' + src + '"><\/script>'; }).join(''));
  }
})();
