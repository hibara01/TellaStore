'use strict';
window.Tella = window.Tella || {};

Tella.blurUp = {
  init: function() {
    document.querySelectorAll('img[data-src]').forEach(function(img) {
      Tella.blurUp.load(img);
    });
  },
  load: function(img) {
    var src = img.getAttribute('data-src');
    if (!src) return;

    var placeholder = img.getAttribute('data-placeholder');
    if (placeholder) {
      img.style.backgroundImage = 'url(' + placeholder + ')';
      img.style.backgroundSize = 'cover';
      img.style.backgroundPosition = 'center';
    }

    var fullImg = new Image();
    fullImg.onload = function() {
      img.src = src;
      img.style.backgroundImage = '';
      img.classList.add('loaded');
      img.removeAttribute('data-src');
    };
    fullImg.onerror = function() {
      img.src = src;
      img.classList.add('loaded');
      img.removeAttribute('data-src');
    };
    fullImg.src = src;
  }
};

document.addEventListener('DOMContentLoaded', function() {
  Tella.blurUp.init();
});
