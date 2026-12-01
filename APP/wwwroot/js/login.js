/* PROSAEC Total HRMS - login page behaviour (UI only; posting/validation stay server-side). */
(function () {
  'use strict';
  var form = document.getElementById('lpForm');
  if (!form) { return; }

  // Show / hide password
  var toggle = document.getElementById('lpTogglePassword');
  var pwd = document.getElementById('Password');
  if (toggle && pwd) {
    toggle.addEventListener('click', function () {
      var show = pwd.type === 'password';
      pwd.type = show ? 'text' : 'password';
      toggle.setAttribute('aria-pressed', show ? 'true' : 'false');
      toggle.setAttribute('aria-label', show ? 'Hide password' : 'Show password');
      pwd.focus();
    });
  }

  // Prevent double submits + show loading state. Only locks when the client-side
  // (unobtrusive) validation passes, so the user can correct errors and retry.
  var btn = document.getElementById('lpSubmit');
  var submitting = false;
  function unlock() {
    submitting = false;
    if (btn) { btn.classList.remove('is-loading'); btn.removeAttribute('aria-busy'); btn.disabled = false; }
  }
  form.addEventListener('submit', function (e) {
    if (submitting) { e.preventDefault(); return; }
    if (window.jQuery && window.jQuery.fn.valid && !window.jQuery(form).valid()) { return; }
    submitting = true;
    if (btn) {
      btn.classList.add('is-loading');
      btn.setAttribute('aria-busy', 'true');
      // Disable on next tick so the click's form value/submit still goes through.
      setTimeout(function () { btn.disabled = true; }, 0);
    }
  });
  // Back/forward cache restores the page with the button stuck in loading state.
  window.addEventListener('pageshow', function (ev) { if (ev.persisted) { unlock(); } });

  // Focus first field with an error, otherwise username (replaces `autofocus`).
  var firstErr = form.querySelector('.input-validation-error');
  var target = firstErr || (document.getElementById('Username') && !document.getElementById('Username').value ? document.getElementById('Username') : pwd);
  if (target) { target.focus(); }
})();
