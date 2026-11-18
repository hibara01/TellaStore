(function () {
  'use strict';

  /* ── Dashboard State ── */
  var dash = {
    clockEl: null,
    statEls: [],
    animated: false
  };

  /* ── Count-Up Animation ── */
  function animateCountUp(el) {
    var finalText = el.getAttribute('data-value') || el.textContent;
    var finalNum = parseFloat(finalText.replace(/[^0-9.\-]/g, ''));
    if (isNaN(finalNum)) return;

    var isCurrency = el.classList.contains('dash-currency');
    var duration = 1200;
    var start = 0;
    var startTime = null;

    function step(timestamp) {
      if (!startTime) startTime = timestamp;
      var progress = Math.min((timestamp - startTime) / duration, 1);
      var eased = 1 - Math.pow(1 - progress, 3);
      var current = start + (finalNum - start) * eased;

      if (isCurrency) {
        el.textContent = Math.round(current).toLocaleString() + ' ج.م';
      } else if (finalText.indexOf('%') > -1) {
        el.textContent = Math.round(current) + '%';
      } else {
        el.textContent = Math.round(current).toLocaleString();
      }

      if (progress < 1) {
        requestAnimationFrame(step);
      } else {
        el.textContent = finalText;
      }
    }

    requestAnimationFrame(step);
  }

  /* ── Staggered Card Entry ── */
  function staggerCards() {
    var cards = document.querySelectorAll('.dash-card');
    cards.forEach(function (card, i) {
      card.style.animationDelay = (i * 0.07) + 's';
      card.style.opacity = '0';
      // Force reflow then set animation
      void card.offsetWidth;
      card.style.animationName = 'dashFadeIn';
      card.style.opacity = '1';
    });
  }

  /* ── Donut Chart ── */
  function renderDonut() {
    var donut = document.querySelector('.dash-donut');
    if (!donut) return;

    var pending = parseFloat(donut.getAttribute('data-pending')) || 0;
    var shipped = parseFloat(donut.getAttribute('data-shipped')) || 0;
    var delivered = parseFloat(donut.getAttribute('data-delivered')) || 0;
    var cancelled = parseFloat(donut.getAttribute('data-cancelled')) || 0;
    var total = pending + shipped + delivered + cancelled;

    if (total === 0) {
      donut.style.background = '#e5e7eb';
      return;
    }

    var pPct = (pending / total) * 100;
    var sPct = (shipped / total) * 100;
    var dPct = (delivered / total) * 100;
    var cPct = (cancelled / total) * 100;

    // Build conic-gradient string
    var stops = [];
    var currentAngle = 0;

    if (dPct > 0) {
      stops.push('#16A34A ' + currentAngle + '% ' + (currentAngle + dPct) + '%');
      currentAngle += dPct;
    }
    if (sPct > 0) {
      stops.push('#7C3AED ' + currentAngle + '% ' + (currentAngle + sPct) + '%');
      currentAngle += sPct;
    }
    if (pPct > 0) {
      stops.push('#D97706 ' + currentAngle + '% ' + (currentAngle + pPct) + '%');
      currentAngle += pPct;
    }
    if (cPct > 0) {
      stops.push('#DC2626 ' + currentAngle + '% 100%');
    }

    donut.style.background = 'conic-gradient(' + stops.join(', ') + ')';

    // Update hole total
    var holeValue = donut.parentElement.querySelector('.dash-donut-hole-value');
    if (holeValue) {
      holeValue.textContent = total;
    }
  }

  /* ── Clock ── */
  function updateClock() {
    var el = document.getElementById('dashClock');
    if (!el) return;

    var now = new Date();
    var timeStr = now.toLocaleDateString('ar-EG', {
      weekday: 'long',
      year: 'numeric',
      month: 'long',
      day: 'numeric',
      hour: '2-digit',
      minute: '2-digit'
    });
    el.textContent = '\u0627\u0644\u0622\u0646: ' + timeStr;
  }

  /* ── Relative Time for Orders ── */
  function updateRelativeTimes() {
    document.querySelectorAll('[data-created]').forEach(function (el) {
      var iso = el.getAttribute('data-created');
      if (!iso) return;
      var d = new Date(iso);
      if (isNaN(d.getTime())) return;

      var seconds = Math.floor((new Date() - d) / 1000);
      var text;

      if (seconds < 60) {
        text = '\u0627\u0644\u0622\u0646';
      } else if (seconds < 3600) {
        text = '\u0645\u0646\u0630 ' + Math.floor(seconds / 60) + ' \u062F\u0642\u064A\u0642\u0629';
      } else if (seconds < 86400) {
        text = '\u0645\u0646\u0630 ' + Math.floor(seconds / 3600) + ' \u0633\u0627\u0639\u0629';
      } else if (seconds < 2592000) {
        text = '\u0645\u0646\u0630 ' + Math.floor(seconds / 86400) + ' \u064A\u0648\u0645';
      } else if (seconds < 31536000) {
        text = '\u0645\u0646\u0630 ' + Math.floor(seconds / 2592000) + ' \u0634\u0647\u0631';
      } else {
        text = '\u0645\u0646\u0630 ' + Math.floor(seconds / 31536000) + ' \u0633\u0646\u0629';
      }

      el.textContent = text;
    });
  }

  /* ── Auto-refresh Note ── */
  function updateRefreshNote() {
    var el = document.getElementById('dashRefreshNote');
    if (!el) return;

    var now = new Date();
    var timeStr = now.toLocaleTimeString('ar-EG', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
    el.textContent = '\u0622\u062E\u0631 \u062A\u062D\u062F\u064A\u062B: ' + timeStr;
  }

  /* ── Init ── */
  document.addEventListener('DOMContentLoaded', function () {
    // Clock
    updateClock();
    setInterval(updateClock, 60000);

    // Relative times
    updateRelativeTimes();
    setInterval(updateRelativeTimes, 60000);

    // Refresh note
    updateRefreshNote();
    setInterval(updateRefreshNote, 30000);

    // Donut
    renderDonut();

    // Stagger cards
    staggerCards();

    // Count-up animation for stat values (with slight delay for stagger)
    setTimeout(function () {
      document.querySelectorAll('.dash-stat-value[data-count]').forEach(function (el) {
        animateCountUp(el);
      });
    }, 200);
  });

})();
