(function() {
  'use strict';
  window.Tella = window.Tella || {};
  
  var overlay, inner, closeBtn, prevBtn, nextBtn, imgEl, counterEl;
  var images = [];
  var currentIndex = 0;
  var touchStartX = 0;
  var touchStartY = 0;
  var prevFocus = null;

  function build() {
    if (overlay) return;
    overlay = document.createElement('div');
    overlay.id = 'tella-lightbox';
    overlay.setAttribute('role', 'dialog');
    overlay.setAttribute('aria-modal', 'true');
    overlay.setAttribute('aria-label', 'معرض الصور');
    overlay.style.cssText = [
      'position:fixed;inset:0;z-index:99999;background:rgba(0,0,0,0.92)',
      'display:flex;align-items:center;justify-content:center',
      'opacity:0;pointer-events:none;transition:opacity 0.3s ease',
      'direction:ltr'
    ].join(';');

    inner = document.createElement('div');
    inner.style.cssText = 'position:relative;display:flex;align-items:center;justify-content:center;width:100%;height:100%;padding:3rem';

    closeBtn = document.createElement('button');
    closeBtn.innerHTML = '<i class="bi bi-x-lg"></i>';
    closeBtn.setAttribute('aria-label', 'إغلاق');
    closeBtn.style.cssText = [
      'position:absolute;top:1rem;right:1rem;z-index:2',
      'width:44px;height:44px;border:none;border-radius:50%',
      'background:rgba(255,255,255,0.12);color:#fff',
      'font-size:1.2rem;cursor:pointer;display:flex',
      'align-items:center;justify-content:center',
      'transition:background 0.2s'
    ].join(';');
    closeBtn.onmouseenter = function() { this.style.background = 'rgba(255,255,255,0.22)'; };
    closeBtn.onmouseleave = function() { this.style.background = 'rgba(255,255,255,0.12)'; };

    prevBtn = document.createElement('button');
    prevBtn.innerHTML = '<i class="bi bi-chevron-right"></i>';
    prevBtn.setAttribute('aria-label', 'السابق');
    prevBtn.style.cssText = [
      'position:absolute;right:1rem;top:50%;transform:translateY(-50%);z-index:2',
      'width:48px;height:48px;border:none;border-radius:50%',
      'background:rgba(255,255,255,0.12);color:#fff',
      'font-size:1.5rem;cursor:pointer;display:flex',
      'align-items:center;justify-content:center',
      'transition:background 0.2s,transform 0.2s',
      'opacity:0;pointer-events:none'
    ].join(';');
    prevBtn.onmouseenter = function() { this.style.background = 'rgba(255,255,255,0.22)'; };
    prevBtn.onmouseleave = function() { this.style.background = 'rgba(255,255,255,0.12)'; };

    nextBtn = document.createElement('button');
    nextBtn.innerHTML = '<i class="bi bi-chevron-left"></i>';
    nextBtn.setAttribute('aria-label', 'التالي');
    nextBtn.style.cssText = [
      'position:absolute;left:1rem;top:50%;transform:translateY(-50%);z-index:2',
      'width:48px;height:48px;border:none;border-radius:50%',
      'background:rgba(255,255,255,0.12);color:#fff',
      'font-size:1.5rem;cursor:pointer;display:flex',
      'align-items:center;justify-content:center',
      'transition:background 0.2s,transform 0.2s',
      'opacity:0;pointer-events:none'
    ].join(';');
    nextBtn.onmouseenter = function() { this.style.background = 'rgba(255,255,255,0.22)'; };
    nextBtn.onmouseleave = function() { this.style.background = 'rgba(255,255,255,0.12)'; };

    imgEl = document.createElement('img');
    imgEl.style.cssText = [
      'max-width:100%;max-height:100%;width:auto;height:auto',
      'object-fit:contain;border-radius:4px',
      'box-shadow:0 8px 40px rgba(0,0,0,0.5)',
      'user-select:none;-webkit-user-drag:none',
      'transition:opacity 0.3s ease'
    ].join(';');
    imgEl.alt = '';

    counterEl = document.createElement('div');
    counterEl.style.cssText = [
      'position:absolute;bottom:1.5rem;left:50%;transform:translateX(-50%)',
      'color:rgba(255,255,255,0.7);font-size:0.9rem',
      'font-family:Tajawal,system-ui,sans-serif',
      'background:rgba(0,0,0,0.4);padding:0.4rem 1rem',
      'border-radius:20px;backdrop-filter:blur(4px)'
    ].join(';');

    inner.appendChild(closeBtn);
    inner.appendChild(prevBtn);
    inner.appendChild(nextBtn);
    inner.appendChild(imgEl);
    inner.appendChild(counterEl);
    overlay.appendChild(inner);
    document.body.appendChild(overlay);

    // Events
    closeBtn.onclick = close;
    prevBtn.onclick = function() { navigate(-1); };
    nextBtn.onclick = function() { navigate(1); };
    overlay.onclick = function(e) { if (e.target === overlay) close(); };
    
    // Keyboard
    document.addEventListener('keydown', onKeyDown);
    
    // Touch
    overlay.addEventListener('touchstart', onTouchStart, { passive: true });
    overlay.addEventListener('touchend', onTouchEnd, { passive: true });
  }

  function onKeyDown(e) {
    if (!overlay || !overlay.classList.contains('active')) return;
    if (e.key === 'Escape') { close(); e.preventDefault(); }
    if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
      navigate(e.key === 'ArrowRight' ? -1 : 1);
      e.preventDefault();
    }
  }

  function onTouchStart(e) {
    touchStartX = e.changedTouches[0].screenX;
    touchStartY = e.changedTouches[0].screenY;
  }

  function onTouchEnd(e) {
    var dx = e.changedTouches[0].screenX - touchStartX;
    var dy = e.changedTouches[0].screenY - touchStartY;
    if (Math.abs(dx) > 50 && Math.abs(dx) > Math.abs(dy) * 1.5) {
      navigate(dx > 0 ? -1 : 1);
    }
  }

  function navigate(dir) {
    if (images.length < 2) return;
    currentIndex = (currentIndex + dir + images.length) % images.length;
    renderImage();
    updateNavButtons();
    updateCounter();
  }

  function renderImage() {
    if (!images[currentIndex]) return;
    imgEl.style.opacity = '0';
    setTimeout(function() {
      imgEl.src = images[currentIndex];
      imgEl.style.opacity = '1';
    }, 150);
  }

  function updateNavButtons() {
    var show = images.length > 1;
    prevBtn.style.opacity = show ? '1' : '0';
    prevBtn.style.pointerEvents = show ? 'auto' : 'none';
    nextBtn.style.opacity = show ? '1' : '0';
    nextBtn.style.pointerEvents = show ? 'auto' : 'none';
  }

  function updateCounter() {
    counterEl.textContent = (currentIndex + 1) + ' / ' + images.length;
  }

  function open(startIndex, imageArray) {
    if (!overlay) build();
    prevFocus = document.activeElement;
    images = imageArray || [];
    currentIndex = (startIndex !== undefined && startIndex !== null) ? startIndex : 0;
    if (currentIndex >= images.length) currentIndex = 0;
    if (images.length === 0) return;
    
    renderImage();
    updateNavButtons();
    updateCounter();
    
    overlay.style.pointerEvents = 'auto';
    overlay.classList.add('active');
    overlay.style.opacity = '1';
    document.body.style.overflow = 'hidden';
    
    // Focus close button for accessibility
    setTimeout(function() { closeBtn.focus(); }, 100);
  }

  function close() {
    if (!overlay) return;
    overlay.style.opacity = '0';
    overlay.style.pointerEvents = 'none';
    overlay.classList.remove('active');
    document.body.style.overflow = '';
    if (prevFocus && prevFocus.focus) { prevFocus.focus(); }
    prevFocus = null;
  }

  window.Tella.lightbox = { open: open, close: close };
})();
