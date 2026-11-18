// Quick View Module — معاينة سريعة للمنتج
// يعتمد على: fetchWithCsrf (site.js)، Bootstrap 5.3 Modal API

let _qvModal = null;
let _qvData = null;
let _selectedQvColor = null;
let _selectedQvSize = null;
let _qvRequestId = 0;

// P2 FIX: إسكيب موحّد للنصوص والسمات (يمنع كسر السمات أو حقن HTML)
function qvEsc(s) {
  return String(s == null ? '' : s)
    .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
}

function openQuickView(productId, options) {
  options = options || {};
  var existing = document.getElementById('quickViewModal');
  if (existing) {
    var inst = bootstrap.Modal.getInstance(existing);
    if (inst) inst.dispose();
    existing.remove();
    // تنظيف بقايا الـ backdrop عند إعادة الفتح السريع لمنتج آخر
    document.querySelectorAll('.modal-backdrop').forEach(function (b) { b.remove(); });
    document.body.classList.remove('modal-open');
    document.body.style.removeProperty('overflow');
    document.body.style.removeProperty('padding-right');
  }
  var requestId = ++_qvRequestId;
  _selectedQvColor = options.color || null;
  _selectedQvSize = options.size || null;

  var skeletonHtml = [
    '<div class="detail-skeleton">',
    '<div class="skeleton-gallery"></div>',
    '<div>',
    '<div class="skeleton skeleton-text" style="height:2rem;width:80%"></div>',
    '<div class="skeleton skeleton-text skeleton-text-sm" style="margin-top:1rem"></div>',
    '<div class="skeleton skeleton-text" style="margin-top:2rem"></div>',
    '<div class="skeleton skeleton-text"></div>',
    '<div class="skeleton skeleton-text skeleton-text-sm"></div>',
    '<div class="skeleton-btn" style="margin-top:2rem;height:3.5rem"></div>',
    '</div></div>'
  ].join('');

  var placeholder = document.createElement('div');
  placeholder.innerHTML = [
    '<div class="modal fade quick-view-modal" id="quickViewModal" tabindex="-1"',
    '     aria-labelledby="quickViewTitle" aria-hidden="true" dir="rtl">',
    '  <div class="modal-dialog modal-lg modal-dialog-centered">',
    '    <div class="modal-content">',
    '      <div class="modal-header border-0 pb-0">',
    '        <h5 class="modal-title fw-bold" id="quickViewTitle" style="color:var(--foreground)">جاري التحميل...</h5>',
    '        <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="إغلاق"></button>',
    '      </div>',
    '      <div class="modal-body">',
          skeletonHtml,
    '      </div>',
    '    </div>',
    '  </div>',
    '</div>'
  ].join('');
  document.body.appendChild(placeholder);

  _qvModal = new bootstrap.Modal(document.getElementById('quickViewModal'));
  _qvModal.show();

  var qvModalEl = document.getElementById('quickViewModal');
  qvModalEl.addEventListener('keydown', function qvKeyHandler(e) {
    if (e.key === 'Escape') {
      if (_qvModal) _qvModal.hide();
    }
  });

  fetch('/products/quick-view/' + productId)
    .then(function (res) {
      if (!res.ok) throw new Error('Not found');
      return res.json();
    })
    .then(function (data) {
      if (requestId !== _qvRequestId) return; // P1 FIX: تجاهل استجابة طلب قديم بعد فتح منتج آخر
      _qvData = data;
      renderQuickView(data);
    })
    .catch(function () {
      var body = document.querySelector('#quickViewModal .modal-body');
      if (body) {
        body.innerHTML =
          '<p class="text-danger py-4"><i class="bi bi-exclamation-circle me-2"></i>تعذر تحميل المنتج</p>';
      }
    });
}

