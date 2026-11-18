'use strict';
(function() {
  window.Tella = window.Tella || {};

  // NOTE: Page load bar hiding is handled exclusively by _AdminLayout.cshtml
  // to avoid conflicts with inline styles vs CSS class-based approaches.

  window.Tella.skeleton = {
    show: function(container, type) {
      var el = document.querySelector(container);
      if (!el) return;
      el.innerHTML = window.Tella.skeleton._template(type || 'product-grid');
      el.style.display = '';
    },
    
    hide: function(container) {
      var el = document.querySelector(container);
      if (!el) return;
      el.style.display = 'none';
    },
    
    _template: function(type) {
      var html = '';
      if (type === 'product-grid' || type === 'products') {
        html = '<div class="product-grid-skeleton">';
        for (var i = 0; i < 8; i++) {
          html += '<div class="skeleton-card">';
          html += '<div class="skeleton-img"></div>';
          html += '<div class="skeleton-body">';
          html += '<div class="skeleton skeleton-text"></div>';
          html += '<div class="skeleton skeleton-text skeleton-text-sm"></div>';
          html += '<div class="skeleton skeleton-text skeleton-text-xs" style="margin-top:0.75rem"></div>';
          html += '<div class="skeleton-btn" style="margin-top:1rem"></div>';
          html += '</div></div>';
        }
        html += '</div>';
      } else if (type === 'detail') {
        html = '<div class="detail-skeleton">';
        html += '<div class="skeleton-gallery"></div>';
        html += '<div>';
        html += '<div class="skeleton skeleton-text" style="height:2rem;width:80%"></div>';
        html += '<div class="skeleton skeleton-text skeleton-text-sm" style="margin-top:1rem"></div>';
        html += '<div class="skeleton skeleton-text" style="margin-top:2rem"></div>';
        html += '<div class="skeleton skeleton-text"></div>';
        html += '<div class="skeleton skeleton-text skeleton-text-sm"></div>';
        html += '<div class="skeleton-btn" style="margin-top:2rem;height:3.5rem"></div>';
        html += '</div></div>';
      } else if (type === 'cart') {
        html = '<div class="cart-skeleton">';
        for (var i = 0; i < 3; i++) {
          html += '<div style="display:flex;gap:1rem;padding:1rem 0;border-bottom:1px solid var(--border-color)">';
          html += '<div class="skeleton" style="width:100px;height:100px;border-radius:12px;flex-shrink:0"></div>';
          html += '<div style="flex:1">';
          html += '<div class="skeleton skeleton-text" style="width:70%"></div>';
          html += '<div class="skeleton skeleton-text skeleton-text-xs" style="margin-top:0.5rem"></div>';
          html += '<div class="skeleton skeleton-text skeleton-text-sm" style="margin-top:1rem;width:30%"></div>';
          html += '</div></div>';
        }
        html += '</div>';
      }
      return html;
    }
  };
})();
