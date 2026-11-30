"""Exercise checkout-to-review flows using an isolated copy of the store data."""
import collections
import html
import http.cookiejar
import json
import os
import pathlib
import re
import shutil
import socket
import subprocess
import tempfile
import time
import urllib.parse
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[1]
DLL = pathlib.Path(os.environ.get('MELODY_TEST_DLL', ROOT / 'bin/Debug/net8.0/MelodyStore.dll'))
BASE = ''


def check(name, passed):
    print(('PASS ' if passed else 'FAIL ') + name, flush=True)
    if not passed:
        raise AssertionError(name)


class Client:
    def __init__(self):
        self.cookies = http.cookiejar.CookieJar()
        self.opener = urllib.request.build_opener(
            urllib.request.ProxyHandler({}), urllib.request.HTTPCookieProcessor(self.cookies))

    def get(self, path):
        with self.opener.open(BASE + path, timeout=10) as response:
            return response.url, response.read().decode('utf-8')

    def post(self, path, fields, token_page='/Checkout'):
        _, page = self.get(token_page)
        token = re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', page)[1]
        data = urllib.parse.urlencode({'__RequestVerificationToken': token, **fields}).encode()
        with self.opener.open(BASE + path, data, timeout=10) as response:
            return response.url, response.read().decode('utf-8')


def form(page):
    return '<form class="review-form"' in page


def decoded(page):
    return html.unescape(page)


def checkout(client, products, email='guest-reviews@example.test', cash=False):
    data = dict(LastName='Проверочный', FirstName='Музыкант', MiddleName='Нет',
                Email=email, Phone='+7 (999) 123-45-67', City='Москва', Street='Проверочная',
                House='12', Apartment='42', PaymentMethod='cash' if cash else 'sbp',
                CartJson=json.dumps([dict(id=pid, qty=1) for pid in products]))
    url, page = client.post('/Checkout', data)
    expected = '/Checkout/Success/' if cash else '/Checkout/Payment/'
    check('checkout reaches ' + expected, expected in url)
    return int(url.rsplit('/', 1)[1]), page


def review(client, pid, oid, text='Отличный инструмент, удобно играть и заниматься дома.', rating=5):
    return client.post('/Catalog/AddReview', dict(productId=pid, orderId=oid, rating=rating, reviewText=text))


