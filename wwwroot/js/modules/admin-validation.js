'use strict';
(function() {
  // Parse data-val-* attributes to native HTML5 validation
  function enhanceAdminForms() {
    var forms = document.querySelectorAll('form');
    forms.forEach(function(form) {
      var inputs = form.querySelectorAll('input, select, textarea');
      inputs.forEach(function(input) {
        // data-val-required → required
        if (input.getAttribute('data-val-required')) {
          input.setAttribute('required', '');
        }
        // data-val-email → type="email"  
        if (input.getAttribute('data-val-email') && input.type === 'text') {
          input.type = 'email';
        }
        // data-val-length → minlength/maxlength
        var lengthVal = input.getAttribute('data-val-length');
        if (lengthVal) {
          var minMatch = lengthVal.match(/MinimumLength\s*=\s*(\d+)/);
          var maxMatch = lengthVal.match(/MaximumLength\s*=\s*(\d+)/);
          if (minMatch) input.setAttribute('minlength', minMatch[1]);
          if (maxMatch) input.setAttribute('maxlength', maxMatch[1]);
        }
        // data-val-range → min/max
        var rangeVal = input.getAttribute('data-val-range');
        if (rangeVal) {
          var minMatch = rangeVal.match(/Minimum\s*=\s*(\d+(?:\.\d+)?)/);
          var maxMatch = rangeVal.match(/Maximum\s*=\s*(\d+(?:\.\d+)?)/);
          if (minMatch) input.setAttribute('min', minMatch[1]);
          if (maxMatch) input.setAttribute('max', maxMatch[1]);
        }
        // data-val-regex → pattern
        var regexVal = input.getAttribute('data-val-regex');
        if (regexVal) {
          var patternMatch = regexVal.match(/Pattern\s*=\s*"([^"]+)"/);
          if (patternMatch) input.setAttribute('pattern', patternMatch[1]);
        }
      });
    });
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', enhanceAdminForms);
  } else {
    enhanceAdminForms();
  }
})();
