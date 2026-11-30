(() => {
  const modal = document.getElementById('add-product-modal');
  const openButton = document.getElementById('open-add-product');

  const closeModal = () => {
    if (!modal) return;
    modal.classList.remove('open');
    modal.setAttribute('aria-hidden', 'true');
  };

  openButton?.addEventListener('click', () => {
    modal.classList.add('open');
    modal.setAttribute('aria-hidden', 'false');
    modal.querySelector('input[name="Name"]')?.focus();
  });

  document.querySelectorAll('[data-close-modal]').forEach(element => element.addEventListener('click', closeModal));
  document.addEventListener('keydown', event => { if (event.key === 'Escape') closeModal(); });

  document.querySelectorAll('input[type="file"][name="photo"]').forEach(input => {
    input.addEventListener('change', () => {
      const file = input.files && input.files[0];
      if (!file) return;
      const scope = input.closest('.photo-upload') || input.closest('.edit-product-preview');
      const preview = scope?.querySelector('img');
      const icon = scope?.querySelector('.photo-upload__icon');
      const hint = scope?.querySelector('small');
      const reader = new FileReader();
      reader.onload = event => {
        if (preview) { preview.src = event.target.result; preview.hidden = false; }
        if (icon) icon.hidden = true;
      };
      reader.readAsDataURL(file);
      if (hint) hint.textContent = file.name + ' · ' + Math.max(1, Math.round(file.size / 1024)) + ' КБ';
    });
  });
})();
