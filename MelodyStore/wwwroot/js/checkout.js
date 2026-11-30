(() => {
  const form = document.getElementById('checkout-form');
  if (!form) return;
  const money = value => new Intl.NumberFormat('ru-RU').format(value) + ' ₽';
  const safe = value => String(value).replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  const bonus = document.getElementById('BonusToSpend');
  const balance = Number(form.dataset.bonusBalance) || 0;
  let maxBonus = 0;
  const cart = () => {
    try { const value = JSON.parse(localStorage.getItem('melody-cart')); return Array.isArray(value) ? value : []; }
    catch { return []; }
  };
  const render = () => {
    const items = cart();
    const subtotal = items.reduce((sum, x) => sum + x.price * x.qty, 0);
    maxBonus = Math.max(0, Math.min(balance, Math.floor(subtotal * .3)));
    const spending = bonus ? Math.max(0, Math.min(maxBonus, Math.floor(Number(bonus.value) || 0))) : 0;
    if (bonus) { bonus.max = maxBonus; bonus.setCustomValidity(Number(bonus.value) > maxBonus ? `Доступно к списанию до ${maxBonus} баллов.` : ''); }
    const total = subtotal - spending;
    document.getElementById('checkout-items').innerHTML = items.length ? items.map(x => `<div class="checkout-line"><span>${safe(x.name)} × ${x.qty}</span><strong>${money(x.price * x.qty)}</strong></div>`).join('') : '<div class="checkout-empty">Корзина пуста. Вернитесь в каталог.</div>';
    document.getElementById('checkout-total').textContent = money(total);
    document.getElementById('bonus-discount').textContent = spending ? '−' + money(spending) : money(0);
    document.getElementById('bonus-earned').textContent = (form.dataset.loyaltyActive === 'true' ? Math.floor(total * .05) : 0) + ' баллов';
    document.getElementById('CartJson').value = JSON.stringify(items.map(x => ({id:x.id, qty:x.qty})));
    const hint = document.getElementById('bonus-limit');
    if (hint) hint.textContent = `Для этого заказа доступно до ${maxBonus} баллов.`;
    const submit = form.querySelector('button[type="submit"]');
    submit.disabled = items.length === 0;
    submit.textContent = form.querySelector('[name="PaymentMethod"]:checked')?.value === 'cash' ? 'Оформить заказ' : 'Перейти к оплате';
  };
  bonus?.addEventListener('input', render);
  document.getElementById('use-max-bonus')?.addEventListener('click', () => { bonus.value = maxBonus; render(); });
  window.addEventListener('melody:cart-updated', render);
  document.querySelectorAll('[name="PaymentMethod"]').forEach(input => input.addEventListener('change', render));
  ['FirstName','LastName','MiddleName'].forEach(id => {
    const input = document.getElementById(id);
    input.addEventListener('input', () => {
      input.value = input.value.replace(/[^\p{L}\p{M} -]/gu, '');
      input.setCustomValidity(input.value && !/^[\p{L}\p{M}]+(?:[ -][\p{L}\p{M}]+)*$/u.test(input.value.trim()) ? 'Используйте буквы, пробел или дефис.' : '');
    });
    input.addEventListener('blur', () => { input.value = input.value.trim(); });
  });
  ['House','Apartment'].forEach(id => {
    const input = document.getElementById(id);
    input.addEventListener('input', () => { input.value = input.value.replace(/[^\p{L}0-9 ,.-]/gu, ''); });
  });
  const phone = document.getElementById('Phone');
  const formatPhone = () => {
    let digits = phone.value.replace(/\D/g, '');
    if (digits.startsWith('7') || digits.startsWith('8')) digits = digits.slice(1);
    digits = digits.slice(0, 10);
    phone.value = digits.length ? '+7 (' + digits.slice(0,3) + (digits.length >= 3 ? ') ' : '') + digits.slice(3,6) + (digits.length > 6 ? '-' + digits.slice(6,8) : '') + (digits.length > 8 ? '-' + digits.slice(8,10) : '') : '';
    phone.setCustomValidity(digits.length && digits.length !== 10 ? 'Введите 10 цифр номера после +7.' : '');
  };
  phone.addEventListener('input', formatPhone);
  phone.addEventListener('blur', formatPhone);
  form.addEventListener('submit', event => {
    formatPhone(); render();
    if (!cart().length || !form.checkValidity()) { event.preventDefault(); form.reportValidity(); }
  });
  render();
})();
