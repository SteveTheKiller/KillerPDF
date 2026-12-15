/* Checksums: the hero's button opens the dialog with every download's SHA-256. Escape and the Close
   button are the dialog's own; a click on the dimmed page around it closes it too. */
(function () {
  var dialog = document.getElementById('sums');
  if (!dialog || typeof dialog.showModal !== 'function') return;
  document.querySelectorAll('.sums-open').forEach(function (button) {
    button.addEventListener('click', function () { dialog.showModal(); });
  });
  dialog.addEventListener('click', function (e) {
    if (e.target !== dialog) return;
    var box = dialog.getBoundingClientRect();
    var inside = e.clientX >= box.left && e.clientX <= box.right && e.clientY >= box.top && e.clientY <= box.bottom;
    if (!inside) dialog.close();
  });
})();
