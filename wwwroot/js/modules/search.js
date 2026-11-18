'use strict';
window.Tella = window.Tella || {};
window.Tella.search = (function () {
  var _suggestTimer = null;
  var _suggestIndex = -1;

  function closeSearchSuggest() {
    var list = document.getElementById('search-suggest-list');
    var input = document.getElementById('navbarSearchInput');
    if (list) { list.hidden = true; list.innerHTML = ''; }
    if (input) input.setAttribute('aria-expanded', 'false');
    _suggestIndex = -1;
  }

  async function loadSearchSuggest(term) {
    var list = document.getElementById('search-suggest-list');
    var input = document.getElementById('navbarSearchInput');
    if (!list || !input) return;

    var trimmed = (term || '').trim();
    if (trimmed.length < 2) { closeSearchSuggest(); return; }

    try {
      var res = await fetch('/products/search-suggest?term=' + encodeURIComponent(trimmed));
      if (!res.ok) { closeSearchSuggest(); return; }
      var items = await res.json();
      if (!items || items.length === 0) { closeSearchSuggest(); return; }

      list.innerHTML = items.map(function (it, i) {
        // P2 FIX: إسكيب البيانات القادمة من الخادم (slug/صورة) لمنع الحقن عبر السمات
        var img = it.image || '';
        var safeImg = /^https?:\/\/|^\//.test(img) ? escapeHtml(img).replace(/"/g, '&quot;').replace(/'/g, '%27') : '';
        return '<li role="option" data-index="' + i + '" data-url="/products/' + encodeURIComponent(it.slug || '') + '">'
          + (safeImg ? '<span class="ss-thumb" style="background-image:url(\'' + safeImg + '\')"></span>' : '<span class="ss-thumb"></span>')
          + '<span class="ss-name">' + escapeHtml(it.name) + '</span>'
          + '<span class="ss-price">' + Number(it.basePrice).toLocaleString('ar-EG') + ' ج</span>'
          + '</li>';
      }).join('');
      list.hidden = false;
      input.setAttribute('aria-expanded', 'true');
      _suggestIndex = -1;

      list.querySelectorAll('li').forEach(function (li) {
        li.addEventListener('click', function () {
          var url = li.getAttribute('data-url');
          if (url) window.location.href = url;
        });
      });
    } catch (_) {
      closeSearchSuggest();
    }
  }

  function escapeHtml(str) {
    var div = document.createElement('div');
    div.textContent = str || '';
    return div.innerHTML;
  }

  function initSearchAutocomplete() {
    var input = document.getElementById('navbarSearchInput');
    if (!input) return;

    input.addEventListener('input', function () {
      clearTimeout(_suggestTimer);
      var val = this.value;
      _suggestTimer = setTimeout(function () { loadSearchSuggest(val); }, 250);
    });

    input.addEventListener('keydown', function (e) {
      var list = document.getElementById('search-suggest-list');
      if (!list || list.hidden) return;
      var items = list.querySelectorAll('li');
      if (!items.length) return;

      if (e.key === 'ArrowDown') {
        e.preventDefault();
        _suggestIndex = Math.min(_suggestIndex + 1, items.length - 1);
      } else if (e.key === 'ArrowUp') {
        e.preventDefault();
        _suggestIndex = Math.max(_suggestIndex - 1, 0);
      } else if (e.key === 'Enter' && _suggestIndex >= 0) {
        e.preventDefault();
        var url = items[_suggestIndex].getAttribute('data-url');
        if (url) window.location.href = url;
        return;
      } else if (e.key === 'Escape') {
        closeSearchSuggest();
        return;
      } else {
        return;
      }

      items.forEach(function (li) { li.classList.remove('active'); });
      if (items[_suggestIndex]) {
        items[_suggestIndex].classList.add('active');
        items[_suggestIndex].scrollIntoView({ block: 'nearest' });
        input.value = items[_suggestIndex].querySelector('.ss-name')?.textContent || input.value;
      }
    });

    document.addEventListener('click', function (e) {
      var bar = document.getElementById('navbar-search-bar');
      if (bar && !bar.contains(e.target)) closeSearchSuggest();
    });
  }

  function toggleSearchBar() {
    var bar = document.getElementById('navbar-search-bar');
    if (!bar) return;
    var open = bar.classList.contains('show') || bar.classList.contains('open');
    var toggleBtn = document.getElementById('searchToggleBtn');
    if (open) {
      bar.classList.remove('show', 'open');
      toggleBtn?.setAttribute('aria-expanded', 'false');
      closeSearchSuggest();
    } else {
      bar.classList.add('show', 'open');
      toggleBtn?.setAttribute('aria-expanded', 'true');
      setTimeout(function () { bar.querySelector('input')?.focus(); }, 50);
    }
  }

  return {
    closeSearchSuggest: closeSearchSuggest,
    loadSearchSuggest: loadSearchSuggest,
    escapeHtml: escapeHtml,
    initSearchAutocomplete: initSearchAutocomplete,
    toggleSearchBar: toggleSearchBar
  };
})();
