/* Joins short chapters on a side-tab page (body kp-side). Load it right before the script that builds the
   tabs. In the outline, a link with the class sub that names a whole chapter makes that chapter a part of
   the one listed above it: Technical chapters keep their heading as a part's heading, and a Help
   category's topics follow the others. The chapter's id stays on its new place, so old links still work. */
(function () {
  if (!document.body.classList.contains('kp-side')) return;
  var host = null;
  [].slice.call(document.querySelectorAll('.outline a[href^="#"]')).forEach(function (a) {
    var id = a.getAttribute('href').slice(1), part = document.getElementById(id);
    if (!part) return;
    if (!a.classList.contains('sub')) { host = part; return; }
    if (!host) return;
    if (part.matches('.tech-sec')) {
      var h2 = part.querySelector(':scope > h2'), h3 = document.createElement('h3');
      part.removeAttribute('id');
      h3.id = id;
      h3.setAttribute('data-i18n', h2.getAttribute('data-i18n'));
      h3.innerHTML = h2.innerHTML;
      h2.parentNode.replaceChild(h3, h2);
      while (part.firstChild) host.appendChild(part.firstChild);
      part.parentNode.removeChild(part);
    } else if (part.matches('h2.help-cat')) {
      var topics = [], end = host, node = part.nextElementSibling, mark = document.createElement('span');
      while (node && !node.matches('h2.help-cat')) { topics.push(node); node = node.nextElementSibling; }
      while (end.nextElementSibling && !end.nextElementSibling.matches('h2.help-cat')) end = end.nextElementSibling;
      if (!topics.length) return;
      topics.forEach(function (t) { end.parentNode.insertBefore(t, end.nextSibling); end = t; });
      part.parentNode.removeChild(part);
      mark.id = id;
      topics[0].insertBefore(mark, topics[0].firstChild);
    }
  });
})();
