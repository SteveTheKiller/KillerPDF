/* Translations for the two corpus pages, whose text changes with every release.
   Translations are looked up by the English sentence with its numbers and dates taken out, for example
   "KillerPDF {1} saved {2} PDFs across the three main collections." A new release report that reuses a
   sentence is translated as soon as it is written, and a paragraph with a new sentence stays English until
   i18n/<language>-corpus.js has it. Inline tags appear in the sentence without their attributes.
   Load after kp-tabs.js and before kp.js. */
(function () {
  'use strict';
  var VERSION = '3';
  var me = document.currentScript.getAttribute('src');
  function file(lang) { return me.replace(/[^\/]*$/, '') + 'i18n/' + lang + '-corpus.js?v=' + VERSION; }
  var tables = window.KPDF_CORPUS_L10N = window.KPDF_CORPUS_L10N || {};
  var MONTHS = 'January February March April May June July August September October November December'.split(' ');
  var TOKEN = new RegExp('\\b(' + MONTHS.join('|') + ') (\\d{1,2}), (\\d{4})\\b|\\b\\d{4}-\\d{2}-\\d{2}\\b|\\d+(?:[.,]\\d+)*', 'g');
  var BLOCKS = '.outline a,.tabs .tab,.sb-tabs .on,.eyebrow,.results-title span,.page-hero p,.results-hero p,.corpus-dl>span:not(.copy-labels),' +
    '.copy-labels span,a.corpus-dl:not(:has(span)),.metric span,h2,h3,.corpus-sec p,.method li,.callout,.result-lead span,dt,dd,' +
    '.provenance-list li span,.source-links a,.baseline-meta,.baseline-note,.results-source,.statusbar .left';

  function escapeText(text) { return text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;'); }

  /* The element's markup with every attribute dropped, and the attributes kept aside in order for each tag. */
  function read(node, kept) {
    return [].map.call(node.childNodes, function (child) {
      if (child.nodeType === 3) return escapeText(child.data);
      if (child.nodeType !== 1) return '';
      var tag = child.tagName.toLowerCase();
      (kept[tag] = kept[tag] || []).push(child.cloneNode(false));
      return '<' + tag + '>' + read(child, kept) + '</' + tag + '>';
    }).join('');
  }

  /* One sentence as its lookup key and the values that were taken out of it. */
  function sentence(text) {
    var values = [];
    var key = text.replace(TOKEN, function (match, month, day, year) {
      values.push(month ? new Date(Date.UTC(+year, MONTHS.indexOf(month), +day)) : match);
      return '{' + values.length + '}';
    });
    return { key: key, values: values };
  }

  function unit(markup) {
    var text = markup.replace(/\s+/g, ' ').trim();
    return (text.indexOf('<') >= 0 ? [text] : text.split(/(?<=[.!?]) (?=[A-Z0-9])/)).map(sentence);
  }

  var units = [];
  [].forEach.call(document.querySelectorAll(BLOCKS), function (node) {
    if (node.hasAttribute('data-i18n') || node.parentNode.closest(BLOCKS)) return;
    var kept = {}, markup = read(node, kept);
    if (/[A-Za-z]{2}/.test(markup)) units.push({ node: node, english: node.innerHTML, kept: kept, parts: unit(markup) });
  });
  [].forEach.call(document.querySelectorAll('.outcome-bar[aria-label]'), function (node) {
    units.push({ node: node, label: node.getAttribute('aria-label'), parts: unit(escapeText(node.getAttribute('aria-label'))) });
  });
  var title = { title: document.title, parts: unit(escapeText(document.title)) };

  function locale(lang) { return (lang === 'zh' ? 'zh-Hant' : lang === 'zh-cn' ? 'zh-Hans' : lang) + '-u-ca-gregory-nu-latn'; }

  /* The translated markup, or null when any sentence of the paragraph is missing. */
  function translate(parts, lang) {
    var table = tables[lang], out = [];
    if (!table) return null;
    for (var i = 0; i < parts.length; i++) {
      // A date on its own needs no translation. It sits in a narrow result card, so it takes the short form.
      var key = parts[i].key, alone = !/[A-Za-z]/.test(key), text = alone ? key : table[key];
      var month = alone ? '2-digit' : 'long', day = alone ? '2-digit' : 'numeric';
      if (text == null) return null;
      out.push(text.replace(/\{(\d+)\}/g, function (all, n) {
        var value = parts[i].values[n - 1];
        return value instanceof Date
          ? new Intl.DateTimeFormat(locale(lang), { year: 'numeric', month: month, day: day, timeZone: 'UTC' }).format(value)
          : value === undefined ? all : value;
      }).replace(/\.\.(?= |$)/g, '.'));   // a Russian or Hungarian date brings its own period
    }
    // Chinese and Japanese sentences follow each other without a space; a step number still gets one.
    return out.reduce(function (all, text) { return all + (/^(ja|zh|zh-cn)$/.test(lang) && !/^\d+\.$/.test(all) ? '' : ' ') + text; });
  }

  function plain(markup) { var box = document.createElement('textarea'); box.innerHTML = markup; return box.value; }

  function write(item, markup) {
    var box = document.createElement('template'), seen = {};
    box.innerHTML = markup;
    [].forEach.call(box.content.querySelectorAll('*'), function (element) {
      var tag = element.tagName.toLowerCase(), source = (item.kept[tag] || [])[seen[tag] = (seen[tag] || 0) + 1, seen[tag] - 1];
      if (source) [].forEach.call(source.attributes, function (a) { element.setAttribute(a.name, a.value); });
    });
    item.node.textContent = '';
    item.node.appendChild(box.content);
  }

  function apply(lang) {
    units.forEach(function (item) {
      var markup = translate(item.parts, lang);
      if (item.label !== undefined) item.node.setAttribute('aria-label', markup === null ? item.label : plain(markup));
      else if (markup === null) item.node.innerHTML = item.english;
      else write(item, markup);
    });
    var named = translate(title.parts, lang);
    document.title = named === null ? title.title : plain(named);
  }

  var wanted = 'en';
  document.addEventListener('kpdf-languagechange', function (event) {
    var lang = wanted = event.detail.lang;
    if (lang === 'en' || tables[lang]) { apply(lang); return; }
    var script = document.createElement('script');
    script.src = file(lang);
    script.onload = script.onerror = function () { if (wanted === lang) apply(lang); };
    document.head.appendChild(script);
  });

  /* Every sentence on the page with a sample of its values, for translating and for checking coverage. */
  window.KPDF_CORPUS_SENTENCES = function () {
    var all = {};
    units.concat(title).forEach(function (item) {
      item.parts.forEach(function (part) { (all[part.key] = all[part.key] || []).push(part.values); });
    });
    return all;
  };

  var saved = null;
  try { saved = localStorage.getItem('kpdf-lang'); } catch (e) {}
  if (saved && saved !== 'en' && /^[a-z]{2}(-[a-z]{2})?$/.test(saved)) {
    document.write('<script src="' + file(saved) + '"><\/script>');
  }
})();
