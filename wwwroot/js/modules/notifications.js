'use strict';
window.Tella = window.Tella || {};
window.Tella.notifications = (function () {
  var _notifDropdownCache = { html: null, ts: 0 };
  var NOTIF_CACHE_TTL = 15000;

  async function updateNotificationCount() {
    try {
      var res = await fetch('/notifications/count');
      if (!res.ok) return;
      var data = await res.json();
      document.querySelectorAll('.notification-count-badge').forEach(function (el) {
        el.textContent = data.count;
        el.style.display = data.count > 0 ? 'flex' : 'none';
      });
    } catch (_) {}
  }

  async function loadNotificationDropdown(force) {
    if (force === undefined) force = false;
    var c = document.getElementById('notification-dropdown-content');
    if (!c) return;

    var now = Date.now();
    if (!force && _notifDropdownCache.html && (now - _notifDropdownCache.ts) < NOTIF_CACHE_TTL) {
      c.innerHTML = _notifDropdownCache.html;
      return;
    }

    try {
      var res = await fetch('/notifications/dropdown');
      if (!res.ok) throw new Error('HTTP ' + res.status);
      var html = await res.text();
      c.innerHTML = html;
      _notifDropdownCache = { html: html, ts: now };
    } catch (_) {
      c.innerHTML = '<div class="text-center p-4 text-muted">' +
        '<i class="bi bi-wifi-off fs-3 d-block mb-2" aria-hidden="true"></i>' +
        '<small class="d-block mb-2">تعذر تحميل الإشعارات</small>' +
        '<button type="button" class="btn btn-sm btn-link text-decoration-none p-0 small text-accent" onclick="loadNotificationDropdown(true)">إعادة المحاولة</button>' +
        '</div>';
    }
  }

  function invalidateNotificationCache() {
    _notifDropdownCache = { html: null, ts: 0 };
  }

  // P1 FIX: استخدام جسر CSRF مع fallback مباشر بدل الاعتماد على متغير عالمي غير مضمون
  function _post(url) {
    var fn = window.fetchWithCsrf || (window.Tella && window.Tella.csrf && window.Tella.csrf.fetchWithCsrf);
    if (fn) return fn(url, { method: 'POST' });
    return fetch(url, { method: 'POST' });
  }

  async function markRead(id) {
    try {
      await _post('/notifications/markread/' + id);
      invalidateNotificationCache();
      updateNotificationCount();
    } catch (_) {}
  }

  async function markAllRead() {
    try {
      await _post('/notifications/markallread');
      invalidateNotificationCache();
      document.querySelectorAll('.notif-card.unread, .notif-item.unread, .notification-item.unread').forEach(function (el) {
        el.classList.remove('unread', 'is-unread');
        el.querySelector('.tella-notif-new, .tella-notif-dot, .unread-indicator')?.remove();
      });
      document.querySelectorAll('.notification-count-badge').forEach(function (el) {
        el.textContent = '0';
        el.style.display = 'none';
      });
    } catch (_) {
      window.showToast?.('تعذر تعليم الإشعارات كمقروءة', 'danger');
    }
  }

  return {
    updateNotificationCount: updateNotificationCount,
    loadNotificationDropdown: loadNotificationDropdown,
    invalidateNotificationCache: invalidateNotificationCache,
    markRead: markRead,
    markAllRead: markAllRead
  };
})();
