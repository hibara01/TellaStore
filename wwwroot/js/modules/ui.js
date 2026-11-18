'use strict';
window.Tella = window.Tella || {};
window.Tella.ui = (function () {
  var toastCounter = 0;
  var RECENTLY_VIEWED_KEY = 'tella_recently_viewed';
  var RECENTLY_VIEWED_MAX = 6;

  // P2 FIX: عزل رسائل التوست/التأكيد من أي HTML قادم من الخادم
  function escapeHtml(str) {
    var div = document.createElement('div');
    div.textContent = str == null ? '' : String(str);
    return div.innerHTML;
  }

  function showToast(message, type) {
    if (type === undefined) type = 'success';
    var container = document.getElementById('toast-container');
    if (!container) {
      container = document.createElement('div');
      container.id = 'toast-container';
      document.body.appendChild(container);
    }
    var icons = { success: 'bi-check-circle-fill', danger: 'bi-x-circle-fill', warning: 'bi-exclamation-triangle-fill', info: 'bi-info-circle-fill' };
    var iconNames = { success: 'success', danger: 'error', warning: 'warning', info: 'info' };
    var id = 'toast-' + (++toastCounter);
    var div = document.createElement('div');
    div.id = id;
    div.className = 'tella-toast';
    div.innerHTML = '<div class="toast-icon ' + (iconNames[type] || 'info') + '"><i class="bi ' + (icons[type] || 'bi-info-circle-fill') + '"></i></div>'
      + '<div class="toast-content">' + escapeHtml(message) + '</div>'
      + '<button class="toast-close" onclick="document.getElementById(\'' + id + '\').classList.add(\'toast-hiding\');setTimeout(function(){var el=document.getElementById(\'' + id + '\');if(el)el.remove()},300)">\u2715</button>';
    container.appendChild(div);
    setTimeout(function () {
      var el = document.getElementById(id);
      if (el) { el.classList.add('toast-hiding'); setTimeout(function () { el.remove(); }, 300); }
    }, 4000);
  }

  function showToastWithUndo(message, onUndo) {
    var container = document.getElementById('toast-container');
    if (!container) {
      container = document.createElement('div');
      container.id = 'toast-container';
      document.body.appendChild(container);
    }
    var id = 'toast-undo-' + (++toastCounter);
    var div = document.createElement('div');
    div.id = id;
    div.className = 'tella-toast toast-undo';
    div.innerHTML = '<div class="toast-icon info"><i class="bi bi-trash"></i></div>'
      + '<div class="toast-content">' + escapeHtml(message) + '</div>'
      + '<button class="toast-undo-btn" onclick="document.getElementById(\'' + id + '\').classList.add(\'toast-hiding\');setTimeout(function(){var el=document.getElementById(\'' + id + '\');if(el)el.remove()},300);window._undoCallbacks&&window._undoCallbacks[\'' + id + '\']&&(window._undoCallbacks[\'' + id + '\']())">تراجع</button>'
      + '<button class="toast-close" onclick="document.getElementById(\'' + id + '\').classList.add(\'toast-hiding\');setTimeout(function(){var el=document.getElementById(\'' + id + '\');if(el)el.remove()},300)">\u2715</button>';
    container.appendChild(div);
    window._undoCallbacks = window._undoCallbacks || {};
    window._undoCallbacks[id] = onUndo;
    setTimeout(function () {
      var el = document.getElementById(id);
      if (el) { el.classList.add('toast-hiding'); setTimeout(function () { el.remove(); delete window._undoCallbacks[id]; }, 300); }
    }, 5000);
  }

  function confirmAction(message) {
    return new Promise(function (resolve) {
      document.getElementById('tella-confirm-modal')?.remove();

      var previousFocus = document.activeElement;
      var modal = document.createElement('div');
      modal.id = 'tella-confirm-modal';
      modal.setAttribute('role', 'alertdialog');
      modal.setAttribute('aria-modal', 'true');
      modal.setAttribute('aria-labelledby', 'tella-confirm-message');
      modal.style.cssText = 'position:fixed;inset:0;z-index:9999;background:rgba(0,0,0,0.5);display:flex;align-items:center;justify-content:center;direction:rtl;';
      modal.innerHTML = '<div style="background:var(--card-background,#fff);color:var(--foreground,#111);border-radius:16px;padding:2rem;max-width:360px;width:90%;text-align:center;box-shadow:0 20px 60px rgba(0,0,0,0.25);">'
        + '<i class="bi bi-exclamation-circle" style="font-size:2rem;color:var(--warning,#D97706)"></i>'
        + '<p id="tella-confirm-message" style="margin:1rem 0 1.5rem;font-size:1rem;line-height:1.6">' + escapeHtml(message) + '</p>'
        + '<div style="display:flex;gap:0.75rem;justify-content:center">'
        + '<button id="tella-confirm-yes" style="padding:0.5rem 1.5rem;background:var(--danger,#DC2626);color:#fff;border:none;border-radius:8px;cursor:pointer;font-size:0.95rem;">\u0646\u0639\u0645\u060C \u062A\u0623\u0643\u064A\u062F</button>'
        + '<button id="tella-confirm-no" style="padding:0.5rem 1.5rem;background:var(--card-background,#f5f5f5);color:var(--foreground,#111);border:1px solid var(--border-color,#e5e7eb);border-radius:8px;cursor:pointer;font-size:0.95rem;">\u0625\u0644\u063A\u0627\u0621</button>'
        + '</div></div>';

      document.body.appendChild(modal);

      function cleanup() {
        modal.removeEventListener('keydown', handleKeydown);
        modal.remove();
        if (previousFocus && typeof previousFocus.focus === 'function') {
          previousFocus.focus();
        }
      }

      function handleKeydown(e) {
        if (e.key === 'Escape') {
          e.preventDefault();
          cleanup();
          resolve(false);
          return;
        }
        if (e.key === 'Tab') {
          e.preventDefault();
          var focusable = modal.querySelectorAll('#tella-confirm-yes, #tella-confirm-no');
          var first = focusable[0];
          var last = focusable[focusable.length - 1];
          if (e.shiftKey) {
            if (document.activeElement === first) {
              last.focus();
            } else {
              first.focus();
            }
          } else {
            if (document.activeElement === last) {
              first.focus();
            } else {
              last.focus();
            }
          }
        }
      }

      modal.addEventListener('keydown', handleKeydown);

      modal.querySelector('#tella-confirm-yes').addEventListener('click', function () {
        cleanup();
        resolve(true);
      });
      modal.querySelector('#tella-confirm-no').addEventListener('click', function () {
        cleanup();
        resolve(false);
      });
      modal.addEventListener('click', function (e) {
        if (e.target === modal) {
          cleanup();
          resolve(false);
        }
      });

      requestAnimationFrame(function () {
        var btn = document.getElementById('tella-confirm-yes');
        if (btn) btn.focus();
      });
    });
  }

  function initInViewAnimations() {
    var els = document.querySelectorAll('.pre-animate');
    if (!els.length || !window.IntersectionObserver) return;

    var observer = new IntersectionObserver(function (entries) {
      entries.forEach(function (entry) {
        if (entry.isIntersecting) {
          entry.target.classList.add('in-view');
          entry.target.classList.remove('pre-animate');
          observer.unobserve(entry.target);
        }
      });
    }, { threshold: 0.15 });

    els.forEach(function (el) { observer.observe(el); });
  }

  function addToRecentlyViewed(productId) {
    try {
      var ids = JSON.parse(localStorage.getItem(RECENTLY_VIEWED_KEY) || '[]');
      ids = ids.filter(function (id) { return id !== productId; });
      ids.unshift(productId);
      ids = ids.slice(0, RECENTLY_VIEWED_MAX);
      localStorage.setItem(RECENTLY_VIEWED_KEY, JSON.stringify(ids));
    } catch (_) {}
  }

  async function loadRecentlyViewed(currentProductId) {
    var section = document.getElementById('recently-viewed-section');
    if (!section) return;
    try {
      var ids = JSON.parse(localStorage.getItem(RECENTLY_VIEWED_KEY) || '[]');
      ids = ids.filter(function (id) { return id !== currentProductId; });
      if (ids.length === 0) { section.remove(); return; }
      var res = await fetch('/products/recently-viewed?ids=' + ids.join(','));
      if (!res.ok) return;
      var html = await res.text();
      if (!html.trim()) { section.remove(); return; }
      section.outerHTML = html;
    } catch (_) { section.remove(); }
  }

  function switchMainImage(url, thumbEl) {
    var main = document.getElementById('mainProductImage');
    if (main) main.src = url;
    document.querySelectorAll('.thumb-item, .img-thumb').forEach(function (t) { t.classList.remove('active'); });
    (thumbEl || window.event?.currentTarget)?.classList.add('active');
  }

  // Page loaded animation
  document.addEventListener('DOMContentLoaded', function() {
    requestAnimationFrame(function() {
      document.body.classList.add('page-loaded');
    });
  });
  
  // Back to top visibility
  window.addEventListener('scroll', function() {
    var btn = document.getElementById('back-to-top');
    if (!btn) return;
    if (window.scrollY > 400) {
      btn.classList.add('visible');
    } else {
      btn.classList.remove('visible');
    }
  });
  
  // Cart item remove animation
  document.addEventListener('click', function(e) {
    var removeBtn = e.target.closest('.cart-item-remove');
    if (removeBtn) {
      var item = removeBtn.closest('.cart-item');
      if (item && !item.classList.contains('removing')) {
        e.preventDefault();
        item.classList.add('removing');
        setTimeout(function() {
          // The default form/action will handle the actual removal
          // This just handles the animation delay
        }, 300);
      }
    }
  });

  // Shared button loading state — prevents double-submit and gives feedback
  function setBtnLoading(btn, isLoading, loadingLabel) {
    if (!btn) return;
    if (isLoading) {
      if (btn.dataset.loading === '1') return;
      btn.dataset.loading = '1';
      btn.dataset.originalHtml = btn.innerHTML;
      btn.disabled = true;
      btn.setAttribute('aria-busy', 'true');
      btn.innerHTML = '<span class="btn-spinner" aria-hidden="true"></span>'
        + (loadingLabel ? '<span class="ms-1">' + loadingLabel + '</span>' : '');
    } else {
      if (btn.dataset.loading !== '1') return;
      btn.disabled = false;
      btn.removeAttribute('aria-busy');
      if (btn.dataset.originalHtml !== undefined) btn.innerHTML = btn.dataset.originalHtml;
      delete btn.dataset.loading;
      delete btn.dataset.originalHtml;
    }
  }

  return {
    showToast: showToast,
    showToastWithUndo: showToastWithUndo,
    confirmAction: confirmAction,
    initInViewAnimations: initInViewAnimations,
    addToRecentlyViewed: addToRecentlyViewed,
    loadRecentlyViewed: loadRecentlyViewed,
    switchMainImage: switchMainImage,
    setBtnLoading: setBtnLoading
  };
})();
