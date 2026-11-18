// المعاينة الحية لصفحة المظهر — iframe بيعرض المتجر الفعلي (same-origin)،
// والـ JS بيغيّر data-theme وكلاس dark وقيم --radius-* جوّه الـ iframe لحظيًا من غير حفظ.
// اللي مش بيتعاين لحظيًا (وده مقصود): الصور، CustomCss، الشعار، النصوص — بتظهر بعد الحفظ (reload() بيتنادى تلقائيًا).
'use strict';

window.AppearancePreview = (function () {
  // ⚠️ لازم تطابق BuildCssVariables في Services/AppearanceService.cs بالظبط.
  // أي تغيير في القيم هناك لازم يتنسخ هنا (الترتيب: sm, md, lg, xl, button, base).
  var RADIUS = {
    sharp:   { '--radius-sm': '0px',  '--radius-md': '0px',  '--radius-lg': '0px',  '--radius-xl': '0px',  '--button-radius': '0px',   '--radius': '0px'   },
    pill:    { '--radius-sm': '12px', '--radius-md': '20px', '--radius-lg': '28px', '--radius-xl': '36px', '--button-radius': '999px', '--radius': '999px' },
    rounded: { '--radius-sm': '8px',  '--radius-md': '12px', '--radius-lg': '16px', '--radius-xl': '20px', '--button-radius': '999px', '--radius': '12px'  }
  };

  function $(id) { return document.getElementById(id); }

  function checkedValue(name, fallback) {
    var el = document.querySelector('input[name="' + name + '"]:checked');
    return el ? el.value : fallback;
  }

  // نفس منطق الـ <head> في _Layout: light | dark | auto
  function resolveDark(pref, win) {
    if (pref === 'dark') return true;
    if (pref === 'light') return false;
    return !!(win.matchMedia && win.matchMedia('(prefers-color-scheme: dark)').matches);
  }

  function readFormState() {
    var themeEl = $('themeNameHidden');
    return {
      theme: ((themeEl && themeEl.value) || 'minimal').trim().toLowerCase(),
      radius: checkedValue('CornerStyle', 'rounded'),
      dark: checkedValue('DarkModePreference', 'light')
    };
  }

  function sync() {
    var frame = $('storePreview');
    if (!frame || !frame.getAttribute('src')) return; // لسه ما اتفتحتش
    var win = frame.contentWindow, doc;
    try { doc = frame.contentDocument; } catch (_) { return; }
    if (!win || !doc || !doc.documentElement) return;

    var root = doc.documentElement;
    var state = readFormState();

    // الثيم
    if (root.getAttribute('data-theme') !== state.theme) {
      if (win.Tella && win.Tella.darkMode && win.Tella.darkMode.setTheme) win.Tella.darkMode.setTheme(state.theme);
      else root.setAttribute('data-theme', state.theme);
    }

    // الوضع الليلي — persist=false عشان المعاينة ما تكتبش حاجة في localStorage بتاع الزائر
    var isDark = resolveDark(state.dark, win);
    if (win.Tella && win.Tella.darkMode && win.Tella.darkMode.applyDarkModeState) win.Tella.darkMode.applyDarkModeState(isDark, false);
    else root.classList.toggle('dark', isDark);

    // الحواف — inline style على <html> بيغلب :root{} في <style id="site-appearance-vars">
    var map = RADIUS[state.radius] || RADIUS.rounded;
    Object.keys(map).forEach(function (k) { root.style.setProperty(k, map[k]); });
  }

  function reload() {
    var frame = $('storePreview');
    if (!frame || !frame.getAttribute('src')) return;
    try { frame.contentWindow.location.reload(); }
    catch (_) { frame.src = frame.getAttribute('src'); }
  }

  function setOpen(open) {
    var panel = $('appearancePreviewPanel');
    var frame = $('storePreview');
    var btn = $('apPreviewToggle');
    if (!panel || !frame) return;
    panel.hidden = !open;
    if (btn) btn.setAttribute('aria-expanded', String(open));
    // تحميل كسول: الـ iframe ما بيتحمّل غير أول مرة الأدمن يفتح المعاينة
    if (open && !frame.getAttribute('src')) frame.src = '/';
  }

  function isOpen() {
    var panel = $('appearancePreviewPanel');
    return !!panel && !panel.hidden;
  }

  document.addEventListener('DOMContentLoaded', function () {
    var frame = $('storePreview');
    if (!frame) return;

    // لازم نعيد المزامنة بعد كل تحميل للـ iframe (أول مرة، أو لما الأدمن يتنقل جوّه المعاينة):
    // dark-mode.js جوّه المتجر بيطبّق اختيار الزائر من localStorage وممكن يغلب اللي ضبطناه،
    // وحدث load بيجي بعد DOMContentLoaded فمزامنتنا هي الأخيرة.
    frame.addEventListener('load', sync);

    document.querySelectorAll('input[name="CornerStyle"], input[name="DarkModePreference"]').forEach(function (el) {
      el.addEventListener('change', sync);
    });

    var toggle = $('apPreviewToggle');
    if (toggle) toggle.addEventListener('click', function () { setOpen(!isOpen()); });
    var close = $('apPreviewClose');
    if (close) close.addEventListener('click', function () { setOpen(false); });
    var refresh = $('apPreviewReload');
    if (refresh) refresh.addEventListener('click', reload);
    var wide = $('apPreviewWide');
    if (wide) wide.addEventListener('click', function () {
      var panel = $('appearancePreviewPanel');
      if (!panel) return;
      var on = panel.classList.toggle('ap-preview--wide');
      wide.setAttribute('aria-pressed', String(on));
    });
  });

  return { sync: sync, reload: reload, open: function () { setOpen(true); }, close: function () { setOpen(false); } };
})();
