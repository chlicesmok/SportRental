(() => {
  // Тема и состояние текущего аккаунта.
  const root = document.documentElement;
  const account = document.body.dataset.account || '';
  let favoriteIds = [];
  let favoriteBusy = false;
  localStorage.removeItem('melody-favorites');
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

  // Корзина хранится в браузере. Перед оформлением сервер повторно проверяет
  // цены, количество и наличие каждого товара.
  const cartKey = 'melody-cart';
  const getCart = () => {
    try { const data = JSON.parse(localStorage.getItem(cartKey)); return Array.isArray(data) ? data.filter(x => Number.isInteger(x.id) && Number.isInteger(x.qty) && x.qty > 0) : []; }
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
    const total = cart.reduce((sum, item) => sum + item.price * item.qty, 0);
    document.querySelectorAll('.cart-toggle').forEach(button => {
      button.setAttribute('aria-label', `Корзина: ${count} шт., ${money(total)}`);
      button.title = `В корзине ${count} шт. на ${money(total)}`;
      button.classList.toggle('has-items', count > 0);
    });
    document.querySelectorAll('.cart-item-count').forEach(label => label.textContent = `${count} шт.`);
    document.querySelectorAll('.cart-caption').forEach(label => label.textContent = count ? `${count} шт.` : 'Корзина');
    window.dispatchEvent(new CustomEvent('melody:cart-updated'));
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

  // Делегирование кликов позволяет обслуживать и каталог, и карточку товара,
  // и строки корзины, которые создаются после загрузки страницы.
  document.addEventListener('click', async event => {
    const addButton = event.target.closest('.js-add-cart');
    if (addButton) {
      const cart = getCart();
      const id = Number(addButton.dataset.id);
      const current = cart.find(item => item.id === id);
      const stock = Number(current?.stock ?? addButton.closest('[data-stock]')?.dataset.stock ?? 99);
      if (stock <= (current?.qty || 0)) { showToast('Больше нет на складе'); return; }
      if (current) {
        current.qty += 1;
        current.name = addButton.dataset.name;
        current.imageUrl = addButton.dataset.image;
      }
      else cart.push({ id, name: addButton.dataset.name, price: Number(addButton.dataset.price), accent: addButton.dataset.accent, imageUrl: addButton.dataset.image, stock, qty: 1 });
      saveCart(cart);
      renderCart();
      document.querySelector('.cart-toggle')?.animate([{transform:'scale(1)'},{transform:'scale(1.1)'},{transform:'scale(1)'}], {duration:260});
      showToast('Добавлено в корзину');
      return;
    }

    const cartButton = event.target.closest('[data-cart-action]');
    if (cartButton) {
      const cart = getCart();
      const id = Number(cartButton.dataset.id);
      const item = cart.find(entry => entry.id === id);
      if (!item) return;
      if (cartButton.dataset.cartAction === 'plus') {
        if (item.qty >= (item.stock ?? 99)) { showToast('Больше нет на складе'); return; }
        item.qty += 1;
      }
      if (cartButton.dataset.cartAction === 'minus') item.qty -= 1;
      const next = cartButton.dataset.cartAction === 'remove' ? cart.filter(entry => entry.id !== id) : cart.filter(entry => entry.qty > 0);
      saveCart(next);
      renderCart();
      return;
    }

    const favorite = event.target.closest('.favorite-button, .product-favorite');
    if (favorite) {
      event.preventDefault();
      if (!account) {
        location.href = '/Account/Login?returnUrl=' + encodeURIComponent(location.pathname + location.search);
        return;
      }
      if (favoriteBusy) return;
      const id = Number(favorite.dataset.productId);
      if (!Number.isInteger(id) || id < 1) return;
      favoriteBusy = true;
      try {
        const body = new FormData();
        body.set('productId', id);
        body.set('__RequestVerificationToken', document.querySelector('#favorites-token input')?.value || '');
        const response = await fetch('/Catalog/ToggleFavorite', { method: 'POST', body });
        if (response.redirected) { location.reload(); return; }
        if (!response.ok) throw new Error('favorite');
        const data = await response.json();
        if (data.account !== account) { location.reload(); return; }
        favoriteIds = data.ids;
        renderFavorites();
        localStorage.setItem('melody-favorites-update', String(Date.now()));
        showToast(favoriteIds.includes(id) ? 'Сохранено в избранном · раздел ♡ вверху' : 'Удалено из избранного');
      } catch { showToast('Не удалось сохранить избранное. Попробуйте ещё раз.'); }
      finally { favoriteBusy = false; }
    }
  });

  // Избранное приходит с сервера и принадлежит аккаунту, а не браузеру.
  const renderFavorites = () => {
    const ids = favoriteIds;
    document.querySelectorAll('.favorite-button, .product-favorite').forEach(button => {
      const selected = ids.includes(Number(button.dataset.productId));
      button.classList.toggle('selected', selected);
      button.setAttribute('aria-pressed', String(selected));
      button.title = selected ? 'Удалить из избранного' : 'Добавить в избранное';
      const name = button.closest('.product-card')?.querySelector('.product-card__title')?.textContent?.trim() || document.querySelector('.product-info h1')?.textContent?.trim() || '';
      button.setAttribute('aria-label', `${selected ? 'Удалить' : 'Добавить'} ${name} ${selected ? 'из избранного' : 'в избранное'}`);
      button.textContent = selected ? '♥' : '♡';
    });
    document.querySelectorAll('.favorites-count').forEach(label => { label.textContent = ids.length; label.hidden = !ids.length; });
    let visible = 0;
    document.querySelectorAll('[data-favorites-page] .product-card').forEach(card => { card.hidden = !ids.includes(Number(card.dataset.productId)); if (!card.hidden) visible++; });
    document.querySelectorAll('[data-favorites-total]').forEach(label => label.textContent = visible);
    document.querySelectorAll('[data-favorites-empty]').forEach(block => block.hidden = visible > 0);
    document.querySelector('[data-favorites-page]')?.classList.add('is-ready');
  };
  renderFavorites();
  const loadFavorites = async () => {
    if (document.body.dataset.account === undefined) return;
    try {
      const response = await fetch('/Catalog/FavoritesData', { cache: 'no-store' });
      if (!response.ok) return;
      const data = await response.json();
      if (data.account !== account) { location.reload(); return; }
      favoriteIds = data.ids;
      renderFavorites();
    } catch { if (account) showToast('Не удалось загрузить избранное. Обновите страницу.'); }
  };
  loadFavorites();
  window.addEventListener('focus', loadFavorites);
  window.addEventListener('pageshow', event => { if (event.persisted) location.reload(); });
  document.querySelectorAll('input[type="email"]').forEach(input => {
    input.pattern = String.raw`[^\s@]+@(?:[A-Za-z0-9]+(?:-[A-Za-z0-9]+)*\.)+[A-Za-z]{2,63}`;
    input.title = 'Полный email с доменом, например name@example.ru';
  });
  if (/^#order-\d+$/.test(location.hash)) {
    const order = document.querySelector(location.hash);
    if (order instanceof HTMLDetailsElement) order.open = true;
  }
  window.addEventListener('storage', event => {
    if (event.key === cartKey) renderCart();
    if (event.key === 'melody-favorites-update') loadFavorites();
  });

  document.querySelectorAll('.password-toggle').forEach(button => button.addEventListener('click', () => {
    const input = button.parentElement.querySelector('input');
    input.type = input.type === 'password' ? 'text' : 'password';
    button.textContent = input.type === 'password' ? '◉' : '◌';
  }));

  // Поиск и фильтр остатков в таблице товаров администратора.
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

  // Карусель инструментов на главной странице.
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
      const currentCart = getCart().filter(item => products.has(Number(item.id))).map(item => {
        const product = products.get(Number(item.id));
        return product ? { ...item, name: product.name, imageUrl: product.imageUrl, price: product.price, stock: product.stock, qty: Math.min(item.qty, product.stock) } : item;
      }).filter(item => item.qty > 0);
      saveCart(currentCart);
      renderCart();
      itemHost?.querySelectorAll('.cart-item__visual span').forEach(label => label.textContent = 'Товар недоступен');
    } catch {
      itemHost?.querySelectorAll('.cart-item__visual span').forEach(label => label.textContent = 'Фото недоступно');
    }
  };
  restoreCartPhotos();
})();
