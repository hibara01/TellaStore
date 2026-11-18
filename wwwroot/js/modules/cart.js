'use strict';
window.Tella = window.Tella || {};
window.Tella.cart = (function () {
  var _qtyDebounceTimers = {};

  async function addToCartAjax(variantId, quantity, sourceEl) {
    if (quantity === undefined) quantity = 1;
    if (sourceEl === undefined) sourceEl = null;
    var btn = (sourceEl && sourceEl.tagName === 'BUTTON') ? sourceEl : null;
    if (btn) window.setBtnLoading?.(btn, true);
    try {
      var res = await fetchWithCsrf('/cart/add', {
        method: 'POST',
        body: JSON.stringify({ variantId: variantId, quantity: quantity })
      });
      var data = await res.json();
      if (data.success) {
        updateCartCount(data.cartCount);
        _updateCartTotalsUI(data);
        showToast(data.message || '\u062A\u0645 \u0625\u0636\u0627\u0641\u0629 \u0627\u0644\u0645\u0646\u062A\u062C \u0644\u0644\u0633\u0644\u0629 \u2713', 'success');
        if (sourceEl && window.cartFlyEffect) {
          window.cartFlyEffect(sourceEl);
        }
        return data;
      } else {
        showToast(data.message || '\u062D\u062F\u062B \u062E\u0637\u0623', 'danger');
      }
    } catch (_) {
      showToast('\u062D\u062F\u062B \u062E\u0637\u0623 \u0641\u064A \u0627\u0644\u0627\u062A\u0635\u0627\u0644', 'danger');
    } finally {
      if (btn) window.setBtnLoading?.(btn, false);
    }
  }

  async function updateQuantityAjax(variantId, quantity) {
    var row = document.querySelector('[data-cart-row="' + variantId + '"]');
    if (row) row.classList.add('cart-row-updating');
    try {
      var res = await fetchWithCsrf('/cart/update', {
        method: 'POST',
        body: JSON.stringify({ variantId: variantId, quantity: quantity })
      });
      var data = await res.json();
      if (data.success) {
        updateCartCount(data.cartCount);
        var el = document.querySelector('[data-item-total="' + variantId + '"]');
        if (el) el.textContent = Number(data.itemTotal).toLocaleString('ar-EG') + ' \u062C';

        _updateCartTotalsUI(data);

        var input = document.querySelector('.qty-input[data-variant-id="' + variantId + '"]');
        if (input) input.value = quantity;
      } else {
        showToast(data.message || '\u0627\u0644\u0643\u0645\u064A\u0629 \u0627\u0644\u0645\u0637\u0644\u0648\u0628\u0629 \u063A\u064A\u0631 \u0645\u062A\u0627\u062D\u0629', 'warning');
        setTimeout(function () { location.reload(); }, 1500);
      }
    } catch (_) {
      showToast('\u062E\u0637\u0623 \u0641\u064A \u062A\u062D\u062F\u064A\u062B \u0627\u0644\u0643\u0645\u064A\u0629', 'danger');
    } finally {
      if (row) row.classList.remove('cart-row-updating');
    }
  }

  async function removeFromCartAjax(variantId) {
    var confirmed = await confirmAction('\u0647\u0644 \u062A\u0631\u064A\u062F \u062D\u0630\u0641 \u0647\u0630\u0627 \u0627\u0644\u0645\u0646\u062A\u062C \u0645\u0646 \u0627\u0644\u0633\u0644\u0629\u061F');
    if (!confirmed) return;
    try {
      var res = await fetchWithCsrf('/cart/remove/' + variantId, { method: 'POST' });
      var data = await res.json();
      if (data.success) {
        document.querySelector('[data-cart-row="' + variantId + '"]')?.remove();
        updateCartCount(data.cartCount);
        _updateCartTotalsUI(data);
        if (data.cartCount === 0) location.reload();
        showToastWithUndo('\u062A\u0645 \u062D\u0630\u0641 \u0627\u0644\u0645\u0646\u062A\u062C', function() { addToCartAjax(variantId, 1); });
      }
    } catch (_) {
      showToast('\u062E\u0637\u0623 \u0641\u064A \u062D\u0630\u0641 \u0627\u0644\u0645\u0646\u062A\u062C', 'danger');
    }
  }

  async function clearCart() {
    var confirmed = await confirmAction('\u0647\u0644 \u062A\u0631\u064A\u062F \u062A\u0641\u0631\u064A\u063A \u0627\u0644\u0633\u0644\u0629 \u0628\u0627\u0644\u0643\u0627\u0645\u0644\u061F');
    if (!confirmed) return;
    try {
      var res = await fetchWithCsrf('/cart/clear', { method: 'POST' });
      var data = await res.json();
      if (data.success) { updateCartCount(0); location.reload(); }
    } catch (_) { showToast('\u062D\u062F\u062B \u062E\u0637\u0623', 'danger'); }
  }

  function _updateCartTotalsUI(data) {
    var total = document.getElementById('cart-total');
    if (total) total.textContent = Number(data.cartTotal).toLocaleString('ar-EG') + ' \u062C\u0646\u064A\u0647';

    var subtotalEl = document.getElementById('cart-subtotal');
    if (subtotalEl && data.cartSubTotal !== undefined)
      subtotalEl.textContent = Number(data.cartSubTotal).toLocaleString('ar-EG') + ' \u062C\u0646\u064A\u0647';

    var discountEl = document.getElementById('cart-discount');
    if (discountEl) {
      var row = discountEl.closest('.premium-summary-row');
      if (data.cartDiscount !== undefined && Number(data.cartDiscount) > 0) {
        discountEl.textContent = '\u2212 ' + Number(data.cartDiscount).toLocaleString('ar-EG') + ' \u062C\u0646\u064A\u0647';
        if (row) row.style.display = 'flex';
        else discountEl.style.display = '';
      } else {
        if (row) row.style.display = 'none';
        else discountEl.style.display = 'none';
      }
    }
  }

  function updateCartCount(count) {
    document.querySelectorAll('.cart-count-badge, .navbar-badge[data-badge="cart"]').forEach(function (el) {
      el.textContent = count;
      el.style.display = count > 0 ? 'flex' : 'none';
    });
    localStorage.setItem('cartCount', count);

    if (window.animateCartBadge) {
      window.animateCartBadge(count);
    }
  }

  function debouncedUpdateQty(variantId, value) {
    clearTimeout(_qtyDebounceTimers[variantId]);
    _qtyDebounceTimers[variantId] = setTimeout(function () {
      updateQuantityAjax(variantId, value);
    }, 600);
  }

  function changeQty(delta) {
    var input = document.getElementById('product-qty');
    if (!input) return;
    var val = parseInt(input.value) + delta;
    if (val < 1) val = 1;
    if (val > 99) val = 99;
    input.value = val;
  }

  function animateCartBadge(count) {
    var cartBtns = document.querySelectorAll('.navbar-icon-btn[href="/cart"], .navbar-icon-btn[title="\u0627\u0644\u0633\u0644\u0629"], #mobileCartLink');
    var badges = document.querySelectorAll('.cart-count-badge');

    cartBtns.forEach(function (btn) {
      var icon = btn.querySelector('i');
      if (icon) {
        btn.classList.add('jiggle');
        setTimeout(function () { btn.classList.remove('jiggle'); }, 600);
      }
    });

    badges.forEach(function (b) {
      b.textContent = count;
      b.style.display = count > 0 ? 'flex' : 'none';
      b.classList.remove('badge-pop');
      void b.offsetWidth;
      if (count > 0) b.classList.add('badge-pop');
    });
  }

  function cartFlyEffect(sourceEl) {
    var cartBtn = document.querySelector('.navbar-icon-btn[href="/cart"], .navbar-icon-btn[title="\u0627\u0644\u0633\u0644\u0629"]');
    if (!sourceEl || !cartBtn) return;

    var flyEl = document.createElement('div');
    flyEl.className = 'cart-fly';
    flyEl.innerHTML = '<i class="bi bi-bag-check-fill"></i>';

    var srcRect = sourceEl.getBoundingClientRect();
    var dstRect = cartBtn.getBoundingClientRect();

    flyEl.style.left = (srcRect.left + srcRect.width / 2 - 12) + 'px';
    flyEl.style.top = (srcRect.top + srcRect.height / 2 - 12) + 'px';
    flyEl.style.opacity = '1';
    flyEl.style.transform = 'scale(1)';

    document.body.appendChild(flyEl);

    requestAnimationFrame(function () {
      flyEl.style.left = (dstRect.left + dstRect.width / 2 - 12) + 'px';
      flyEl.style.top = (dstRect.top + dstRect.height / 2 - 12) + 'px';
      flyEl.style.opacity = '0.3';
      flyEl.style.transform = 'scale(0.3)';
    });

    setTimeout(function () { flyEl.remove(); }, 900);
  }

  window.cartFlyEffect = cartFlyEffect;

  return {
    addToCartAjax: addToCartAjax,
    updateQuantityAjax: updateQuantityAjax,
    removeFromCartAjax: removeFromCartAjax,
    clearCart: clearCart,
    _updateCartTotalsUI: _updateCartTotalsUI,
    updateCartCount: updateCartCount,
    debouncedUpdateQty: debouncedUpdateQty,
    changeQty: changeQty,
    animateCartBadge: animateCartBadge,
    cartFlyEffect: cartFlyEffect
  };
})();
