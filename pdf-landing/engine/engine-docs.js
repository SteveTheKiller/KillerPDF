(function () {
  'use strict';

  var root = document.documentElement;
  var docId = document.body.getAttribute('data-doc') || 'overview';
  var lang = 'en';
  try { lang = localStorage.getItem('kpdf-lang') || 'en'; } catch (e) {}
  var L10N = null;
  var pages = [
    { id: 'overview', title: 'Overview', file: 'index.html', group: 'Engine' },
    { id: 'getting-started', title: 'Getting started', file: 'getting-started.html', group: 'Start here' },
    { id: 'reading-pdfs', title: 'Reading PDFs', file: 'reading-pdfs.html', group: 'Work with documents' },
    { id: 'epub-djvu', title: 'EPUB and DjVu', file: 'epub-djvu.html', group: 'Work with documents' },
    { id: 'color-proofing', title: 'Color and proofing', file: 'color-proofing.html', group: 'Work with documents' },
    { id: 'creating-pdfs', title: 'Creating PDFs', file: 'creating-pdfs.html', group: 'Work with documents' },
    { id: 'editing-pdfs', title: 'Editing PDFs', file: 'editing-pdfs.html', group: 'Work with documents' },
    { id: 'validation', title: 'Validation', file: 'validation.html', group: 'Standards and security' },
    { id: 'signing-encryption', title: 'Signing and encryption', file: 'signing-encryption.html', group: 'Standards and security' },
    { id: 'api', title: 'API guide', file: 'api.html', group: 'Reference' },
    { id: 'architecture', title: 'Architecture', file: 'architecture.html', group: 'Reference' }
  ];
  pages.forEach(function (page) { page.en = page.title; });
  /* A local preview cannot point the address at another file, so it carries the open page as ?doc=. */
  var localPreview = location.protocol === 'file:';
  if (localPreview) {
    var askedDoc = null;
    try { askedDoc = new URLSearchParams(location.search).get('doc'); } catch (e) {}
    if (askedDoc && pageOf(askedDoc)) docId = askedDoc;
  }

  function esc(value) {
    return String(value).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
  }

  function token(kind, value) {
    return '<span class="syntax-' + kind + '">' + esc(value) + '</span>';
  }

  function highlightCode(source, language) {
    var lang = String(language || '').toLowerCase();
    if (lang === 'xml' || lang === 'html') {
      return esc(source).replace(/(&lt;!--[\s\S]*?--&gt;)|(&lt;\/?)([A-Za-z_:][\w:.-]*)([\s\S]*?)(\/?&gt;)/g, function (_, comment, open, name, attributes, close) {
        if (comment) return '<span class="syntax-comment">' + comment + '</span>';
        attributes = attributes.replace(/([A-Za-z_:][\w:.-]*)(\s*=\s*)(&quot;[^&]*?&quot;|'[^']*')/g, '<span class="syntax-attr">$1</span>$2<span class="syntax-string">$3</span>');
        return '<span class="syntax-punctuation">' + open + '</span><span class="syntax-tag">' + name + '</span>' + attributes + '<span class="syntax-punctuation">' + close + '</span>';
      });
    }

    var csharpKeywords = /^(?:abstract|as|async|await|base|bool|break|byte|case|catch|char|checked|class|const|continue|decimal|default|delegate|do|double|else|enum|event|explicit|extern|false|finally|fixed|float|for|foreach|from|get|global|goto|if|implicit|in|int|interface|internal|is|lock|long|namespace|new|null|object|operator|out|override|params|partial|private|protected|public|readonly|record|ref|required|return|sbyte|sealed|set|short|sizeof|stackalloc|static|string|struct|switch|this|throw|true|try|typeof|uint|ulong|unchecked|unsafe|ushort|using|var|virtual|void|volatile|where|while|with|yield)$/;
    var powershellKeywords = /^(?:begin|break|catch|class|continue|data|do|dynamicparam|else|elseif|end|enum|exit|filter|finally|for|foreach|from|function|if|in|param|process|return|switch|throw|trap|try|until|using|while)$/i;
    var pattern = lang === 'powershell'
      ? /#[^\n]*|'(?:''|[^'])*'|"(?:`.|[^"`])*"|\$[A-Za-z_][\w:]*(?:\.[A-Za-z_]\w*)?|\b\d+(?:\.\d+)?\b|\b[A-Za-z_][\w-]*\b|[^\s]/g
      : /\/\*[\s\S]*?\*\/|\/\/[^\n]*|@?\$?"(?:""|\\.|[^"\\])*"|'(?:\\.|[^'\\])'|\b\d+(?:\.\d+)?(?:[fFdDmMuUlL]*)\b|\b[A-Za-z_]\w*\b|[^\s]/g;
    var output = '', last = 0, match;
    while ((match = pattern.exec(source))) {
      output += esc(source.slice(last, match.index));
      var value = match[0], kind = '';
      if (/^(?:\/\/|\/\*|#)/.test(value)) kind = 'comment';
      else if (/^(?:@?\$?"|')/.test(value)) kind = 'string';
      else if (lang === 'powershell' && /^\$/.test(value)) kind = 'variable';
      else if (/^\d/.test(value)) kind = 'number';
      else if ((lang === 'powershell' ? powershellKeywords : csharpKeywords).test(value)) kind = 'keyword';
      else if (lang === 'powershell' && /^[A-Za-z]+-[A-Za-z]/.test(value)) kind = 'function';
      else if (/^[A-Z][A-Za-z0-9_]*$/.test(value)) kind = 'type';
      output += kind ? token(kind, value) : esc(value);
      last = pattern.lastIndex;
    }
    return output + esc(source.slice(last));
  }

  function inline(value) {
    var code = [];
    var text = esc(value).replace(/`([^`]+)`/g, function (_, body) {
      code.push('<code>' + body + '</code>');
      return '\u0000' + (code.length - 1) + '\u0000';
    });
    text = text.replace(/\[([^\]]+)\]\((https?:\/\/[^\s)]+|\/[^\s)]+|[^\s)]+\.html(?:#[^\s)]*)?)\)/g, '<a href="$2">$1</a>');
    text = text.replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>');
    text = text.replace(/\*([^*]+)\*/g, '<em>$1</em>');
    return text.replace(/\u0000(\d+)\u0000/g, function (_, index) { return code[Number(index)]; });
  }

  function slug(value) {
    return value.toLowerCase().replace(/<[^>]*>/g, '').replace(/[^\p{L}\p{N}]+/gu, '-').replace(/^-|-$/g, '');
  }

  function splitCells(line) {
    return line.trim().replace(/^\||\|$/g, '').split('|').map(function (cell) { return cell.trim(); });
  }

  function renderMarkdown(markdown) {
    var lines = markdown.replace(/\r\n?/g, '\n').split('\n');
    var html = [], i = 0, paragraph = [];
    function flushParagraph() {
      if (!paragraph.length) return;
      var cls = html.length === 0 ? ' class="doc-lede"' : '';
      html.push('<p' + cls + '>' + inline(paragraph.join(' ')) + '</p>');
      paragraph = [];
    }
    while (i < lines.length) {
      var line = lines[i];
      if (/^```/.test(line)) {
        flushParagraph();
        var language = line.slice(3).trim(), body = [];
        i++;
        while (i < lines.length && !/^```/.test(lines[i])) { body.push(lines[i]); i++; }
        html.push('<pre data-language="' + esc(language) + '"><code class="language-' + esc(language) + '">' + highlightCode(body.join('\n'), language) + '</code></pre>');
        i++;
        continue;
      }
      var heading = /^(#{1,3})\s+(.+)$/.exec(line);
      if (heading) {
        flushParagraph();
        var level = heading[1].length, label = heading[2], id = slug(label);
        html.push('<h' + level + ' id="' + id + '">' + inline(label) + '</h' + level + '>');
        i++;
        continue;
      }
      if (line.indexOf('|') >= 0 && i + 1 < lines.length && /^\s*\|?\s*:?-+/.test(lines[i + 1])) {
        flushParagraph();
        var headers = splitCells(line), rows = [];
        i += 2;
        while (i < lines.length && lines[i].indexOf('|') >= 0 && lines[i].trim()) { rows.push(splitCells(lines[i])); i++; }
        html.push('<table><thead><tr>' + headers.map(function (cell) { return '<th>' + inline(cell) + '</th>'; }).join('') + '</tr></thead><tbody>' + rows.map(function (row) { return '<tr>' + row.map(function (cell) { return '<td>' + inline(cell) + '</td>'; }).join('') + '</tr>'; }).join('') + '</tbody></table>');
        continue;
      }
      if (/^>\s?/.test(line)) {
        flushParagraph();
        var quote = [];
        while (i < lines.length && /^>\s?/.test(lines[i])) { quote.push(lines[i].replace(/^>\s?/, '')); i++; }
        html.push('<blockquote><p>' + inline(quote.join(' ')) + '</p></blockquote>');
        continue;
      }
      var unordered = /^\s*[-+]\s+(.+)$/.exec(line);
      var ordered = /^\s*\d+\.\s+(.+)$/.exec(line);
      if (unordered || ordered) {
        flushParagraph();
        var tag = unordered ? 'ul' : 'ol', items = [];
        while (i < lines.length) {
          var match = tag === 'ul' ? /^\s*[-+]\s+(.+)$/.exec(lines[i]) : /^\s*\d+\.\s+(.+)$/.exec(lines[i]);
          if (!match) break;
          items.push('<li>' + inline(match[1]) + '</li>');
          i++;
        }
        html.push('<' + tag + '>' + items.join('') + '</' + tag + '>');
        continue;
      }
      if (!line.trim()) flushParagraph(); else paragraph.push(line.trim());
      i++;
    }
    flushParagraph();
    return html.join('\n');
  }

  function themeButtons() {
    return ['dark','light','hc','blood','greed','cyanotic','ectoplasm','decay','malaise','sepulchre','delirium','mourning','trashpolka'].map(function (name) {
      var title = name === 'trashpolka' ? 'Trash Polka' : name.charAt(0).toUpperCase() + name.slice(1);
      return '<button class="swatch sw-' + name + '" data-theme="' + name + '" title="' + title + '"></button>';
    }).join('');
  }

  /* The guide's pages are the site's app-style tabs (kp.css .features2), one link per page. */
  function tabs() {
    return pages.map(function (page) {
      var on = page.id === docId;
      return '<a class="tab' + (on ? ' on' : '') + '" href="' + page.file + '" data-page="' + page.id + '"' + (on ? ' aria-current="page"' : '') + '>' + page.title + '</a>';
    }).join('');
  }

  /* As in kp-tabs.js: the tab before the open one drops its divider, the stage squares its corner
     under a first tab, and a strip wider than the page fades at the edge that has more tabs past it. */
  function markTabs() {
    var strip = document.getElementById('docTabs');
    var all = [].slice.call(strip.children), hit = strip.querySelector('.on');
    all.forEach(function (tab, n) { tab.classList.toggle('before-on', !!all[n + 1] && all[n + 1].classList.contains('on')); });
    document.getElementById('docStage').classList.toggle('first-on', !!all[0] && all[0].classList.contains('on'));
    if (!hit) return;
    if (getComputedStyle(strip).direction === 'rtl') {
      /* The rects are window pixels and the scroll position is page pixels; landing-scale.css sets how they relate. */
      var sr = strip.getBoundingClientRect(), hr = hit.getBoundingClientRect();
      var scale = parseFloat(getComputedStyle(strip).getPropertyValue('--ui-scale')) || 1;
      strip.scrollLeft = Math.min(0, strip.scrollLeft + (hr.right - sr.right) / scale + 40);
    } else strip.scrollLeft = Math.max(0, hit.offsetLeft - 40);
  }

  /* Also as in kp-tabs.js: the stage gets last-on while the last tab is open and reaches the stage's
     right edge, so that corner goes square like the first tab's. */
  function fadeEdges() {
    var strip = document.getElementById('docTabs'), stage = document.getElementById('docStage');
    function update() {
      /* Right-to-left strips start at the right and scroll toward negative scrollLeft. */
      var rtl = getComputedStyle(strip).direction === 'rtl';
      var max = strip.scrollWidth - strip.clientWidth, hiddenLeft = rtl ? max + strip.scrollLeft : strip.scrollLeft;
      strip.classList.toggle('more-left', hiddenLeft > 2);
      strip.classList.toggle('more-right', max - hiddenLeft > 2);
      if (!stage) return;
      var all = strip.querySelectorAll('.tab'), last = all[all.length - 1], edge = false;
      if (last && last.classList.contains('on')) {
        var t = last.getBoundingClientRect(), b = stage.getBoundingClientRect();
        edge = t.width > 0 && (rtl ? t.left <= b.left + 1 : t.right >= b.right - 1);
      }
      stage.classList.toggle('last-on', edge);
    }
    strip.addEventListener('scroll', update, { passive: true });
    window.addEventListener('resize', update);
    window.addEventListener('load', update);
    if (window.MutationObserver) new MutationObserver(update).observe(strip, { childList: true, subtree: true, characterData: true, attributes: true, attributeFilter: ['class'] });
    /* Web fonts that land late resize the tabs without a scroll or resize event. */
    if (window.ResizeObserver) { var ro = new ResizeObserver(update); ro.observe(strip); [].forEach.call(strip.querySelectorAll('.tab'), function (t) { ro.observe(t); }); }
    update();
  }

  function el(tag, cls) { var node = document.createElement(tag); if (cls) node.className = cls; return node; }

  /* Technical's chapter layout (kp-tabs.js sideNav): the parts are listed down the left and the
     picked one shows beside the list. */
  function sideNav(host, items, labelOf, idOf) {
    var split = el('div', 't-split'), nav = el('nav', 't-nav'), view = el('div', 't-view');
    var buttons = items.map(function (it) {
      var button = el('button');
      button.type = 'button';
      button.innerHTML = labelOf(it);
      button.addEventListener('click', function () {
        select(it);
        if (history.replaceState) history.replaceState(null, '', '#' + idOf(it));
      });
      nav.appendChild(button);
      return button;
    });
    items.forEach(function (it) { view.appendChild(it); });
    split.appendChild(nav); split.appendChild(view); host.appendChild(split);
    function select(it) {
      items.forEach(function (x, n) {
        var on = x === it;
        x.classList.toggle('on', on); buttons[n].classList.toggle('on', on);
        if (on) buttons[n].setAttribute('aria-current', 'true'); else buttons[n].removeAttribute('aria-current');
      });
      /* On a phone the list is one row that scrolls sideways, so bring the picked one to its middle. */
      var row = nav.getBoundingClientRect(), one = buttons[items.indexOf(it)].getBoundingClientRect();
      nav.scrollLeft += one.left + one.width / 2 - row.left - row.width / 2;
    }
    host.tSelect = select;
    select(items[0]);
  }

  /* A hash names a section or anything inside one: show that section, and scroll to it if asked. */
  function follow(id, scroll) {
    var target = id && document.getElementById(id);
    var part = target && target.closest && target.closest('.t-card');
    if (!part) return false;
    for (var h = part.parentNode; h; h = h.parentNode) if (h.tSelect) { h.tSelect(part); break; }
    if (scroll) target.scrollIntoView({ block: 'start' });
    return true;
  }

  /* Every guide page: the intro reads across the top of the stage, and each ## section becomes a
     part of the list. The page's own h1 stays for screen readers; the open tab shows its title. */
  function sectionLayout(doc) {
    var lead = el('div', 't-lead'), cards = [], current = null;
    var title = doc.querySelector(':scope > h1');
    [].slice.call(doc.children).forEach(function (node) {
      if (node === title) return;
      if (node.tagName === 'H2') { current = el('section', 't-card'); cards.push(current); }
      (current || lead).appendChild(node);
    });
    if (lead.children.length) doc.appendChild(lead);
    if (cards.length < 2) { cards.forEach(function (card) { doc.appendChild(card); }); return; }
    sideNav(doc, cards,
      function (card) { return card.querySelector('h2').innerHTML; },
      function (card) { return card.querySelector('h2').id; });
  }

  function shell() {
    document.body.innerHTML = '<div class="topbar">' +
      '<a href="../index.html" class="tb-home" title="KillerPDF home"><img class="tb-icon" src="../kp-icon.png" alt="KillerPDF" width="44" height="44"><img class="wm-logo tb-wm" src="../brand/killerpdf-logo-dark-green.svg" alt="KillerPDF"></a>' +
      '<a class="tb-dl" href="https://github.com/SteveTheKiller/KillerPDF/releases/latest/download/KillerPDF.exe"><svg viewBox="0 0 24 24"><path d="M11 4h2v7h3l-4 5-4-5h3V4zM5 18h14v2H5z"></path></svg><span data-i18n="nav_dl">Download</span></a>' +
      '<span class="tb-spacer"></span><nav class="tb-nav"><a href="../help.html">Help</a><a href="../technical.html">Technical</a><a href="./index.html" class="on">Engine</a><a href="../corpus.html">Corpus</a><a href="../about.html">About</a></nav>' +
      '<div class="tgrp" role="group" aria-label="Theme">' + themeButtons() + '</div>' +
      '<div class="acc-fly accent-switch" id="accentSwitch"><button class="acc-toggle" id="accentToggle" aria-haspopup="true" aria-expanded="false" title="Accent color"></button><div class="acc-pop" id="accentPop" hidden role="group" aria-label="Accent color"><span class="acc-pop-label">accent:</span>' +
      '<button class="acc" data-accent="red" style="background:#EA524C;color:#EA524C" title="Red"></button><button class="acc" data-accent="orange" style="background:#E8962C;color:#E8962C" title="Orange"></button><button class="acc" data-accent="yellow" style="background:#EAD900;color:#EAD900" title="Yellow"></button><button class="acc" data-accent="green" style="background:#22BB56;color:#22BB56" title="Green"></button><button class="acc" data-accent="teal" style="background:#1FB8A8;color:#1FB8A8" title="Teal"></button><button class="acc" data-accent="blue" style="background:#50AEE8;color:#50AEE8" title="Blue"></button><button class="acc" data-accent="purple" style="background:#C08FE6;color:#C08FE6" title="Purple"></button><button class="acc" data-accent="magenta" style="background:#FF6CD1;color:#FF6CD1" title="Magenta"></button></div></div></div>' +
      '<div class="shell"><main class="content"><div class="content-scroll"><div class="engine-doc-wrap"><section class="page-hero engine-hero" id="engineHero"></section>' +
      '<section class="features2 engine-tabs"><nav class="tabs" id="docTabs" aria-label="Engine documentation">' + tabs() + '</nav>' +
      '<div class="feature-stage" id="docStage"><article class="engine-doc on" id="engineDoc" data-panel="' + docId + '"><p>Loading documentation...</p></article></div></section></div></div></main></div>' +
      '<footer class="statusbar"><span class="left"><a href="https://github.com/SteveTheKiller/KillerPDF/tree/main/engine">Engine source</a> &middot; <a href="https://www.nuget.org/packages/KillerPdf.Engine">NuGet</a> &middot; MPL 2.0</span><span class="right"><span id="verEgg">v' + window.KPDF_ENGINE_FACTS.version + '</span> &middot; &copy; 2026 <b><a href="https://thekiller.net">Steve the Killer</a></b></span><a class="reddit-community" href="https://www.reddit.com/r/KillerTools/" target="_blank" rel="noopener noreferrer"><svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false"><path d="M12 8c2.648 0 5.028 .826 6.675 2.14a2.5 2.5 0 0 1 2.326 4.36c0 3.59 -4.03 6.5 -9 6.5c-4.875 0 -8.845 -2.8 -9 -6.294l-1 -.206a2.5 2.5 0 0 1 2.326 -4.36c1.646 -1.313 4.026 -2.14 6.674 -2.14l.999 0"/><path d="M12 8l1 -5l6 1"/><path d="M18 4a1 1 0 1 0 2 0a1 1 0 1 0 -2 0"/><path d="M8.5 13a.5 .5 0 1 0 1 0a.5 .5 0 1 0 -1 0"/><path d="M14.5 13a.5 .5 0 1 0 1 0a.5 .5 0 1 0 -1 0"/><path d="M10 17c.667 .333 1.333 .5 2 .5s1.333 -.167 2 -.5"/></svg><span>r/KillerTools</span></a></footer>';
  }

  /* Every page opens like Help and Technical: the kicker over the lockup. Only the overview's lockup
     is its h1, since the other pages keep their own. */
  function hero() {
    var tag = docId === 'overview' ? 'h1' : 'div';
    var kicker = (L10N && L10N.ui && L10N.ui.devguide) || 'Developer guide';
    document.getElementById('engineHero').innerHTML = '<span class="page-title" id="devGuideTitle">' + esc(kicker) + '</span><div class="engine-doc-hero"><img class="engine-doc-mark" src="../killerpdf-engine-icon.png?v=2" alt=""><' + tag + ' class="engine-doc-brand"><span>The</span><img class="wm-logo engine-doc-wordmark" src="../brand/killerpdf-logo-dark-green.svg" alt="KillerPDF"><span>Engine</span></' + tag + '></div>';
  }

  function loadSharedScript(source) {
    var script = document.createElement('script');
    script.async = false;
    script.src = source;
    document.body.appendChild(script);
  }

  function normalizeCurrentFacts(markdown) {
    var facts = window.KPDF_ENGINE_FACTS;
    if (!facts) throw new Error('Engine release facts are missing.');
    function number(value) { return Number(value).toLocaleString('en-US'); }
    if (docId === 'overview') {
      markdown = markdown.replace(/\b\d+\.\d+\.\d+\b/g, facts.version);
    }
    if (docId === 'overview') {
      var rowIndex = 0;
      var values = [facts.sourceFiles, facts.sourceLines, facts.engineTests, facts.corpusPdfs];
      markdown = markdown.replace(/^\|[^\n]+\|$/gm, function (row) {
        var cells = row.split('|');
        if (cells.length !== 4) return row;
        var index = rowIndex++ - 2;
        if (index >= 0 && index < values.length) cells[2] = ' ' + number(values[index]) + ' ';
        return cells.join('|');
      });
    }
    if (docId === 'validation') {
      markdown = markdown.replace(/\b1([\s.,\u00A0]?)43[67]\b/g, number(facts.engineTests));
    }
    return markdown;
  }

  /* Overview layout: the install command and the project numbers sit side by side in a band that
     stays visible, and the remaining sections are listed down the left like every other page's
     parts. Sections are recognized by shape (a code block, a table, a long list), never by heading
     text, so every translated overview gets the same layout. */
  function overviewLayout() {
    var doc = document.getElementById('engineDoc');
    var sections = [], current = null;
    [].slice.call(doc.children).forEach(function (el) {
      if (el.tagName === 'H2') {
        current = document.createElement('section');
        current.className = 't-card';
        doc.insertBefore(current, el);
        sections.push(current);
      }
      if (current) current.appendChild(el);
    });
    if (sections.length < 3) return;
    var band = document.createElement('div');
    band.className = 'overview-band';
    var panels = sections.filter(function (section) {
      var table = section.querySelector('table');
      if (table) statTiles(table);
      if (table || section.querySelector('pre')) {
        section.className = '';
        band.appendChild(section);
        return false;
      }
      var list = section.querySelector('ul');
      if (list) list.className = 'overview-tiles ' + (list.children.length > 10 ? 'three' : 'two');
      return true;
    });
    if (band.children.length) doc.appendChild(band);
    if (!panels.length) return;
    var topics = el('div', 'overview-topics');
    doc.appendChild(topics);
    if (panels.length < 2) { topics.appendChild(panels[0]); return; }
    sideNav(topics, panels,
      function (panel) { return panel.querySelector('h2').innerHTML; },
      function (panel) { return panel.querySelector('h2').id; });
  }

  /* The project-scale table becomes the landing page's stat tiles: value, then measure, with the
     table's own column header kept as the caption. */
  function statTiles(table) {
    var head = table.querySelectorAll('th'), rows = [].slice.call(table.querySelectorAll('tbody tr'));
    var box = document.createElement('div');
    box.className = 'engine-stats';
    rows.forEach(function (row) {
      var cells = row.children, tile = document.createElement('div');
      tile.className = 'engine-stat';
      tile.innerHTML = '<b>' + cells[1].innerHTML + '</b><span>' + cells[0].innerHTML + '</span>';
      box.appendChild(tile);
    });
    var caption = document.createElement('p');
    caption.className = 'overview-caption';
    if (head[1]) caption.innerHTML = head[1].innerHTML;
    table.parentNode.replaceChild(box, table);
    box.parentNode.insertBefore(caption, box.nextSibling);
  }

  function showMarkdown(markdown) {
    markdown = normalizeCurrentFacts(markdown);
    var doc = document.getElementById('engineDoc');
    doc.innerHTML = renderMarkdown(markdown);
    if (docId === 'overview') {
      var repeatedTitle = document.querySelector('#engineDoc > h1:first-child');
      if (repeatedTitle) repeatedTitle.remove();
      overviewLayout();
    } else {
      sectionLayout(doc);
    }
    follow(decodeURIComponent(location.hash.slice(1)), true);
  }

  function loadLocalMarkdown() {
    var frame = document.createElement('iframe');
    frame.hidden = true;
    frame.src = './docs/' + docId + '.md';
    frame.onload = function () {
      try {
        showMarkdown(frame.contentDocument.body.textContent || '');
      } catch (_) {
        showLoadError();
      }
      frame.remove();
    };
    frame.onerror = showLoadError;
    document.body.appendChild(frame);
  }

  function showLoadError() {
    var ui = (L10N && L10N.ui) || {};
    document.getElementById('engineDoc').innerHTML = '<div class="doc-error"><strong>' + (ui.loadErrorTitle || 'The guide could not be loaded.') + '</strong><p>' + (ui.loadErrorBody || 'Open this page through the KillerPDF website or a local web server.') + '</p></div>';
  }

  function applyDocsL10n() {
    var l10n = window.KPDF_ENGINE_DOCS_L10N;
    if (!l10n || l10n.lang !== lang) return;
    L10N = l10n;
    // The guide has its own translation here, so the page takes that language's script fonts and reading direction.
    document.documentElement.setAttribute('lang', lang === 'zh' ? 'zh-Hant' : (lang === 'zh-cn' ? 'zh-Hans' : lang));
    document.documentElement.setAttribute('dir', /^(ar|he|fa|ur)$/.test(lang) ? 'rtl' : 'ltr');
    var ui = l10n.ui || {};
    pages.forEach(function (page) {
      if (ui.titles && ui.titles[page.id]) page.title = ui.titles[page.id];
      if (ui.groups && ui.groups[page.group]) page.group = ui.groups[page.group];
    });
    if (lang === 'sl' && ui.titles && ui.titles[docId]) document.title = docTitle(pageOf(docId));
    document.getElementById('docTabs').innerHTML = tabs();
    markTabs();
    var kicker = document.getElementById('devGuideTitle');
    if (kicker && ui.devguide) kicker.textContent = ui.devguide;
    if (ui.nav) {
      var navLinks = document.querySelectorAll('.tb-nav a');
      var navKeys = ['help', 'technical', 'engine', 'corpus', 'about'];
      [].forEach.call(navLinks, function (link, index) {
        if (ui.nav[navKeys[index]]) link.textContent = ui.nav[navKeys[index]];
      });
    }
    var sourceLink = document.querySelector('.statusbar .left a');
    if (sourceLink && ui.engineSource) sourceLink.textContent = ui.engineSource;
    if (l10n.docs && l10n.docs[docId]) showMarkdown(l10n.docs[docId]);
  }

  function loadDocsL10n() {
    if (lang === 'en' || !/^[a-z]{2}(-[a-z]{2})?$/.test(lang)) return;
    var script = document.createElement('script');
    script.async = false;
    script.src = './docs-i18n/' + lang + '.js?v=10';
    script.onload = applyDocsL10n;
    document.body.appendChild(script);
  }

  function pageOf(id) {
    for (var i = 0; i < pages.length; i++) if (pages[i].id === id) return pages[i];
    return null;
  }

  function docTitle(page) {
    var ui = (L10N && L10N.ui) || {};
    if (lang === 'sl' && ui.titles && ui.titles[page.id]) return ui.titles[page.id] + ' | The KillerPDF.Engine';
    return page.id === 'overview' ? 'The KillerPDF.Engine developer guide' : page.en + ' | The KillerPDF.Engine';
  }

  /* The guide page a link points at, if it is one of ours in this folder. */
  function pageFromHref(href) {
    var url;
    try { url = new URL(href, location.href); } catch (e) { return null; }
    if (url.protocol !== location.protocol || url.host !== location.host) return null;
    var dir = location.pathname.replace(/[^\/]*$/, '');
    if (url.pathname.slice(0, dir.length) !== dir) return null;
    var name = url.pathname.slice(dir.length) || 'index.html';
    for (var i = 0; i < pages.length; i++) if (pages[i].file === name) return { page: pages[i], hash: url.hash };
    return null;
  }

  function loadDoc() {
    var local = L10N && L10N.docs && L10N.docs[docId];
    if (local) { showMarkdown(local); return; }
    if (window.KPDF_ENGINE_DOCS && window.KPDF_ENGINE_DOCS[docId]) { showMarkdown(window.KPDF_ENGINE_DOCS[docId]); return; }
    var wanted = docId;
    fetch('./docs/' + docId + '.md', { credentials: 'same-origin' })
      .then(function (response) { if (!response.ok) throw new Error('HTTP ' + response.status); return response.text(); })
      .then(function (markdown) { if (wanted === docId) showMarkdown(markdown); })
      .catch(function () {
        if (window.location.protocol === 'file:') loadLocalMarkdown(); else showLoadError();
      });
  }

  /* Switching tabs swaps only the article: the page, its scroll position, and the strip stay put.
     The address follows along, so Back, Forward, bookmarks, and reloads still land on the right page. */
  function addressFor(page, hash) {
    if (!localPreview) return page.file + (hash || '');
    var url = new URL(location.href);
    url.searchParams.set('doc', page.id);
    url.hash = hash || '';
    return url.href;
  }

  function currentPage() {
    if (localPreview) {
      var asked = new URLSearchParams(location.search).get('doc');
      var page = pageOf(asked) || pageOf(document.body.getAttribute('data-doc-file') || '');
      if (page) return { page: page, hash: location.hash };
    }
    return pageFromHref(location.href);
  }

  function openPage(page, hash, push) {
    if (push) {
      try { history.pushState({ doc: page.id }, '', addressFor(page, hash)); }
      catch (e) { location.href = page.file + (hash || ''); return; }
    }
    docId = page.id;
    document.body.setAttribute('data-doc', docId);
    document.title = docTitle(page);
    var canonical = document.querySelector('link[rel="canonical"]');
    if (canonical) canonical.href = 'https://killerpdf.net/engine/' + (docId === 'overview' ? '' : page.file);
    [].forEach.call(document.querySelectorAll('#docTabs .tab'), function (tab) {
      var on = tab.getAttribute('data-page') === docId;
      tab.classList.toggle('on', on);
      if (on) tab.setAttribute('aria-current', 'page'); else tab.removeAttribute('aria-current');
    });
    markTabs();
    hero();
    document.getElementById('engineDoc').setAttribute('data-panel', docId);
    loadDoc();
    if (!hash) {
      var strip = document.getElementById('docTabs');
      if (strip.getBoundingClientRect().top < 0) strip.scrollIntoView({ block: 'start' });
    }
  }

  function routeClicks() {
    document.addEventListener('click', function (event) {
      if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
      var link = event.target.closest && event.target.closest('a[href]');
      if (!link || link.target || !(link.closest('#docTabs') || link.closest('#engineDoc'))) return;
      var hit = pageFromHref(link.href);
      if (!hit) return;
      if (hit.page.id === docId) {
        /* A section link on this page is an ordinary hash change; the open tab itself does nothing. */
        if (!hit.hash) event.preventDefault();
        return;
      }
      event.preventDefault();
      openPage(hit.page, hit.hash, true);
    });
    window.addEventListener('popstate', function () {
      var hit = currentPage();
      if (hit && hit.page.id !== docId) openPage(hit.page, hit.hash, false);
    });
  }

  var fileDoc = document.body.getAttribute('data-doc') || 'overview';
  shell();
  document.body.setAttribute('data-doc-file', fileDoc);
  document.body.setAttribute('data-doc', docId);
  if (docId !== fileDoc) document.title = docTitle(pageOf(docId));
  document.body.classList.add('kp-tabbed');
  hero();
  markTabs();
  fadeEdges();
  /* Fonts and the hero change the strip's layout after this point, so bring the open tab into view again. */
  window.addEventListener('load', markTabs);
  window.addEventListener('hashchange', function () { follow(decodeURIComponent(location.hash.slice(1)), true); });
  if (history.replaceState) try { history.replaceState({ doc: docId }, ''); } catch (e) {}
  routeClicks();
  loadDoc();
  loadDocsL10n();
  loadSharedScript('../kp-i18n.js?v=40');
  loadSharedScript('../kp-i18n-load.js?v=9');
  loadSharedScript('../trash-polka.js?v=2');
  loadSharedScript('../kp.js?v=31');
})(window);
