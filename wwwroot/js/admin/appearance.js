// Admin Appearance Settings Page JavaScript — Modernized & Robust
'use strict';

function escHtml(s) {
  var d = document.createElement('div');
  d.textContent = s == null ? '' : String(s);
  return d.innerHTML;
}

// ===== 5 CURATED THEMES =====
const curatedThemes = [
  {
    id: "minimal",
    name: "الأسود المينيمال (Minimal)",
    colorLight: "#18181B",
    colorDark: "#FFFFFF",
    badge: "افتراضي نقي",
    desc: "طابع عصري محايد يلائم جميع أنواع المتاجر والمنتجات المتنوعة"
  },
  {
    id: "luxury",
    name: "ذهبي فاخر (Luxury Gold)",
    colorLight: "#876633",
    colorDark: "#D4AF37",
    badge: "فخامة وأناقة",
    desc: "لمسات ذهبية دافئة تناسب متاجر المجوهرات والعطور والأزياء الراقية"
  },
  {
    id: "emerald",
    name: "أخضر ملكي (Royal Emerald)",
    colorLight: "#047857",
    colorDark: "#10B981",
    badge: "طبيعي ومستدام",
    desc: "أخضر زمردي عميق يلائم المنتجات الطبيعية والعضوية ونمط الحياة"
  },
  {
    id: "nordic",
    name: "أزرق نورديك (Nordic Blue)",
    colorLight: "#2563EB",
    colorDark: "#60A5FA",
    badge: "احترافي وتقني",
    desc: "طابع إسكندنافي هادئ يلائم الإلكترونيات والإكسسوارات والملابس"
  },
  {
    id: "violet",
    name: "مخملي بنفسجي (Velvet Violet)",
    colorLight: "#7C3AED",
    colorDark: "#A78BFA",
    badge: "إبداع وتميز",
    desc: "لمسات بنفسجية غنية تلائم مستحضرات التجميل والإبداع والهدايا"
  }
];

// Select a theme
window.selectTheme = function(themeId) {
  if (!themeId) return;
  const normalizedId = String(themeId).trim().toLowerCase();
  const theme = curatedThemes.find(t => t.id === normalizedId) || curatedThemes[0];
  const themeHidden = document.getElementById('themeNameHidden');

  if (themeHidden) themeHidden.value = theme.id;

  highlightActiveTheme(theme.id);
  markDirty();
  if (window.AppearancePreview) window.AppearancePreview.sync();
};

function highlightActiveTheme(activeId) {
  if (!activeId) activeId = 'minimal';
  const targetId = String(activeId).trim().toLowerCase();
  const cards = document.querySelectorAll('#themesGrid .preset-card');

  cards.forEach(card => {
    const cardTheme = (card.getAttribute('data-theme') || '').trim().toLowerCase();
    const isThis = (cardTheme === targetId);
    const radio = card.querySelector('.theme-radio-input');
    const indicator = card.querySelector('.theme-select-indicator');

    if (isThis) {
      card.classList.add('active');
      card.setAttribute('aria-checked', 'true');
      if (radio) radio.checked = true;
      if (indicator) {
        indicator.innerHTML = '<span class="badge bg-success-subtle text-success border border-success-subtle px-2 py-1 rounded-pill small active-check"><i class="bi bi-check-circle-fill me-1"></i>المظهر المختار</span>';
      }
    } else {
      card.classList.remove('active');
      card.setAttribute('aria-checked', 'false');
      if (radio) radio.checked = false;
      if (indicator) {
        indicator.innerHTML = '<span class="text-muted small unselected-text"><i class="bi bi-circle me-1"></i>انقر للاختيار</span>';
      }
    }
  });
}

// ===== LOGO / FAVICON PREVIEW =====
function readFilePreview(input, imgElId, placeholderId, wrapId) {
  const file = input.files[0];
  if (!file) return;
  const reader = new FileReader();
  reader.onload = function(e) {
    const img = document.getElementById(imgElId);
    const placeholder = document.getElementById(placeholderId);
    const wrap = document.getElementById(wrapId);
    if (img) {
      img.src = e.target.result;
      img.style.display = 'block';
    }
    if (placeholder) placeholder.style.display = 'none';
    if (wrap) wrap.classList.add('has-logo');
  };
  reader.readAsDataURL(file);
}

// ===== HERO BACKGROUND TOGGLE =====
function updateHeroBackgroundUI() {
  const bgTypeHidden = document.getElementById('heroBgTypeHidden');
  const bgType = bgTypeHidden ? bgTypeHidden.value : 'image';
  const container = document.getElementById('heroImageInputContainer');
  if (container) {
    container.style.display = bgType === 'image' ? '' : 'none';
  }
}

// ===== TOAST NOTIFICATIONS =====
function showToast(message, type) {
  const container = document.getElementById('toastContainer');
  if (!container) {
    alert(message);
    return;
  }
  const toast = document.createElement('div');
  toast.className = 'toast-appearance toast-' + (type || 'success');
  const icon = type === 'success' ? 'bi-check-circle-fill' : 'bi-exclamation-circle-fill';
  toast.innerHTML = '<i class="bi ' + icon + ' fs-5"></i> ' + escHtml(message);
  container.appendChild(toast);
  setTimeout(function() {
    if (toast.parentNode) toast.remove();
  }, 4000);
}

