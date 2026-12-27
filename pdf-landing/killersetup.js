/* The KillerSetup download on every Killer app site, in every language. Family copy, keep every site's file identical.
   The English text is in the pages. Load after the site's own i18n files and before its main script:
   <script src="killersetup.js?v=1" data-app="KillerScan"></script> */
(function () {
  var tag = document.currentScript, app = (tag && tag.getAttribute('data-app')) || 'KillerPDF';
  var keys = ['kset_get', 'kset_for', 'kset_linux', 'kset_only', 'kset_lead', 'kset_sub'];
  var texts = {
  };
  /* Killendar names its Chinese locales zh-CN and zh-TW; the other sites use zh-cn and zh. */
  var alias = { 'zh-cn': 'zh-CN', zh: 'zh-TW' };
  function add(locale) {
    var into = I18N[locale] || I18N[alias[locale]];
    if (!into || !texts[locale]) return;
    /* On the MCP page the button offers KillerMCP, and there is no Linux tab. */
    var name = document.querySelector('.mcp-download') ? 'KillerMCP' : app;
    keys.forEach(function (key, i) { into[key] = texts[locale][i].replace('{app}', name); });
  }
  if (typeof I18N !== 'undefined') Object.keys(texts).forEach(add);
  /* KillerPDF loads some languages the first time they are picked. */
  var late = window.KPDF_LANG_FILES;
  if (late) {
    var load = late.load;
    late.load = function (lang, done) { load(lang, function () { add(lang); done(); }); };
  }
  /* The Linux button opens the Linux tab. */
  document.querySelectorAll('.kset-linux').forEach(function (link) {
    link.addEventListener('click', function (e) {
      var panel = document.querySelector(link.getAttribute('href')), tab = panel && document.getElementById(panel.getAttribute('aria-labelledby'));
      if (!tab) return;
      e.preventDefault();
      tab.click();
      (document.getElementById('features-title') || tab).scrollIntoView({ behavior: 'smooth' });
    });
  });
}());
