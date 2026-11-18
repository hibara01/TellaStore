'use strict';

// P2 FIX: إلغاء تخزين صفحات التنقل (كانت تُخزَّن رغم أنها قد تحوي بيانات مستخدم/CSRF — تسريب خصوصية)
// + إصدار جديد للكاش لتنظيف النسخ القديمة + تقييد الكاش على نفس المصدر والردود الناجحة فقط.

var CACHE_VERSION = 'v3';
var STATIC_CACHE = 'tella-static-' + CACHE_VERSION;

// لا نعمل precache للصفحة الرئيسية '/': الـ HTML فيها بيحتوي اسم المستخدم وCSRF token،
// وكان بيتخزن عند أول تثبيت ويتقدّم كـ offline fallback. الـ bundles بتتخزن عند أول طلب فعلي.
var PRECACHE_URLS = [
  '/manifest.json'
];

self.addEventListener('install', function (event) {
  event.waitUntil(
    caches.open(STATIC_CACHE).then(function (cache) {
      // addAll يفشل كليًا لو فشل رابط واحد — نسجّل الفشل لكل رابط على حدة
      return Promise.all(PRECACHE_URLS.map(function (url) {
        return cache.add(url).catch(function () {});
      }));
    }).then(function () {
      return self.skipWaiting();
    })
  );
});

self.addEventListener('activate', function (event) {
  event.waitUntil(
    caches.keys().then(function (cacheNames) {
      return Promise.all(
        cacheNames.map(function (cacheName) {
          if (cacheName !== STATIC_CACHE) {
            return caches.delete(cacheName);
          }
        })
      );
    }).then(function () {
      return self.clients.claim();
    })
  );
});

function isCacheableAsset(pathname) {
  return /\.(css|js|png|jpg|jpeg|webp|svg|ico|woff2?)$/.test(pathname) ||
    pathname.indexOf('/css/') === 0 ||
    pathname.indexOf('/js/') === 0 ||
    pathname.indexOf('/images/') === 0;
}

self.addEventListener('fetch', function (event) {
  var request = event.request;
  if (request.method !== 'GET') return;

  var requestUrl = new URL(request.url);
  // لا نتدخل في الطلبات خارج الموقع إطلاقًا
  if (requestUrl.origin !== self.location.origin) return;

  // صفحات التنقل: الشبكة فقط — لا تُخزَّن أبدًا (بيانات مستخدم/CSRF/طلبات)
  if (request.mode === 'navigate') {
    event.respondWith(
      fetch(request).catch(function () {
        return new Response(
          '<!doctype html><html lang="ar" dir="rtl"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"></head><body style="font-family:sans-serif;text-align:center;padding:3rem"><h1>أنت غير متصل بالإنترنت</h1><p>تأكد من الاتصال وحاول مرة أخرى.</p></body></html>',
          { headers: { 'Content-Type': 'text/html; charset=utf-8' }, status: 503 });
      })
    );
    return;
  }

  // الأصول الثابتة: stale-while-revalidate مع تخزين الردود الناجحة فقط
  if (isCacheableAsset(requestUrl.pathname)) {
    event.respondWith(
      caches.open(STATIC_CACHE).then(function (cache) {
        return cache.match(request).then(function (cached) {
          var fetchPromise = fetch(request).then(function (response) {
            if (response && response.status === 200 && response.type === 'basic') {
              cache.put(request, response.clone());
            }
            return response;
          }).catch(function () { return cached; });
          return cached || fetchPromise;
        });
      })
    );
  }
});
