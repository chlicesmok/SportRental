(() => {
  const root = document.documentElement;
  const themeButtons = document.querySelectorAll('.theme-toggle');

  const syncThemeIcon = () => {
    const isDark = root.dataset.theme !== 'light';
    document.querySelectorAll('.theme-icon').forEach(icon => icon.textContent = isDark ? '☼' : '☾');
  };

  themeButtons.forEach(button => button.addEventListener('click', () => {
    root.dataset.theme = root.dataset.theme === 'light' ? 'dark' : 'light';
    localStorage.setItem('melody-theme', root.dataset.theme);
    syncThemeIcon();
  }));
  syncThemeIcon();

  const cartKey = 'melody-cart';
  const getCart = () => {
    try { return JSON.parse(localStorage.getItem(cartKey)) || []; }
    catch { return []; }
  };
  const saveCart = cart => localStorage.setItem(cartKey, JSON.stringify(cart));
  const money = value => new Intl.NumberFormat('ru-RU').format(value) + ' ₽';
  const escapeHtml = value => String(value).replace(/[&<>'"]/g, char => ({'&':'&amp;','<':'&lt;','>':'&gt;',"'":'&#39;','"':'&quot;'}[char]));
  const photoUrl = value => {
    try {
      const url = new URL(value || '', location.origin);
      return value && (url.origin === location.origin || url.protocol === 'https:') ? url.href : '';
    } catch { return ''; }
  };

  const drawer = document.querySelector('.cart-drawer');
  const overlay = document.querySelector('.drawer-overlay');
  const itemHost = document.querySelector('.cart-items');
  const emptyState = document.querySelector('.cart-empty');
  const summary = document.querySelector('.cart-summary');
  const countLabels = document.querySelectorAll('.cart-count');
  const totalLabel = document.querySelector('.cart-total');

  const renderCart = () => {
    const cart = getCart();
    const count = cart.reduce((total, item) => total + item.qty, 0);
    countLabels.forEach(label => label.textContent = count);
    if (!itemHost) return;

    itemHost.innerHTML = cart.map(item => `
      <div class="cart-item">
        <a class="cart-item__visual" href="/Catalog/Details/${Number(item.id)}" aria-label="Открыть ${escapeHtml(item.name)}">${photoUrl(item.imageUrl) ? `<img src="${escapeHtml(photoUrl(item.imageUrl))}" alt="${escapeHtml(item.name)}" width="76" height="90">` : '<span>Фото загружается…</span>'}</a>
        <div><h4>${escapeHtml(item.name)}</h4><small>${money(item.price)}</small>
          <div class="cart-item__controls"><button data-cart-action="minus" data-id="${item.id}">−</button><span>${item.qty}</span><button data-cart-action="plus" data-id="${item.id}">+</button></div>
        </div>
        <button class="cart-remove" data-cart-action="remove" data-id="${item.id}" aria-label="Удалить">×</button>
      </div>`).join('');

    const isEmpty = cart.length === 0;
    if (emptyState) emptyState.hidden = !isEmpty;
    if (summary) summary.hidden = isEmpty;
    if (totalLabel) totalLabel.textContent = money(cart.reduce((total, item) => total + item.price * item.qty, 0));
  };

  const setDrawer = open => {
    if (!drawer || !overlay) return;
    drawer.classList.toggle('open', open);
    drawer.setAttribute('aria-hidden', String(!open));
    overlay.hidden = !open;
    document.body.style.overflow = open ? 'hidden' : '';
  };

  document.querySelectorAll('.cart-toggle').forEach(button => button.addEventListener('click', () => setDrawer(true)));
  document.querySelectorAll('.cart-close').forEach(button => button.addEventListener('click', () => setDrawer(false)));
  overlay?.addEventListener('click', () => setDrawer(false));
  document.addEventListener('keydown', event => { if (event.key === 'Escape') setDrawer(false); });

  const showToast = message => {
    const toast = document.querySelector('.toast');
    if (!toast) return;
    toast.textContent = message;
    toast.classList.add('show');
    window.clearTimeout(window.melodyToastTimer);
    window.melodyToastTimer = window.setTimeout(() => toast.classList.remove('show'), 1800);
  };

  document.addEventListener('click', event => {
    const addButton = event.target.closest('.js-add-cart');
    if (addButton) {
      const cart = getCart();
      const id = Number(addButton.dataset.id);
      const current = cart.find(item => item.id === id);
      if (current) {
        current.qty += 1;
        current.name = addButton.dataset.name;
        current.imageUrl = addButton.dataset.image;
      }
      else cart.push({ id, name: addButton.dataset.name, price: Number(addButton.dataset.price), accent: addButton.dataset.accent, imageUrl: addButton.dataset.image, qty: 1 });
      saveCart(cart);
      renderCart();
      showToast('Добавлено в корзину');
      return;
    }

    const cartButton = event.target.closest('[data-cart-action]');
    if (cartButton) {
      const cart = getCart();
      const id = Number(cartButton.dataset.id);
      const item = cart.find(entry => entry.id === id);
      if (!item) return;
      if (cartButton.dataset.cartAction === 'plus') item.qty += 1;
      if (cartButton.dataset.cartAction === 'minus') item.qty -= 1;
      const next = cartButton.dataset.cartAction === 'remove' ? cart.filter(entry => entry.id !== id) : cart.filter(entry => entry.qty > 0);
      saveCart(next);
      renderCart();
      return;
    }

    const favorite = event.target.closest('.favorite-button, .product-favorite');
    if (favorite) {
      event.preventDefault();
      favorite.classList.toggle('selected');
      favorite.textContent = favorite.classList.contains('selected') ? '♥' : '♡';
      showToast(favorite.classList.contains('selected') ? 'Добавлено в избранное' : 'Удалено из избранного');
    }
  });

  document.querySelectorAll('.password-toggle').forEach(button => button.addEventListener('click', () => {
    const input = button.parentElement.querySelector('input');
    input.type = input.type === 'password' ? 'text' : 'password';
    button.textContent = input.type === 'password' ? '◉' : '◌';
  }));

  const adminSearch = document.querySelector('.admin-search input');
  const productRows = [...document.querySelectorAll('.products-table tbody tr')];
  let stockFilter = 'all';
  const filterAdminRows = () => {
    const query = (adminSearch?.value || '').trim().toLowerCase();
    productRows.forEach(row => {
      const stock = Number(row.dataset.stock || 0);
      const stockMatches = stockFilter === 'all' || (stockFilter === 'available' && stock > 0) || (stockFilter === 'low' && stock > 0 && stock < 5);
      row.hidden = !stockMatches || !row.textContent.toLowerCase().includes(query);
    });
  };
  adminSearch?.addEventListener('input', filterAdminRows);
  document.querySelectorAll('.filter-button').forEach((button, index) => button.addEventListener('click', () => {
    document.querySelectorAll('.filter-button').forEach(item => item.classList.remove('active'));
    button.classList.add('active'); stockFilter = ['all', 'available', 'low'][index] || 'all'; filterAdminRows();
  }));

  const slides = [...document.querySelectorAll('.showcase-slide')];
  let currentSlide = 0;
  const showSlide = index => {
    if (!slides.length) return;
    currentSlide = (index + slides.length) % slides.length;
    slides.forEach((slide, i) => {
      const active = i === currentSlide;
      slide.classList.toggle('active', active);
      slide.setAttribute('aria-hidden', String(!active));
      slide.inert = !active;
    });
  };
  document.querySelector('.slider-prev')?.addEventListener('click', () => showSlide(currentSlide - 1));
  document.querySelector('.slider-next')?.addEventListener('click', () => showSlide(currentSlide + 1));
  showSlide(0);

  renderCart();

  // Older saved carts contain only IDs and names. Restore their current photos
  // from the same catalog used by the product page, including administrator uploads.
  const restoreCartPhotos = async () => {
    const cart = getCart();
    if (!cart.length) return;
    try {
      const query = cart.map(item => 'ids=' + encodeURIComponent(item.id)).join('&');
      const response = await fetch('/Catalog/CartProducts?' + query);
      if (!response.ok) return;
      const products = new Map((await response.json()).map(product => [product.id, product]));
      const currentCart = getCart().map(item => {
        const product = products.get(Number(item.id));
        return product ? { ...item, name: product.name, imageUrl: product.imageUrl } : item;
      });
      saveCart(currentCart);
      renderCart();
      itemHost?.querySelectorAll('.cart-item__visual span').forEach(label => label.textContent = 'Товар недоступен');
    } catch {
      itemHost?.querySelectorAll('.cart-item__visual span').forEach(label => label.textContent = 'Фото недоступно');
    }
  };
  restoreCartPhotos();
})();
