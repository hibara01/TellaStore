(function() {
  var meta = document.querySelector('meta[name="sentry-dsn"]');
  if (!meta) return;

  var dsn = meta.getAttribute('content');
  if (!dsn) return;

  window.addEventListener('error', function(e) {
    var data = {
      message: e.message || String(e),
      filename: e.filename,
      lineno: e.lineno,
      colno: e.colno,
      url: location.href,
      userAgent: navigator.userAgent
    };

    var payload = JSON.stringify(data);
    if (navigator.sendBeacon) {
      navigator.sendBeacon('/api/client-error', payload);
    } else {
      fetch('/api/client-error', {
        method: 'POST',
        body: payload,
        headers: { 'Content-Type': 'application/json' },
        keepalive: true
      }).catch(function() {});
    }
  });

  window.addEventListener('unhandledrejection', function(e) {
    var data = {
      message: e.reason?.message || String(e.reason || ''),
      url: location.href,
      userAgent: navigator.userAgent
    };

    var payload = JSON.stringify(data);
    if (navigator.sendBeacon) {
      navigator.sendBeacon('/api/client-error', payload);
    }
  });
})();
