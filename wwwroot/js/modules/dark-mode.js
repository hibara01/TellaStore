// Dark Mode Module — إدارة الوضع الليلي/النهاري ونظام الثيمات
// يعتمد على: متغيرات CSS في 00-tokens.css + class .dark على <html> + attribute data-theme
// التهيئة تتم في site.js DOMContentLoaded
//
// قواعد الأولوية (مصدر الحقيقة):
//   1) اختيار الزائر الصريح: يتسجل في localStorage فقط عند ضغط زر الوضع الليلي (theme_set=true).
//   2) إعداد الأدمن: data-dark-default على وسم <html>.
//   تفضيل نظام الجهاز لا يغلب إعداد الأدمن، والثيم (data-theme) دايماً من السيرفر ومش بيتخزن في المتصفح.

'use strict';
window.Tella = window.Tella || {};

window.Tella.darkMode = (function () {
  // Sync icon to match current state
  function syncDarkModeIcon(isDarkMode) {
    var icon = document.getElementById('darkModeIcon');
    if (icon) {
      icon.classList.toggle('bi-sun', isDarkMode);
      icon.classList.toggle('bi-moon', !isDarkMode);
      var btn = icon.closest('button');
      btn?.setAttribute('aria-pressed', String(isDarkMode));
    }
  }

  // Apply dark mode state to document and UI.
  // persist=true فقط لما الزائر هو اللي ضغط الزر — التهيئة التلقائية ما بتحفظش حاجة.
  function applyDarkModeState(isDarkMode, persist) {
    document.documentElement.classList.toggle('dark', isDarkMode);
    syncDarkModeIcon(isDarkMode);
    if (persist === true) {
      try {
        localStorage.setItem('darkMode', String(isDarkMode));
        localStorage.setItem('theme_set', 'true');
      } catch (_) {}
    }
  }

  // Toggle dark mode (called from button click)
  function toggleDarkMode() {
    var newMode = !document.documentElement.classList.contains('dark');
    document.documentElement.classList.add('theme-transition');
    applyDarkModeState(newMode, true);
    setTimeout(function () {
      document.documentElement.classList.remove('theme-transition');
    }, 400);
  }

  // Set active curated theme (minimal, luxury, emerald, nordic, violet) — للمعاينة فقط، بدون تخزين في المتصفح
  function setTheme(themeName) {
    if (!themeName) return;
    document.documentElement.classList.add('theme-transition');
    document.documentElement.setAttribute('data-theme', themeName);
    setTimeout(function () {
      document.documentElement.classList.remove('theme-transition');
    }, 400);
  }

  // Get active theme
  function getTheme() {
    return document.documentElement.getAttribute('data-theme') || 'minimal';
  }

  // Initialize dark mode (الثيم جاي من السيرفر في data-theme ومش بنلمسه هنا)
  // يتبع نفس منطق السكربت اللي في <head> في _Layout عشان ما يحصلش وميض أو اختلاف:
  //   اختيار الزائر الصريح ← إعداد الأدمن (light | dark | auto)
  function init() {
    var stored = null;
    var explicit = false;
    try {
      explicit = localStorage.getItem('theme_set') === 'true';
      if (explicit) stored = localStorage.getItem('darkMode');
      // تنظيف المفتاح القديم اللي كان بيغلب ثيم الأدمن
      localStorage.removeItem('tellastore_theme');
    } catch (_) {}

    var pref = document.documentElement.dataset.darkDefault || 'light';
    var mq = window.matchMedia ? window.matchMedia('(prefers-color-scheme: dark)') : null;
    var initialMode;
    if (stored !== null) initialMode = stored === 'true';
    else if (pref === 'auto') initialMode = !!(mq && mq.matches);
    else initialMode = pref === 'dark';

    // persist=false: مجرد مزامنة للواجهة، مش اختيار من الزائر
    applyDarkModeState(initialMode, false);

    // في الوضع التلقائي ومن غير اختيار صريح: نتابع تغيّر إعداد الجهاز (مثلاً جدول الليل/النهار)
    if (stored === null && pref === 'auto' && mq) {
      var onChange = function (e) {
        var hasExplicit = false;
        try { hasExplicit = localStorage.getItem('theme_set') === 'true'; } catch (_) {}
        if (!hasExplicit) applyDarkModeState(e.matches, false);
      };
      if (mq.addEventListener) mq.addEventListener('change', onChange);
      else if (mq.addListener) mq.addListener(onChange);
    }
  }

  return {
    applyDarkModeState: applyDarkModeState,
    toggleDarkMode: toggleDarkMode,
    setTheme: setTheme,
    getTheme: getTheme,
    init: init
  };
})();