// ===== UNSAVED CHANGES TRACKING =====
var _isDirty = false;
function markDirty() {
  if (!_isDirty) {
    _isDirty = true;
    const dot = document.getElementById('unsavedDot');
    if (dot) dot.classList.add('show');
  }
}
function markSaved() {
  _isDirty = false;
  const dot = document.getElementById('unsavedDot');
  if (dot) dot.classList.remove('show');
}
window.addEventListener('beforeunload', function(e) {
  if (_isDirty) {
    e.preventDefault();
    e.returnValue = '';
  }
});

// ===== RESET CONFIRMATION =====
window.confirmReset = function() {
  if (confirm('هل أنت متأكد من رغبتك في إعادة ضبط إعدادات المظهر إلى القيم الافتراضية للمتجر؟\nسيتم استرجاع الثيم الأصلي والشعار الافتراضي.')) {
    var csrfFetch = window.fetchWithCsrf || (window.Tella && window.Tella.csrf && window.Tella.csrf.fetchWithCsrf);
    var doFetch = csrfFetch || function(u, o) { return fetch(u, o); };
    
    doFetch('/Admin/AdminAppearance/Reset', {
      method: 'POST',
      headers: { 'X-Requested-With': 'XMLHttpRequest' }
    })
    .then(function(r) { return r.json(); })
    .then(function(data) {
      if (data && data.success) {
        showToast(data.message || 'تمت إعادة الضبط بنجاح', 'success');
        setTimeout(function() { window.location.reload(); }, 600);
      } else {
        showToast(data.message || 'حدث خطأ أثناء إعادة الضبط', 'danger');
      }
    })
    .catch(function(err) {
      console.error(err);
      showToast('حدث خطأ في الاتصال بالخادم.', 'danger');
    });
  }
};

