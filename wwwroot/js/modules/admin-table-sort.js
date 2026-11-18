'use strict';
(function() {
  function makeSortable(table) {
    var thead = table.querySelector('thead');
    if (!thead) return;
    var headers = thead.querySelectorAll('th');
    headers.forEach(function(th, colIndex) {
      if (th.getAttribute('data-sortable') === 'false') return;
      th.style.cursor = 'pointer';
      th.style.userSelect = 'none';
      th.setAttribute('role', 'columnheader');
      th.setAttribute('aria-sort', 'none');
      
      // Add sort icon
      var icon = document.createElement('i');
      icon.className = 'bi bi-arrow-down-up sort-icon';
      icon.style.cssText = 'margin-right:0.4rem;font-size:0.75rem;opacity:0.4;vertical-align:middle';
      th.appendChild(icon);
      
      th.addEventListener('click', function() {
        var tbody = table.querySelector('tbody');
        if (!tbody) return;
        var rows = Array.from(tbody.querySelectorAll('tr'));
        var isAsc = th.getAttribute('aria-sort') === 'ascending';
        var newSort = isAsc ? 'descending' : 'ascending';
        
        rows.sort(function(a, b) {
          var aVal = (a.cells[colIndex]?.textContent || '').trim();
          var bVal = (b.cells[colIndex]?.textContent || '').trim();
          var aNum = parseFloat(aVal.replace(/[^0-9.\-]/g, ''));
          var bNum = parseFloat(bVal.replace(/[^0-9.\-]/g, ''));
          var useNum = !isNaN(aNum) && !isNaN(bNum);
          if (useNum) {
            return newSort === 'ascending' ? aNum - bNum : bNum - aNum;
          }
          return newSort === 'ascending' ? aVal.localeCompare(bVal, 'ar') : bVal.localeCompare(aVal, 'ar');
        });
        
        rows.forEach(function(row) { tbody.appendChild(row); });
        
        headers.forEach(function(h) {
          h.setAttribute('aria-sort', 'none');
          var ic = h.querySelector('.sort-icon');
          if (ic) { ic.className = 'bi bi-arrow-down-up sort-icon'; ic.style.opacity = '0.4'; }
        });
        th.setAttribute('aria-sort', newSort);
        if (icon) {
          icon.className = 'bi bi-arrow-' + (newSort === 'ascending' ? 'down' : 'up') + ' sort-icon';
          icon.style.opacity = '1';
        }
      });
    });
  }

  document.addEventListener('DOMContentLoaded', function() {
    document.querySelectorAll('table[data-sortable="true"]').forEach(makeSortable);
  });
})();
