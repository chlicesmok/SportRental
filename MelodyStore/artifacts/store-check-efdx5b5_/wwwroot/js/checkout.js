(() => {
  const cartKey='melody-cart';
  const cart=JSON.parse(localStorage.getItem(cartKey)||'[]');
  const money=v=>new Intl.NumberFormat('ru-RU').format(v)+' ₽';
  const safe=v=>String(v).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  const host=document.getElementById('checkout-items');
  const form=document.getElementById('checkout-form');
  host.innerHTML=cart.length?cart.map(x=>`<div class="checkout-line"><span>${safe(x.name)} × ${x.qty}</span><strong>${money(x.price*x.qty)}</strong></div>`).join(''):'<div class="checkout-empty">Корзина пуста. Вернитесь в каталог.</div>';
  document.getElementById('checkout-total').textContent=money(cart.reduce((s,x)=>s+x.price*x.qty,0));
  document.getElementById('CartJson').value=JSON.stringify(cart.map(x=>({id:x.id,qty:x.qty})));
  const phone=document.getElementById('Phone');
  const formatPhone=()=>{
    let digits=phone.value.replace(/\D/g,'');
    if(digits.startsWith('7')||digits.startsWith('8'))digits=digits.slice(1);
    digits=digits.slice(0,10);
    phone.value=digits.length ? '+7 ('+digits.slice(0,3)+(digits.length>=3?') ':'')+digits.slice(3,6)+(digits.length>6?'-'+digits.slice(6,8):'')+(digits.length>8?'-'+digits.slice(8,10):'') : '';
    phone.setCustomValidity(digits.length && digits.length!==10?'Введите 10 цифр номера после +7.':'');
  };
  phone.addEventListener('input',formatPhone);
  phone.addEventListener('blur',formatPhone);
  document.querySelectorAll('[name="PaymentMethod"]').forEach(radio=>radio.addEventListener('change',()=>{
    form.querySelector('button[type="submit"]').textContent=radio.value==='cash'?'Оформить заказ':'Перейти к оплате';
  }));
  form.addEventListener('submit',e=>{
    formatPhone();
    if(!cart.length||!form.checkValidity()){e.preventDefault();form.reportValidity();}
  });
})();