// ===== INITIALIZATION & DOM BINDING =====
document.addEventListener('DOMContentLoaded', function() {
  // Track inputs for unsaved changes
  document.querySelectorAll('#appearanceForm input, #appearanceForm select, #appearanceForm textarea').forEach(function(el) {
    el.addEventListener('change', markDirty);
    el.addEventListener('input', markDirty);
  });

  // AJAX Form Submit
  const form = document.getElementById('appearanceForm');
  const saveBtn = document.getElementById('saveBtnSticky');

  if (form) {
    form.addEventListener('submit', function(e) {
      e.preventDefault();
      
      if (saveBtn) {
        saveBtn.disabled = true;
        const textSpan = saveBtn.querySelector('.btn-text');
        const spinSpan = saveBtn.querySelector('.btn-spinner');
        if (textSpan) textSpan.style.display = 'none';
        if (spinSpan) spinSpan.style.display = 'inline-block';
      }

      const fd = new FormData(form);
      const actionUrl = form.action || window.location.href;

      fetch(actionUrl, {
        method: 'POST',
        body: fd,
        headers: { 'X-Requested-With': 'XMLHttpRequest' }
      })
      .then(function(res) {
        return res.json().catch(function() {
          return { success: res.ok, message: res.ok ? 'تم الحفظ بنجاح' : 'حدث خطأ في السيرفر' };
        });
      })
      .then(function(data) {
        if (saveBtn) {
          saveBtn.disabled = false;
          const textSpan = saveBtn.querySelector('.btn-text');
          const spinSpan = saveBtn.querySelector('.btn-spinner');
          if (textSpan) textSpan.style.display = '';
          if (spinSpan) spinSpan.style.display = 'none';
        }

        const summaryAlert = document.querySelector('#appearanceForm .alert-danger');
        if (data && data.success) {
          showToast(data.message || 'تم حفظ إعدادات المظهر وتطبيقها بنجاح', 'success');
          markSaved();
          if (window.AppearancePreview) window.AppearancePreview.reload(); // المعاينة الحية تعرض النسخة المحفوظة (صور/CSS مخصص)
          // تصفير حقول الملفات بعد الحفظ الناجح — وإلا الضغطة التانية هترفع نفس الصور تاني
          var hadFileChanges = Array.prototype.some.call(
            form.querySelectorAll('input[type="file"]'), function(f) { return f.files && f.files.length > 0; }
          ) || !!form.querySelector('#removeLogoCheck:checked, #removeFaviconCheck:checked');
          form.querySelectorAll('input[type="file"]').forEach(function(f) { f.value = ''; });
          // لو فيه رفع/حذف صورة: نعيد تحميل الصفحة عشان حقول الروابط والمعاينات ترجع للقيم الجديدة المحفوظة
          // (وإلا الحفظ التالي هيرجّع الرابط القديم اللي لسه مكتوب في الحقل)
          if (hadFileChanges) setTimeout(function() { window.location.reload(); }, 900);
          if (summaryAlert) summaryAlert.style.display = 'none';
        } else {
          showToast(data.message || 'يرجى مراجعة وتصحيح الأخطاء', 'danger');
          if (summaryAlert) {
            summaryAlert.innerHTML = '<i class="bi bi-exclamation-triangle-fill me-1"></i> ' + escHtml(data.message || 'حدث خطأ أثناء الحفظ.');
            summaryAlert.style.whiteSpace = 'pre-line'; // عشان كل خطأ يظهر في سطر منفصل
            summaryAlert.style.display = 'block';
            summaryAlert.scrollIntoView({ behavior: 'smooth', block: 'center' });
          }
        }
      })
      .catch(function(err) {
        if (saveBtn) {
          saveBtn.disabled = false;
          const textSpan = saveBtn.querySelector('.btn-text');
          const spinSpan = saveBtn.querySelector('.btn-spinner');
          if (textSpan) textSpan.style.display = '';
          if (spinSpan) spinSpan.style.display = 'none';
        }
        console.error('[Appearance] Save error:', err);
        showToast('حدث خطأ في الاتصال. يرجى إعادة المحاولة.', 'danger');
      });
    });
  }

  // Hero Background Radio change
  const heroImageRadio = document.getElementById('heroBgImageRadio');
  const heroColorRadio = document.getElementById('heroBgColorRadio');
  const heroBgHidden = document.getElementById('heroBgTypeHidden');

  if (heroImageRadio && heroColorRadio && heroBgHidden) {
    heroImageRadio.addEventListener('change', function() {
      if (this.checked) {
        heroBgHidden.value = 'image';
        updateHeroBackgroundUI();
      }
    });
    heroColorRadio.addEventListener('change', function() {
      if (this.checked) {
        heroBgHidden.value = 'color';
        updateHeroBackgroundUI();
      }
    });
    // Set initial radio check
    if (heroBgHidden.value === 'color') {
      heroColorRadio.checked = true;
    } else {
      heroImageRadio.checked = true;
    }
    updateHeroBackgroundUI();
  }

  // File Upload Previews
  const logoInput = document.getElementById('logoFileInput');
  if (logoInput) {
    logoInput.addEventListener('change', function() {
      readFilePreview(this, 'logoPreviewImg', 'logoPlaceholderText', 'logoPreviewWrap');
    });
  }

  const faviconInput = document.getElementById('faviconFileInput');
  if (faviconInput) {
    faviconInput.addEventListener('change', function() {
      readFilePreview(this, 'faviconPreviewImg', 'faviconPlaceholderIcon', 'faviconPreviewWrap');
    });
  }

  // Dropzone drag & drop helpers
  function setupDropZone(dropZoneId, fileInputId) {
    const dropZone = document.getElementById(dropZoneId);
    const fileInput = document.getElementById(fileInputId);
    if (!dropZone || !fileInput) return;

    dropZone.addEventListener('click', function(e) {
      if (e.target !== fileInput) fileInput.click();
    });

    ['dragenter', 'dragover'].forEach(eventName => {
      dropZone.addEventListener(eventName, function(e) {
        e.preventDefault();
        dropZone.classList.add('dragover');
      }, false);
    });

    ['dragleave', 'drop'].forEach(eventName => {
      dropZone.addEventListener(eventName, function(e) {
        e.preventDefault();
        dropZone.classList.remove('dragover');
      }, false);
    });

    dropZone.addEventListener('drop', function(e) {
      const dt = e.dataTransfer;
      if (dt && dt.files && dt.files.length) {
        fileInput.files = dt.files;
        fileInput.dispatchEvent(new Event('change'));
      }
    });
  }

  setupDropZone('logoDropZone', 'logoFileInput');
  setupDropZone('faviconDropZone', 'faviconFileInput');

  // Tab persistence via URL hash
  if (window.location.hash) {
    const activeTabTrigger = document.querySelector(`.appearance-tabs [data-bs-target="${window.location.hash}"]`);
    if (activeTabTrigger && window.bootstrap && window.bootstrap.Tab) {
      const tab = new bootstrap.Tab(activeTabTrigger);
      tab.show();
    }
  }

  document.querySelectorAll('.appearance-tabs [data-bs-toggle="tab"]').forEach(tabBtn => {
    tabBtn.addEventListener('shown.bs.tab', function(e) {
      const target = e.target.getAttribute('data-bs-target');
      if (target) history.replaceState(null, '', target);
    });
  });

  // Keyboard support for theme cards
  document.querySelectorAll('#themesGrid .preset-card').forEach(function(card) {
    card.addEventListener('keydown', function(e) {
      if (e.key === 'Enter' || e.key === ' ') {
        e.preventDefault();
        const themeId = card.getAttribute('data-theme');
        selectTheme(themeId);
      }
    });
  });

  // Highlight initial active theme card
  const currentThemeId = document.getElementById('themeNameHidden')?.value?.trim() || 'minimal';
  highlightActiveTheme(currentThemeId);
});