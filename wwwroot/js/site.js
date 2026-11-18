// ============================================================
// Tella Store — site.js v3 (Bridge + DOMContentLoaded)
// Module functions are loaded from wwwroot/js/modules/*.js
// This file bridges them to window for backward compat with
// inline onclick handlers, and runs DOMContentLoaded init.
// ============================================================
'use strict';

(function () {
  // ── Bridge: backward compatibility with inline onclick handlers ──
  window.applyDarkModeState = window.Tella.darkMode?.applyDarkModeState;
  window.toggleDarkMode = window.Tella.darkMode?.toggleDarkMode;

  window.getCsrfToken = window.Tella.csrf?.getCsrfToken;
  window.fetchWithCsrf = window.Tella.csrf?.fetchWithCsrf;

  window.addToCartAjax = window.Tella.cart?.addToCartAjax;
  window.updateQuantityAjax = window.Tella.cart?.updateQuantityAjax;
  window.removeFromCartAjax = window.Tella.cart?.removeFromCartAjax;
  window.clearCart = window.Tella.cart?.clearCart;
  window._updateCartTotalsUI = window.Tella.cart?._updateCartTotalsUI;
  window.updateCartCount = window.Tella.cart?.updateCartCount;
  window.debouncedUpdateQty = window.Tella.cart?.debouncedUpdateQty;
  window.changeQty = window.Tella.cart?.changeQty;
  window.animateCartBadge = window.Tella.cart?.animateCartBadge;
  window.cartFlyEffect = window.Tella.cart?.cartFlyEffect;

  window.toggleWishlist = window.Tella.wishlist?.toggleWishlist;
  window.initProductCards = window.Tella.productCard?.init;

  window.updateNotificationCount = window.Tella.notifications?.updateNotificationCount;
  window.loadNotificationDropdown = window.Tella.notifications?.loadNotificationDropdown;
  window.invalidateNotificationCache = window.Tella.notifications?.invalidateNotificationCache;
  window.markRead = window.Tella.notifications?.markRead;
  window.markAllRead = window.Tella.notifications?.markAllRead;

  window.closeSearchSuggest = window.Tella.search?.closeSearchSuggest;
  window.loadSearchSuggest = window.Tella.search?.loadSearchSuggest;
  window.escapeHtml = window.Tella.search?.escapeHtml;
  window.initSearchAutocomplete = window.Tella.search?.initSearchAutocomplete;
  window.toggleSearchBar = window.Tella.search?.toggleSearchBar;

  window.showToast = window.Tella.ui?.showToast;
  window.showToastWithUndo = window.Tella.ui?.showToastWithUndo;
  window.confirmAction = window.Tella.ui?.confirmAction;
  window.setBtnLoading = window.Tella.ui?.setBtnLoading;
  window.initInViewAnimations = window.Tella.ui?.initInViewAnimations;
  window.switchMainImage = window.Tella.ui?.switchMainImage;
  window.addToRecentlyViewed = window.Tella.ui?.addToRecentlyViewed;
  window.loadRecentlyViewed = window.Tella.ui?.loadRecentlyViewed;

  window.Tella.skeleton = window.Tella.skeleton || {};
  window.showSkeleton = window.Tella.skeleton?.show;
  window.hideSkeleton = window.Tella.skeleton?.hide;

  // Enhanced toggleDarkMode with theme-transition class + error handling
  window.toggleDarkMode = function toggleDarkMode() {
    try {
      localStorage.setItem('theme_set', 'true');
    } catch (_) {
      // localStorage may be unavailable (private browsing, CSP, etc.)
    }
    var newMode = !document.documentElement.classList.contains('dark');
    document.documentElement.classList.add('theme-transition');
    window.applyDarkModeState?.(newMode, true); // true = اختيار صريح من الزائر → يتخزّن في localStorage
    setTimeout(function () {
      document.documentElement.classList.remove('theme-transition');
    }, 500);
  };

  // ── DOMContentLoaded ──
  document.addEventListener('DOMContentLoaded', async function () {

    // Cart count
    try {
      var res = await fetch('/cart/count');
      if (res.ok) {
        var data = await res.json();
        window.updateCartCount?.(data.count);
      }
    } catch (_) {
      var saved = localStorage.getItem('cartCount');
      if (saved && parseInt(saved) > 0) window.updateCartCount?.(parseInt(saved));
    }

    // Wishlist count
    if (document.querySelector('.wishlist-count-badge')) {
      try {
        var res2 = await fetch('/wishlist/count');
        if (res2.ok) {
          var data2 = await res2.json();
          document.querySelectorAll('.wishlist-count-badge, .wishlist-count').forEach(function (el) {
            el.textContent = data2.count;
            el.style.display = data2.count > 0 ? 'flex' : 'none';
          });
        }
      } catch (_) {}
    }

    // Load wishlist IDs client-side to prevent cache privacy leak
    try {
      var res3 = await fetch('/wishlist/ids');
      if (res3.ok) {
        var wishlistIds = await res3.json();
        if (Array.isArray(wishlistIds) && wishlistIds.length > 0) {
          var wishlistSet = new Set(wishlistIds);
          document.querySelectorAll('.product-card__wishlist').forEach(function (btn) {
            var productId = parseInt(btn.dataset.productId, 10);
            if (wishlistSet.has(productId)) {
              btn.classList.add('is-active');
              btn.setAttribute('aria-pressed', 'true');
              btn.setAttribute('aria-label', 'إزالة من المفضلة');
              var icon = btn.querySelector('i');
              if (icon) {
                icon.classList.remove('bi-heart');
                icon.classList.add('bi-heart-fill');
              }
            }
          });
        }
      }
    } catch (_) {}

    // Notifications polling
    if (document.querySelector('.notification-count-badge')) {
      window.updateNotificationCount?.();
      setInterval(function () { window.updateNotificationCount?.(); }, 30000);
    }

    // Mobile menu toggle
    document.querySelectorAll('[data-mobile-menu-toggle]').forEach(function (btn) {
      btn.addEventListener('click', function () {
        document.querySelector('.mobile-menu')?.classList.toggle('open');
      });
    });

    // Search close button
    document.querySelector('.search-close')?.addEventListener('click', function () {
      document.getElementById('navbar-search-bar')?.classList.remove('show', 'open');
    });

    // Search autocomplete
    window.initSearchAutocomplete?.();

    // Dark mode init (reads server CSS variable, localStorage, system preference)
    window.Tella.darkMode?.init();

    // In-view animations
    window.initInViewAnimations?.();

    // Product card interactions (tilt, wishlist beat, add-to-cart)
    window.initProductCards?.();

    // Back to Top
    var backToTopBtn = document.getElementById('back-to-top');
    if (backToTopBtn) {
      backToTopBtn.addEventListener('click', function () {
        window.scrollTo({ top: 0, behavior: 'smooth' });
      });
    }
  });
})();
