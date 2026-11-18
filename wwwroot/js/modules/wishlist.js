'use strict';
window.Tella = window.Tella || {};
window.Tella.wishlist = (function () {
  // P1 FIX: تحديث الحالة من استجابة الخادم لكل أماكن العرض (كارد + تفاصيل + الشارات)
  function _applyState(productId, isAdded) {
    document.querySelectorAll('.product-card__wishlist[data-product-id="' + productId + '"]').forEach(function (btn) {
      btn.classList.toggle('is-active', isAdded);
      btn.setAttribute('aria-pressed', String(isAdded));
      btn.setAttribute('aria-label', isAdded ? 'إزالة من المفضلة' : 'إضافة للمفضلة');
      var icon = btn.querySelector('i');
      if (icon) {
        icon.classList.toggle('bi-heart-fill', isAdded);
        icon.classList.toggle('bi-heart', !isAdded);
      }
    });

    document.querySelectorAll('.wishlist-btn[data-product-id="' + productId + '"]').forEach(function (btn) {
      var icon = btn.querySelector('i');
      if (icon) {
        icon.classList.toggle('bi-heart-fill', isAdded);
        icon.classList.toggle('bi-heart', !isAdded);
        icon.classList.toggle('text-danger', isAdded);
      }
      var label = btn.querySelector('.wishlist-btn-label');
      if (label) label.textContent = isAdded ? 'في المفضلة' : 'أضف للمفضلة';
      btn.setAttribute('aria-pressed', String(isAdded));
    });
  }

  function _updateCount(count) {
    document.querySelectorAll('.wishlist-count-badge, .wishlist-count').forEach(function (el) {
      el.textContent = count;
      el.style.display = count > 0 ? 'flex' : 'none';
    });
  }

  async function toggleWishlist(productId) {
    try {
      var res = await fetchWithCsrf('/wishlist/toggle/' + productId, { method: 'POST' });
      if (res.redirected || res.status === 401) { location.href = '/account/login'; return null; }
      var data = await res.json();
      if (data.success) {
        _applyState(productId, data.isAdded);
        _updateCount(data.wishlistCount);
        showToast(data.isAdded ? '\u062A\u0645 \u0625\u0636\u0627\u0641\u062A\u0647 \u0644\u0644\u0645\u0641\u0636\u0644\u0629 \u2764\uFE0F' : '\u062A\u0645 \u062D\u0630\u0641\u0647 \u0645\u0646 \u0627\u0644\u0645\u0641\u0636\u0644\u0629', 'info');
        return data;
      }
      showToast(data.message || '\u062A\u0639\u0630\u0631 \u062A\u062D\u062F\u064A\u062B \u0627\u0644\u0645\u0641\u0636\u0644\u0629', 'danger');
      return null;
    } catch (_) {
      showToast('\u062A\u0639\u0630\u0631 \u062A\u062D\u062F\u064A\u062B \u0627\u0644\u0645\u0641\u0636\u0644\u0629\u060C \u062D\u0627\u0648\u0644 \u0645\u0631\u0629 \u0623\u062E\u0631\u0649', 'danger');
      return null;
    }
  }

  return { toggleWishlist: toggleWishlist, applyState: _applyState, updateCount: _updateCount };
})();