function renderQuickView(data) {
  var fallback = '/images/no-image.svg';
  var mainImg = data.image || fallback;
  var images = data.images && data.images.length ? data.images : [mainImg];

  var hasDiscount = data.hasDiscount && data.originalPrice > data.finalPrice;

  var colorsHtml = '';
  if (data.colors && data.colors.length) {
    colorsHtml = '<div><label class="form-label small fw-bold mb-1">اللون</label><div class="d-flex gap-2 flex-wrap" id="qvColors">';
    data.colors.forEach(function (c) {
      var isSelected = _selectedQvColor && c === _selectedQvColor ? 'selected' : '';
      var ariaPressed = _selectedQvColor && c === _selectedQvColor ? 'true' : 'false';
      var colorMatch = (data.variants || []).find(function (v) { return v.color === c; });
      var colorHex = colorMatch && colorMatch.colorHex ? colorMatch.colorHex : c;
      colorsHtml += '<span class="color-swatch qv-color-swatch ' + isSelected + '" role="button" tabindex="0" aria-label="' + qvEsc(c) + '" data-color="' + qvEsc(c) + '" aria-pressed="' + ariaPressed + '" style="background:' + qvEsc(colorHex) + ';width:32px;height:32px"></span>';
    });
    colorsHtml += '</div></div>';
  }

  var sizesHtml = '';
  if (data.sizes && data.sizes.length) {
    sizesHtml = '<div><label class="form-label small fw-bold mb-1">المقاس</label><div class="d-flex gap-2 flex-wrap" id="qvSizes">';
    data.sizes.forEach(function (s) {
      var isSelected = _selectedQvSize && s === _selectedQvSize ? 'selected' : '';
      var ariaPressed = _selectedQvSize && s === _selectedQvSize ? 'true' : 'false';
      sizesHtml += '<span class="size-btn qv-size-btn ' + isSelected + '" role="button" tabindex="0" data-size="' + qvEsc(s) + '" aria-pressed="' + ariaPressed + '">' + qvEsc(s) + '</span>';
    });
    sizesHtml += '</div></div>';
  }

  var thumbsHtml = '';
  if (images.length > 1) {
    thumbsHtml = '<div class="quick-view-thumbs d-flex gap-2 overflow-auto mt-2">';
    images.forEach(function (img) {
      thumbsHtml += '<img src="' + qvEsc(img) + '" alt="" class="img-thumb qv-thumb' + (img === mainImg ? ' active' : '') + '" onclick="qvSwitchImage(this)">';
    });
    thumbsHtml += '</div>';
  }

  var outOfStockHtml = '';
  if (!data.inStock) {
    outOfStockHtml = '<div class="alert alert-danger py-2 mb-0 text-center small"><i class="bi bi-exclamation-circle me-1"></i>نفذ المخزون</div>';
  }

  var originalPriceHtml = '';
  if (hasDiscount) {
    originalPriceHtml = '<span class="text-decoration-line-through ms-2" style="color:var(--muted-foreground);font-size:1rem">' + Number(data.originalPrice).toLocaleString('ar-EG') + ' جنيه</span>';
  }

  var modal = document.getElementById('quickViewModal');
  if (!modal) return; // أُغلق/أُعيد الفتح أثناء الجلب
  modal.innerHTML = '';
  modal.innerHTML = `
    <div class="modal-dialog modal-lg modal-dialog-centered">
      <div class="modal-content">
        <div class="modal-header border-0 pb-0">
          <h5 class="modal-title fw-bold" id="quickViewTitle" style="color:var(--foreground)">${qvEsc(data.name)}</h5>
          <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="إغلاق"></button>
        </div>
        <div class="modal-body">
          <div class="row g-4">
            <div class="col-md-6">
              <div class="quick-view-gallery">
                <div class="quick-view-main-img">
                  <img id="qvMainImage" src="${qvEsc(mainImg)}" alt="${qvEsc(data.name)}"
                       class="img-fluid rounded" style="width:100%;aspect-ratio:1/1;object-fit:cover;" />
                </div>
                ${thumbsHtml}
              </div>
            </div>
            <div class="col-md-6 d-flex flex-column gap-3">
              <h3 class="fw-bold mb-0" style="color:var(--foreground);font-size:1.25rem">${qvEsc(data.name)}</h3>

              <div class="d-flex align-items-center gap-2">
                <span class="fw-bold" style="color:var(--theme-accent);font-size:1.4rem" id="qvPrice">${Number(data.finalPrice).toLocaleString('ar-EG')}</span>
                <span class="fw-bold" style="color:var(--theme-accent);font-size:1.4rem">جنيه</span>
                ${originalPriceHtml}
              </div>

              <p class="mb-0" style="color:var(--muted-foreground);font-size:0.9rem;line-height:1.7">
                ${qvEsc(data.description || '')}
              </p>

              ${colorsHtml}
              ${sizesHtml}

              <div class="d-flex align-items-center gap-3 mt-auto">
                <div class="qty-control">
                  <button type="button" class="qty-btn" onclick="qvChangeQty(-1)">−</button>
                  <input type="number" class="qty-input" id="qvQty" value="1" min="1" max="99" readonly style="width:50px;text-align:center">
                  <button type="button" class="qty-btn" onclick="qvChangeQty(1)">+</button>
                </div>
                <button type="button" class="btn flex-grow-1 text-white fw-bold py-2"
                        style="background:var(--theme-accent);border-radius:var(--radius-md)"
                        id="qvAddToCart" onclick="qvAddToCart()" ${data.inStock ? '' : 'disabled'}>
                  <i class="bi bi-bag-plus me-1"></i>أضف للسلة
                </button>
              </div>

              ${outOfStockHtml}
            </div>
          </div>
        </div>
        <div class="modal-footer border-0 pt-0">
          <a href="/products/${encodeURIComponent(data.slug || '')}"
             class="btn btn-outline w-100" style="border-color:var(--border-color)">
            <i class="bi bi-eye me-1"></i>عرض التفاصيل الكاملة
          </a>
        </div>
      </div>
    </div>`;

  // Attach events for color/size selection (mouse + keyboard)
  function activateOnKey(handler) {
    return function (e) {
      if (e.key === 'Enter' || e.key === ' ') {
        e.preventDefault();
        handler.call(this);
      }
    };
  }

  function selectColor() {
    modal.querySelectorAll('.qv-color-swatch').forEach(function (s) { s.classList.remove('selected'); s.setAttribute('aria-pressed', 'false'); });
    this.classList.add('selected');
    this.setAttribute('aria-pressed', 'true');
    _selectedQvColor = this.getAttribute('data-color');
  }

  function selectSize() {
    modal.querySelectorAll('.qv-size-btn').forEach(function (s) { s.classList.remove('selected'); s.setAttribute('aria-pressed', 'false'); });
    this.classList.add('selected');
    this.setAttribute('aria-pressed', 'true');
    _selectedQvSize = this.getAttribute('data-size');
  }

  modal.querySelectorAll('.qv-color-swatch').forEach(function (el) {
    el.addEventListener('click', selectColor);
    el.addEventListener('keydown', activateOnKey(selectColor));
  });

  modal.querySelectorAll('.qv-size-btn').forEach(function (el) {
    el.addEventListener('click', selectSize);
    el.addEventListener('keydown', activateOnKey(selectSize));
  });
}

