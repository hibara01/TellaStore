'use strict';
window.Tella = window.Tella || {};
window.Tella.csrf = (function () {
  // الصفحات العامة (Home / Products) بتتخزن في الـ Output Cache ومشتركة بين الزوار،
  // فالـ token اللي جوّه <meta> ممكن يبقى بتاع زائر تاني. عشان كده بنجيب token طازج
  // من /csrf/token مرة واحدة لكل تحميل صفحة ونحتفظ بيه في الذاكرة.
  var cachedToken = '';
  var pending = null;

  function readDomToken() {
    return document.querySelector('meta[name="csrf-token"]')?.getAttribute('content')
      || document.querySelector('input[name="__RequestVerificationToken"]')?.value
      || '';
  }

  // نسخة متزامنة للكود القديم (لوحة الإدارة والـ inline handlers)
  function getCsrfToken() {
    return cachedToken || readDomToken();
  }

  function refreshToken() {
    pending = fetch('/csrf/token', {
      method: 'GET',
      credentials: 'same-origin',
      cache: 'no-store',
      headers: { 'Accept': 'application/json' }
    })
      .then(function (res) {
        if (!res.ok) throw new Error('csrf ' + res.status);
        return res.json();
      })
      .then(function (data) {
        cachedToken = (data && data.token) || '';
        return cachedToken || readDomToken();
      })
      .catch(function () {
        // لو الـ endpoint فشل نرجع للـ token اللي في الصفحة بدل ما نوقف الطلب
        return readDomToken();
      })
      .then(function (token) {
        pending = null;
        return token;
      });
    return pending;
  }

  function ensureToken(force) {
    if (!force && cachedToken) return Promise.resolve(cachedToken);
    if (!force && pending) return pending;
    return refreshToken();
  }

  function send(url, options, token) {
    return fetch(url, Object.assign({}, options, {
      credentials: options.credentials || 'same-origin',
      headers: Object.assign({}, {
        'Content-Type': 'application/json',
        'X-CSRF-TOKEN': token,
        'RequestVerificationToken': token
      }, options.headers || {})
    }));
  }

  async function fetchWithCsrf(url, options) {
    options = options || {};
    var res = await send(url, options, await ensureToken(false));

    // فشل الـ antiforgery بيرجع 400 برد فاضي. نجدّد الـ token ونعيد المحاولة مرة واحدة فقط.
    // (أخطاء الـ validation العادية فيها body فمش بنعيدها.)
    if (res.status === 400) {
      var body = '';
      try { body = await res.clone().text(); } catch (_) { /* ignore */ }
      if (!body) {
        res = await send(url, options, await ensureToken(true));
      }
    }
    return res;
  }

  return { getCsrfToken: getCsrfToken, fetchWithCsrf: fetchWithCsrf, refreshToken: refreshToken };
})();
