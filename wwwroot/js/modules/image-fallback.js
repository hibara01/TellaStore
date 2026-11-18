'use strict';
(function() {
  // Global image error handler for CDN fallback
  document.addEventListener('error', function(e) {
    var target = e.target;
    if (target.tagName !== 'IMG') return;
    if (target.hasAttribute('data-fallback-attempted')) return;
    
    target.setAttribute('data-fallback-attempted', 'true');
    
    // If the current src is already the fallback, stop
    if (target.src && target.src.includes('no-image')) return;
    
    // Try without CDN transforms (if cloudinary URL)
    if (target.src && target.src.includes('cloudinary')) {
      // Remove transformation parameters and try again with smaller size
      var cleanUrl = target.src.replace(/\/upload\/[^\/]+\//, '/upload/');
      if (cleanUrl !== target.src) {
        target.src = cleanUrl;
        return;
      }
    }
    
    // Last resort: use the inline fallback
    var fallback = target.getAttribute('data-fallback');
    if (fallback) {
      target.src = fallback;
    }
  }, true);
})();
