'use strict';
(function() {
  window.Tella = window.Tella || {};
  
  window.Tella.validation = {
    init: function(formSelector) {
      var forms = document.querySelectorAll(formSelector || 'form.needs-validation, form[data-validate]');
      forms.forEach(function(form) {
        form.addEventListener('submit', function(e) {
          var inputs = form.querySelectorAll('input, select, textarea');
          var firstInvalid = null;
          inputs.forEach(function(input) {
            window.Tella.validation.validateField(input);
            if (input.hasAttribute('required') && !input.value.trim()) {
              if (!firstInvalid) firstInvalid = input;
            }
          });

          // P2 FIX: فحص الصلاحية أولًا — لا نُظهر Spinner إلا عند إرسال فعلي ناجح
          // (السابق كان يُظهر Spinner ثم يعمل preventDefault للنموذج غير الصالح فيعلق الزر)
          if (!form.checkValidity()) {
            e.preventDefault();
            e.stopPropagation();
            if (firstInvalid) firstInvalid.focus();
            form.classList.add('was-validated');
            return;
          }

          var submitBtn = form.querySelector('button[type="submit"]');
          if (submitBtn && !submitBtn.classList.contains('btn-loading')) {
            submitBtn.classList.add('btn-loading');
            var textSpan = document.createElement('span');
            textSpan.className = 'btn-text';
            textSpan.textContent = submitBtn.textContent;
            submitBtn.textContent = '';
            submitBtn.appendChild(textSpan);
          }
        });
        
        // Real-time validation on blur
        form.querySelectorAll('input[required], select[required]').forEach(function(input) {
          input.addEventListener('blur', function() {
            window.Tella.validation.validateField(this);
          });
          input.addEventListener('input', function() {
            if (this.classList.contains('input-invalid') || this.classList.contains('input-valid')) {
              window.Tella.validation.validateField(this);
            }
          });
        });
      });
    },
    
    validateField: function(input) {
      if (!input) return;
      input.classList.remove('input-valid', 'input-invalid');
      if (!input.value || !input.checkValidity()) {
        input.classList.add('input-invalid');
      } else {
        input.classList.add('input-valid');
      }
    }
  };
})();