function qvSwitchImage(el) {
  document.getElementById('qvMainImage').src = el.src;
  document.querySelectorAll('.qv-thumb').forEach(function (t) { t.classList.remove('active'); });
  el.classList.add('active');
}

function qvChangeQty(delta) {
  var input = document.getElementById('qvQty');
  if (!input) return;
  var val = parseInt(input.value || '1') + delta;
  if (val < 1) val = 1;
  if (val > 99) val = 99;
  input.value = val;
}

function qvAddToCart() {
  if (!_qvData) return;
  if (!_qvData.inStock) { showToast('نفذ المخزون', 'warning'); return; }
  var qty = parseInt(document.getElementById('qvQty').value || '1');

  // Find matching variant from selected color/size — with stock preference
  var variantId = _qvData.variantId;
  if (!variantId && _qvData.variants && _qvData.variants.length) {
    var variantMatch = function (v, needColor, needSize) {
      return (!needColor || v.color === _selectedQvColor) &&
             (!needSize || v.size === _selectedQvSize);
    };
    var inStockMatch = function (v, needColor, needSize) {
      return variantMatch(v, needColor, needSize) && v.stock > 0;
    };

    // P2 FIX: تفضيل متغير متوفر بالمخزون على أول متغير عشوائي
    var match = _qvData.variants.find(function (v) { return inStockMatch(v, true, true); })
             || _qvData.variants.find(function (v) { return inStockMatch(v, true, false); })
             || _qvData.variants.find(function (v) { return inStockMatch(v, false, true); })
             || _qvData.variants.find(function (v) { return inStockMatch(v, false, false); })
             || _qvData.variants.find(function (v) { return variantMatch(v, true, true); })
             || _qvData.variants.find(function (v) { return variantMatch(v, false, false); });
    if (!match) {
      showToast('لا يتوفر مخزون لهذا الاختيار', 'warning');
      return;
    }
    variantId = match.id;
  }

  if (!variantId) {
    showToast('لا يتوفر متغير لهذا المنتج', 'warning');
    return;
  }

  var p = addToCartAjax(variantId, qty);
  if (p && typeof p.then === 'function') {
    p.then(function (data) {
      if (data && data.success === false) return;
      var modalEl = document.getElementById('quickViewModal');
      if (modalEl) {
        var inst = bootstrap.Modal.getInstance(modalEl);
        if (inst) inst.hide();
      }
      if (data && data.cartSubTotal !== undefined && window.Tella && window.Tella.productCard) {
        window.Tella.productCard.showMiniCart({
          name: _qvData.name,
          image: _qvData.image,
          price: Number(_qvData.finalPrice).toLocaleString('ar-EG') + ' ج.م.'
        }, data.cartSubTotal);
      }
    });
  }
}

// P2 FIX: تصدير صريح للدوال العالمية المستخدمة في onclick داخل المودال
window.openQuickView = openQuickView;
window.qvSwitchImage = qvSwitchImage;
window.qvChangeQty = qvChangeQty;
window.qvAddToCart = qvAddToCart;

