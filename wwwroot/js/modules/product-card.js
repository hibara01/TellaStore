// Product Card Module — تفاعلات الكارد التفاعلية
// Tilt 3D (battery-aware) + Wishlist beat + Color select + Image crossfade + Fly-to-cart + Mini-cart
// يعتمد على: window.toggleWishlist, window.openQuickView, window.addToCartAjax

(function () {
  'use strict';

  var prefersReduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  var isCoarse = window.matchMedia('(pointer: coarse)').matches;
  var SPRING = 'cubic-bezier(0.34, 1.56, 0.64, 1)';

  // Battery awareness — disable tilt when power is low
  var lowBattery = false;
  if (navigator.getBattery) {
    navigator.getBattery().then(function (b) {
      var update = function () { lowBattery = b.level <= 0.2 && !b.charging; };
      update();
      b.addEventListener('levelchange', update);
      b.addEventListener('chargingchange', update);
    }).catch(function () {});
  }

  function getCard(el) { return el.closest('.product-card'); }

  // P2 FIX: تحويل الأرقام العربية (٠-٩ و ۰-۹) لأرقام لاتينية قبل التحليل
  function normalizeDigits(str) {
    return String(str == null ? '' : str)
      .replace(/[\u0660-\u0669]/g, function (d) { return String(d.charCodeAt(0) - 0x0660); })
      .replace(/[\u06F0-\u06F9]/g, function (d) { return String(d.charCodeAt(0) - 0x06F0); });
  }

  function parsePriceText(text) {
    var n = parseFloat(normalizeDigits(text).replace(/[^\d.]/g, ''));
    return isNaN(n) ? null : n;
  }

  function escAttr(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  // P2 FIX: حساب السعر من السعر الأساسي المحفوظ + معدل اللون + معدل المقاس (بدل التراكم الخاطئ)
  function renderCardPrice(card) {
    var finalPriceEl = card.querySelector('.product-card__price-final');
    if (!finalPriceEl) return;
    if (card.dataset.basePrice === undefined) {
      var base = parsePriceText(finalPriceEl.textContent);
      if (base === null) return;
      card.dataset.basePrice = String(base);
    }
    var basePrice = parseFloat(card.dataset.basePrice);
    var colorMod = parseFloat(card.dataset.colorMod) || 0;
    var sizeMod = parseFloat(card.dataset.sizeMod) || 0;
    var newPrice = basePrice + colorMod + sizeMod;
    finalPriceEl.innerHTML = newPrice.toLocaleString('ar-EG') + ' <span class="product-card__price-currency">ج.م.</span>';
  }

  function swapBaseImage(card, newSrc) {
    if (!newSrc) return;
    var img = card.querySelector('.product-card__image');
    if (!img || img.getAttribute('src') === newSrc) return;
    img.removeAttribute('srcset');
    img.removeAttribute('sizes');
    img.removeAttribute('data-src');
    img.removeAttribute('data-placeholder');
    if (prefersReduced) { img.src = newSrc; return; }
    img.style.opacity = '0';
    setTimeout(function () {
      img.src = newSrc;
      var reveal = function () { img.style.opacity = '1'; };
      if (img.complete) reveal();
      else img.onload = reveal;
    }, 180);
  }

  // ---- 3D Tilt (battery + motion + touch + visibility aware) -------
  function bindTilt(card) {
    if (isCoarse || prefersReduced) return;
    var media = card.querySelector('.product-card__media');
    var stage = card.querySelector('.product-card__stage');
    if (!media || !stage) return;

    var raf = null;
    var pending = null;
    var tiltEnabled = false;

    function enableTilt() {
      if (tiltEnabled) return;
      tiltEnabled = true;
      media.addEventListener('mousemove', onMouseMove);
      media.addEventListener('mouseleave', onMouseLeave);
    }

    function disableTilt() {
      if (!tiltEnabled) return;
      tiltEnabled = false;
      media.removeEventListener('mousemove', onMouseMove);
      media.removeEventListener('mouseleave', onMouseLeave);
      if (raf) { cancelAnimationFrame(raf); raf = null; }
      stage.style.transition = 'transform 0.45s ' + SPRING;
      stage.style.transform = '';
    }

    function onMouseMove(e) {
      if (lowBattery) return;
      var rect = media.getBoundingClientRect();
      var px = (e.clientX - rect.left) / rect.width - 0.5;
      var py = (e.clientY - rect.top) / rect.height - 0.5;
      pending = 'perspective(1000px) rotateX(' + (-py * 6).toFixed(2) + 'deg) rotateY(' +
                (px * 6).toFixed(2) + 'deg)';
      if (raf) return;
      raf = requestAnimationFrame(function () {
        raf = null;
        stage.style.transition = 'transform 0.1s linear';
        stage.style.transform = pending;
      });
    }

    function onMouseLeave() {
      if (raf) { cancelAnimationFrame(raf); raf = null; }
      stage.style.transition = 'transform 0.45s ' + SPRING;
      stage.style.transform = '';
    }

    // IntersectionObserver to enable tilt only when card is visible
    if ('IntersectionObserver' in window) {
      var observer = new IntersectionObserver(function (entries) {
        entries.forEach(function (entry) {
          if (entry.isIntersecting) {
            enableTilt();
          } else {
            disableTilt();
          }
        });
      }, { rootMargin: '100px', threshold: 0.1 });
      observer.observe(card);
      // Store observer for cleanup if needed
      card._tiltObserver = observer;
    } else {
      // Fallback: enable immediately
      enableTilt();
    }
  }

  // ---- Hover crossfade (secondary image) + blur-up fix --------
  function bindHoverCrossfade(card) {
    if (isCoarse || prefersReduced) return;
    var media = card.querySelector('.product-card__media');
    var base = card.querySelector('.product-card__image');
    var hover = card.querySelector('.product-card__image-hover');
    if (!media || !base || !hover) return;
    var loaded = false;

    media.addEventListener('mouseenter', function () {
      var sec = base.getAttribute('data-hover-image');
      if (!sec) return;
      if (!loaded) {
        loaded = true;
        // Use full-res image directly (blur-up module ignores images without data-src)
        hover.src = sec;
        var mark = function () { hover.classList.add('is-ready'); };
        if (hover.complete) mark();
        else hover.onload = mark;
      } else {
        hover.classList.add('is-ready');
      }
    });
    media.addEventListener('mouseleave', function () {
      hover.classList.remove('is-ready');
    });
  }

  // ---- Color selection (with keyboard + URL sync + hover image update + price update) ---
  function bindSwatches(card) {
    var swatches = card.querySelectorAll('.product-card__swatch');
    if (!swatches.length) return;
    var swatchArray = Array.from(swatches);

    function selectSwatch(sw, pushState) {
      swatchArray.forEach(function (s) {
        s.classList.remove('is-selected');
        s.setAttribute('aria-pressed', 'false');
      });
      sw.classList.add('is-selected');
      sw.setAttribute('aria-pressed', 'true');
      var variantId = sw.getAttribute('data-variant-id');
      var img = sw.getAttribute('data-image');
      var hoverImg = sw.getAttribute('data-hover-image') || sw.getAttribute('data-image');
      card.setAttribute('data-variant-id', variantId);
      var cta = card.querySelector('.product-card__cta');
      if (cta) cta.setAttribute('data-variant-id', variantId);
      var base = card.querySelector('.product-card__image');
      if (base) {
        base.setAttribute('data-hover-image', hoverImg);
      }
      swapBaseImage(card, img);

      // Update price display using this color's default price modifier
      var priceMod = parseFloat(sw.getAttribute('data-price-modifier')) || 0;
      card.dataset.colorMod = String(priceMod);

      // Update size select options to show available sizes for this color
      updateSizeOptionsForColor(card, sw);
      var sizeSelect = card.querySelector('.product-card__size-select');
      if (sizeSelect && !sizeSelect.value) card.dataset.sizeMod = '0';
      renderCardPrice(card);

      if (pushState && window.history && window.history.replaceState) {
        var url = new URL(window.location.href);
        url.searchParams.set('color', sw.getAttribute('data-color') || (sw.getAttribute('style') || '').match(/--swatch:([^;]+)/)?.[1] || '');
        if (variantId) url.searchParams.set('variant', variantId);
        window.history.replaceState({}, '', url);
      }
    }

    function updateSizeOptionsForColor(card, sw) {
      var select = card.querySelector('.product-card__size-select');
      if (!select) return;
      var sizeVariantsJson = sw.getAttribute('data-size-variants');
      var sizePricesJson = sw.getAttribute('data-size-prices');
      if (!sizeVariantsJson || !sizePricesJson) return;
      try {
        var sizeVariants = JSON.parse(sizeVariantsJson);
        var sizePrices = JSON.parse(sizePricesJson);
        var currentSize = select.value;
        // Update options: enable/disable based on availability
        Array.from(select.options).forEach(function (opt) {
          if (opt.value === '') return;
          var available = sizeVariants.hasOwnProperty(opt.value);
          opt.disabled = !available;
          if (available) {
            opt.dataset.variantId = sizeVariants[opt.value];
            opt.dataset.priceMod = sizePrices[opt.value] || 0;
          }
        });
        // If current size no longer available, reset
        if (currentSize && !sizeVariants.hasOwnProperty(currentSize)) {
          select.value = '';
        }
      } catch (e) { console.warn('Failed to parse size mappings:', e); }
    }

    swatches.forEach(function (sw, index) {
      // Click
      sw.addEventListener('click', function (e) {
        e.preventDefault();
        selectSwatch(sw, true);
      });
      // Keyboard
      sw.addEventListener('keydown', function (e) {
        if (e.key === 'Enter' || e.key === ' ') {
          e.preventDefault();
          selectSwatch(sw, true);
        } else if (e.key === 'ArrowRight' || e.key === 'ArrowLeft') {
          e.preventDefault();
          var dir = e.key === 'ArrowRight' ? 1 : -1;
          var nextIndex = (index + dir + swatchArray.length) % swatchArray.length;
          var nextSw = swatchArray[nextIndex];
          nextSw.focus();
          selectSwatch(nextSw, true);
        }
      });
    });

    // Initialize from URL params on load
    if (window.location.search) {
      var params = new URLSearchParams(window.location.search);
      var urlColor = params.get('color');
      var urlVariant = params.get('variant');
      if (urlColor || urlVariant) {
        var target = swatchArray.find(function (s) {
          return (urlColor && s.getAttribute('data-color') === urlColor) ||
                 (urlVariant && s.getAttribute('data-variant-id') === urlVariant);
        });
        if (target) selectSwatch(target, false);
      }
    }
  }

  // ---- Size selection -------------------------------------------
  function bindSizeSelect(card) {
    var select = card.querySelector('.product-card__size-select');
    if (!select) return;
    select.addEventListener('change', function () {
      var size = this.value;
      if (!size) return;

      // Get selected color's size→variant and price mappings
      var selectedSwatch = card.querySelector('.product-card__swatch.is-selected');
      var sizeToVariant = {};
      var sizeToPrice = {};
      if (selectedSwatch) {
        try {
          sizeToVariant = JSON.parse(selectedSwatch.getAttribute('data-size-variants') || '{}');
          sizeToPrice = JSON.parse(selectedSwatch.getAttribute('data-size-prices') || '{}');
        } catch (_) {}
      }

      var exactVariantId = sizeToVariant[size];
      if (exactVariantId) {
        card.setAttribute('data-variant-id', exactVariantId);
        var cta = card.querySelector('.product-card__cta');
        if (cta) cta.setAttribute('data-variant-id', exactVariantId);
      }
      card.setAttribute('data-selected-size', size);

      // P2 FIX: تحديث السعر من قاعدة موحّدة (أساس + لون + مقاس) بدل التراكم على النص المعروض
      var selectedOption = select.options[select.selectedIndex];
      var priceMod = selectedOption && selectedOption.dataset.priceMod !== undefined
        ? parseFloat(selectedOption.dataset.priceMod)
        : parseFloat(sizeToPrice[size]);
      card.dataset.sizeMod = String(isNaN(priceMod) ? 0 : (priceMod || 0));
      renderCardPrice(card);

      // Update URL
      if (window.history && window.history.replaceState) {
        var url = new URL(window.location.href);
        url.searchParams.set('size', size);
        window.history.replaceState({}, '', url);
      }
    });
    // Initialize from URL params on load
    if (window.location.search) {
      var params = new URLSearchParams(window.location.search);
      var urlSize = params.get('size');
      if (urlSize) {
        var option = Array.from(select.options).find(function (o) { return o.value === urlSize; });
        if (option) {
          select.value = urlSize;
          card.setAttribute('data-selected-size', urlSize);
          var urlOpt = select.options[select.selectedIndex];
          if (urlOpt && urlOpt.dataset.priceMod !== undefined) {
            card.dataset.sizeMod = String(parseFloat(urlOpt.dataset.priceMod) || 0);
            renderCardPrice(card);
          }
        }
      }
    }
  }

  // ---- Wishlist beat ------------------------------------------
  function bindWishlist(card) {
    var btn = card.querySelector('.product-card__wishlist');
    if (!btn) return;
    var id = btn.getAttribute('data-product-id');

    btn.addEventListener('click', function (e) {
      e.preventDefault();
      e.stopPropagation();

      btn.classList.remove('beat');
      void btn.offsetWidth;
      btn.classList.add('beat');
      setTimeout(function () { btn.classList.remove('beat'); }, 650);

      // P1 FIX: الحالة تُحدَّث في wishlist.js بعد نجاح الخادم (بدل التبديل المتفائل الذي قد يكذب)
      if (window.Tella && window.Tella.wishlist) {
        window.Tella.wishlist.toggleWishlist(id);
      } else if (window.toggleWishlist) {
        window.toggleWishlist(id);
      }
    });
  }

  // ---- Quick view ---------------------------------------------
  function bindQuickView(card) {
    var qv = card.querySelector('.product-card__quickview');
    if (!qv) return;
    qv.addEventListener('click', function (e) {
      e.preventDefault();
      var selectedSwatch = card.querySelector('.product-card__swatch.is-selected');
      var selectedSize = card.querySelector('.product-card__size-select');
      var options = {};
      if (selectedSwatch) options.color = selectedSwatch.getAttribute('data-color');
      if (selectedSize && selectedSize.value) options.size = selectedSize.value;
      if (window.openQuickView) window.openQuickView(qv.getAttribute('data-product-id'), options);
    });
  }

  // ---- Mini-cart drawer (with focus trap) ---------------------
  var miniCartEl = null;
  var lastFocused = null;

  function ensureMiniCart() {
    if (miniCartEl) return miniCartEl;
    var overlay = document.createElement('div');
    overlay.className = 'mini-cart-overlay';
    overlay.addEventListener('click', hideMiniCart);

    var panel = document.createElement('aside');
    panel.className = 'mini-cart';
    panel.setAttribute('role', 'dialog');
    panel.setAttribute('aria-label', 'سلة التسوق');
    panel.setAttribute('aria-modal', 'true');
    panel.innerHTML =
      '<div class="mini-cart__head">' +
        '<h2 class="mini-cart__title"><i class="bi bi-bag-check"></i> تمت الإضافة للسلة</h2>' +
        '<button type="button" class="mini-cart__close" aria-label="إغلاق" onclick="window.hideMiniCart && window.hideMiniCart()">&times;</button>' +
      '</div>' +
      '<div class="mini-cart__body" id="miniCartBody"></div>' +
      '<div class="mini-cart__foot">' +
        '<div class="mini-cart__subtotal"><span>المجموع</span><strong id="miniCartTotal">0 ج.م.</strong></div>' +
        '<div class="mini-cart__actions">' +
          '<a href="/cart" class="mini-cart__btn mini-cart__btn--ghost">عرض السلة</a>' +
          '<a href="/orders/checkout" class="mini-cart__btn mini-cart__btn--solid">إتمام الشراء</a>' +
        '</div>' +
      '</div>';

    document.body.appendChild(overlay);
    document.body.appendChild(panel);
    miniCartEl = { overlay: overlay, panel: panel };
    return miniCartEl;
  }

  function trapFocus(panel) {
    var focusable = panel.querySelectorAll(
      'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'
    );
    var first = focusable[0];
    var last = focusable[focusable.length - 1];
    panel.addEventListener('keydown', function trap(e) {
      if (e.key !== 'Tab') return;
      if (e.shiftKey) {
        if (document.activeElement === first) {
          e.preventDefault();
          last.focus();
        }
      } else {
        if (document.activeElement === last) {
          e.preventDefault();
          first.focus();
        }
      }
    });
  }

  function showMiniCart(item, subtotal) {
    var mc = ensureMiniCart();
    var body = mc.panel.querySelector('#miniCartBody');
    var total = mc.panel.querySelector('#miniCartTotal');
    if (body) {
      // Limit to 5 items max
      while (body.children.length >= 5) {
        body.lastChild.remove();
      }
      body.insertAdjacentHTML('afterbegin',
        '<div class="mini-cart__item">' +
          (item.image ? '<img src="' + escAttr(item.image) + '" alt="" class="mini-cart__item-img" />' : '') +
          '<div class="mini-cart__item-info">' +
            '<span class="mini-cart__item-name">' + escAttr(item.name || '') + '</span>' +
            '<span class="mini-cart__item-price">' + escAttr(item.price || '') + '</span>' +
          '</div>' +
          '<i class="bi bi-check-circle-fill mini-cart__item-check"></i>' +
        '</div>');
    }
    if (total && subtotal != null) {
      total.textContent = Number(subtotal).toLocaleString('ar-EG') + ' ج.م.';
    }
    lastFocused = document.activeElement;
    requestAnimationFrame(function () {
      mc.overlay.classList.add('is-open');
      mc.panel.classList.add('is-open');
      trapFocus(mc.panel);
      mc.panel.querySelector('.mini-cart__close')?.focus();
    });
    clearTimeout(showMiniCart._t);
    showMiniCart._t = setTimeout(hideMiniCart, 4500);
  }

  function hideMiniCart() {
    if (!miniCartEl) return;
    miniCartEl.overlay.classList.remove('is-open');
    miniCartEl.panel.classList.remove('is-open');
    if (lastFocused) lastFocused.focus();
  }
  window.hideMiniCart = hideMiniCart;

  // ---- Add to cart -------------------------------------------
  function bindAddToCart(card) {
    var cta = card.querySelector('.product-card__cta');
    if (!cta) return;

    function getSelectedVariantId() {
      // Priority: selected color's variant > default variant
      var selectedSwatch = card.querySelector('.product-card__swatch.is-selected');
      if (selectedSwatch) {
        var variantId = parseInt(selectedSwatch.getAttribute('data-variant-id'), 10);
        if (variantId) return variantId;
      }
      // Fallback to default variant
      var defaultVariantId = parseInt(cta.getAttribute('data-variant-id'), 10);
      return defaultVariantId || null;
    }

    cta.addEventListener('click', function (e) {
      e.preventDefault();
      if (cta.classList.contains('is-added')) return;
      if (cta.dataset.loading === '1') return;

      var variantId = getSelectedVariantId();
      if (!variantId) return;

      var done = function (data) {
        cta.classList.add('is-added');
        var label = cta.querySelector('.product-card__cta-label');
        if (label) label.textContent = 'تمت الإضافة';
        setTimeout(function () {
          cta.classList.remove('is-added');
          if (label) label.textContent = 'أضف للسلة';
        }, 1800);

        var finalPrice = card.querySelector('.product-card__price-final');
        showMiniCart({
          name: cta.getAttribute('data-name'),
          image: cta.getAttribute('data-image'),
          price: finalPrice ? finalPrice.textContent.trim() : ''
        }, data && data.cartSubTotal);
      };

      var p = window.addToCartAjax
        ? window.addToCartAjax(variantId, 1, cta)
        : null;
      if (p && typeof p.then === 'function') {
        p.then(done).catch(function () { /* toast handled in cart.js */ });
      } else {
        setTimeout(done, 400);
      }
    });
  }

  function bindCard(card) {
    if (card.dataset.pcBound) return;
    card.dataset.pcBound = '1';
    bindTilt(card);
    bindHoverCrossfade(card);
    bindSwatches(card);
    bindSizeSelect(card);
    bindWishlist(card);
    bindQuickView(card);
    bindAddToCart(card);
  }

  function init() {
    document.querySelectorAll('.product-card:not([data-pc-bound])').forEach(bindCard);
  }

  window.Tella = window.Tella || {};
  window.Tella.productCard = { init: init, bindCard: bindCard, showMiniCart: showMiniCart };

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', init);
  } else {
    init();
  }
})();