def run():
    global BASE
    isolated = pathlib.Path(tempfile.mkdtemp(prefix='reviews-check-', dir=ROOT / 'artifacts'))
    data_dir = isolated / 'App_Data'
    data_dir.mkdir()
    for name in ('products.json', 'orders.json', 'reviews.json', 'customers.json'):
        source = ROOT / 'App_Data' / name
        if source.exists():
            shutil.copy2(source, data_dir / name)
    (isolated / 'wwwroot').mkdir()
    products = json.loads((data_dir / 'products.json').read_text(encoding='utf-8-sig'))
    for product in products:
        product['Stock'] = max(product['Stock'], 20)
    (data_dir / 'products.json').write_text(json.dumps(products), encoding='utf-8')
    orders_path = data_dir / 'orders.json'
    old_orders = json.loads(orders_path.read_text(encoding='utf-8-sig'))
    for oid, pid, status in ((100001, 7, 'В пути'), (100002, 8, 'Отменён')):
        old_orders.append(dict(Id=oid, Number='ML-LEGACY-' + str(oid),
                               CreatedAt='2026-10-15T12:00:00', Email='legacy-review@example.test',
                               Status=status, PaymentMethod='sbp', Total=1000,
                               Items=[dict(ProductId=pid, Name='Инструмент', Price=1000, Quantity=1)]))
    orders_path.write_text(json.dumps(old_orders), encoding='utf-8')
    reviews_path = data_dir / 'reviews.json'
    examples = json.loads(reviews_path.read_text(encoding='utf-8-sig')) if reviews_path.exists() else []
    sentinel_id = max((r['Id'] for r in examples), default=0) + 100
    examples.append(dict(Id=sentinel_id, ProductId=150, OrderId=999999,
                         Email='preserve@example.test', Author='Сохранённый покупатель', Rating=4,
                         Text='Этот отзыв покупателя должен сохраниться при обновлении примеров.',
                         CreatedAt='2026-10-15T12:00:00', IsSample=False, IsVerifiedPurchase=True))
    reviews_path.write_text(json.dumps(examples), encoding='utf-8')
    original_customer_reviews = [r for r in examples if not r.get('IsSample')]
    with socket.socket() as listener:
        listener.bind(('127.0.0.1', 0))
        BASE = 'http://127.0.0.1:' + str(listener.getsockname()[1])
    log = (isolated / 'server.log').open('w', encoding='utf-8')
    server = None

    def start():
        process = subprocess.Popen(
            ['dotnet', str(DLL), '--contentRoot', str(isolated), '--urls', BASE], cwd=ROOT,
            env={**os.environ, 'ASPNETCORE_ENVIRONMENT': 'Development'}, stdout=log, stderr=log,
            creationflags=subprocess.CREATE_NO_WINDOW)
        for _ in range(60):
            if process.poll() is not None:
                raise RuntimeError('Test server failed; see ' + str(isolated / 'server.log'))
            try:
                Client().get('/Catalog')
                return process
            except (OSError, urllib.error.URLError):
                time.sleep(.15)
        process.terminate()
        process.wait(timeout=10)
        raise RuntimeError('Test server did not respond')

    def saved_reviews():
        return json.loads(reviews_path.read_text(encoding='utf-8-sig'))

    try:
        server = start()
        seeded = saved_reviews()
        counts = collections.Counter(r['ProductId'] for r in seeded if r['IsSample'])
        check('150 products have varied initial counts from 2 to 5',
              len(counts) == 150 and set(counts.values()) == {2, 3, 4, 5})
        check('initial reviews have individual authors without verified purchase badges',
              all('Редакция' not in r['Author'] and r['Author'].strip() and not r['IsVerifiedPurchase']
                  for r in seeded if r['IsSample']))
        _, review_page = Client().get('/Catalog/Details/1')
        check('review page contains only customer review language',
              'Редакция' not in decoded(review_page) and 'Обзор редакции' not in review_page and 'Пример отзыва' not in review_page and 'обзоры' not in decoded(review_page))
        check('editorial migration preserves every customer review',
              all(review in seeded for review in original_customer_reviews))
        legacy = Client()
        legacy.post('/Account/Register', dict(email='legacy-review@example.test',
                    password='ReviewCheck!2026', confirmation='ReviewCheck!2026'), '/Account/Register')
        _, page = legacy.get('/Catalog/Details/7')
        check('existing purchase still recognized by account email while in transit', form(page))
        _, page = legacy.get('/Catalog/Details/8')
        check('cancelled purchase does not unlock review form', not form(page))
        guest = Client()
        oid, _ = checkout(guest, [1])
        _, page = guest.get('/Catalog/Details/1')
        check('unpaid order does not unlock reviews', not form(page))
        _, page = review(guest, 1, oid)
        check('unpaid review rejected on server', 'только после покупки' in decoded(page))
        _, success = guest.post('/Checkout/ConfirmPayment', dict(id=oid))
        check('paid guest receives review link', '/Catalog/Details/1#review-form' in success)
        _, page = guest.get('/Catalog/Details/1')
        check('paid guest can write without registration', form(page))
        _, page = review(guest, 2, oid)
        check('different product cannot be reviewed using same order', 'только после покупки' in decoded(page))
        _, page = review(guest, 1, oid, rating=6)
        check('invalid rating rejected', 'от 1 до 5' in decoded(page))
        _, page = review(guest, 1, oid, text='Коротко')
        check('short review rejected', 'от 10 до 1200' in decoded(page))
        text = 'Удобно играть дома. <script>alert(1)</script> Покупкой доволен.'
        _, page = review(guest, 1, oid, text=text)
        check('review saved and form replaced by thank-you message',
              not form(page) and 'Вы уже оставили отзыв' in decoded(page) and text in decoded(page))
        check('review text safely escaped', '<script>alert(1)</script>' not in page)
        before = len(saved_reviews())
        _, page = review(guest, 1, oid)
        check('duplicate review rejected', len(saved_reviews()) == before and 'уже оставлен' in decoded(page))
        _, page = guest.get('/Checkout/Success/' + str(oid))
        check('success page also removes completed review link', 'Оставить отзыв о' not in decoded(page))
        stranger = Client()
        _, page = review(stranger, 1, oid)
        check('another browser cannot review an order by guessing its ID', 'только после покупки' in decoded(page))
        _, page = stranger.get('/Checkout/Receipt/' + str(oid))
        check('receipt not exposed to another browser', 'Вход или регистрация' in decoded(page))
        stranger.opener.addheaders = [('Cookie', 'MelodyStore.Purchases=forged-value')]
        _, page = stranger.get('/Catalog/Details/1')
        check('forged purchase cookie rejected', not form(page))

        account = Client()
        email = 'review-account@example.test'
        receipt_email = 'different-receipt@example.test'
        password = 'ReviewCheck!2026'
        account.post('/Account/Register', dict(email=email, password=password, confirmation=password), '/Account/Register')
        account_oid, _ = checkout(account, [2], receipt_email)
        account.post('/Checkout/ConfirmPayment', dict(id=account_oid))
        other_browser = Client()
        other_browser.post('/Account/Login', dict(email=email, password=password), '/Account/Login')
        _, page = other_browser.get('/Catalog/Details/2')
        check('account owns purchase despite different receipt email and no purchase cookie', form(page))
        _, page = other_browser.get('/Account/Profile')
        check('profile shows review link for account purchase', '/Catalog/Details/2#review-form' in page)
        impostor = Client()
        impostor.post('/Account/Register', dict(email=receipt_email, password=password, confirmation=password), '/Account/Register')
        _, page = impostor.get('/Catalog/Details/2')
        check('receipt email alone cannot claim another account purchase', not form(page))
        review(other_browser, 2, account_oid)
        _, page = other_browser.get('/Account/Profile')
        check('profile changes link to reviewed status', 'Отзыв оставлен:' in decoded(page) and '/Catalog/Details/2#review-form' not in page)

        cash_guest = Client()
        _, cash_page = checkout(cash_guest, [4], cash=True)
        check('pay-on-delivery purchase has functioning review link', '/Catalog/Details/4#review-form' in cash_page)
        multi = Client()
        multi_oid, _ = checkout(multi, [5, 6])
        multi.post('/Checkout/ConfirmPayment', dict(id=multi_oid))
        review(multi, 5, multi_oid)
        _, page = multi.get('/Checkout/Success/' + str(multi_oid))
        check('each item in a multi-item order has independent review status',
              '/Catalog/Details/6#review-form' in page and '/Catalog/Details/5#review-form' not in page)
        server.terminate()
        server.wait(timeout=10)
        server = start()
        _, page = cash_guest.get('/Catalog/Details/4')
        check('guest purchase proof survives application restart', form(page))
        _, page = other_browser.get('/Catalog/Details/2')
        check('published review survives restart without reoffering form', not form(page) and 'Вы уже оставили отзыв' in decoded(page))
        after = saved_reviews()
        check('editorial review counts stay stable after restart', counts == collections.Counter(r['ProductId'] for r in after if r['IsSample']))
        check('customer reviews still preserved after restart', all(review in after for review in original_customer_reviews))
        catalog = json.loads((data_dir / 'products.json').read_text(encoding='utf-8-sig'))
        totals = collections.Counter(r['ProductId'] for r in after)
        check('catalog counters equal actual reviews', all(p['Reviews'] == totals[p['Id']] for p in catalog))
        print('Initial review count distribution: ' + str(dict(collections.Counter(counts.values()))), flush=True)
    finally:
        if server is not None and server.poll() is None:
            server.terminate()
            server.wait(timeout=10)
        log.close()
        print('Isolated test data: ' + str(isolated), flush=True)


if __name__ == '__main__':
    run()
