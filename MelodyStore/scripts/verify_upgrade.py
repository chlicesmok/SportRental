"""Integration audit of discounts, validation, bonuses and order transitions on copied data."""
import html, http.cookiejar, json, os, pathlib, re, shutil, socket, subprocess, sys, tempfile, time
import urllib.error, urllib.parse, urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[1]
DLL = pathlib.Path(os.environ.get('MELODY_TEST_DLL', ROOT / 'bin/Debug/net8.0/MelodyStore.dll'))
RESULTS = []
with socket.socket() as sock:
    sock.bind(('127.0.0.1', 0))
    BASE = 'http://127.0.0.1:' + str(sock.getsockname()[1])

def check(name, passed):
    RESULTS.append({'check': name, 'passed': bool(passed)})
    print(('PASS ' if passed else 'FAIL ') + name, flush=True)
    if not passed: raise AssertionError(name)

class Client:
    def __init__(self):
        self.opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
    def request(self, path, fields=None):
        data = None if fields is None else urllib.parse.urlencode(fields).encode()
        try:
            response = self.opener.open(BASE + path, data, timeout=15)
        except urllib.error.HTTPError as error: response = error
        with response:
            return response.status, response.url, html.unescape(response.read().decode())
    def post(self, path, fields, token_path='/Checkout'):
        _,_,page = self.request(token_path)
        token = re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', page)[1]
        return self.request(path, {'__RequestVerificationToken':token, **fields})

def run():
    isolated = pathlib.Path(tempfile.mkdtemp(prefix='upgrade-check-', dir=ROOT/'artifacts'))
    shutil.copytree(ROOT/'App_Data', isolated/'App_Data', ignore=shutil.ignore_patterns('Keys','Mailbox'))
    log = (isolated/'server.log').open('w', encoding='utf-8')
    server = None
    keep = '--keep-running' in sys.argv
    def read(name): return json.loads((isolated/'App_Data'/name).read_text(encoding='utf-8-sig'))
    def start():
        process = subprocess.Popen(['dotnet', str(DLL), '--contentRoot', str(isolated), '--webroot', str(ROOT/'wwwroot'), '--urls', BASE], cwd=ROOT,
            env={**os.environ, 'ASPNETCORE_ENVIRONMENT':'Development'}, stdout=log, stderr=log, creationflags=subprocess.CREATE_NO_WINDOW)
        for _ in range(80):
            if process.poll() is not None: raise RuntimeError('Server exited; see '+str(isolated/'server.log'))
            try:
                if Client().request('/')[0] == 200: return process
            except OSError: pass
            time.sleep(.15)
        raise RuntimeError('Server did not start')
    try:
        server = start()
        visitor = Client()
        products = read('products.json')
        product = next(x for x in products if x['Id'] == 1)
        sale_ids = {p['Id'] for p in products if (p.get('OldPrice') or 0) > p['Price']}
        _,_,page = visitor.request('/Catalog?sale=true')
        shown = {int(x) for x in re.findall(r'<article class="product-card"[^>]*data-product-id="(\d+)"',page)}
        check('discount selection includes exactly discounted products', shown == sale_ids and len(shown) > 0)
        _,_,page = visitor.request('/Catalog?sale=true&sort=price-asc&category='+urllib.parse.quote('Наушники'))
        check('discount survives sorting and category filtering', 'name="sale" value="true"' in page and all(int(x) in sale_ids for x in re.findall(r'<article class="product-card"[^>]*data-product-id="(\d+)"',page)))
        check('all 150 models have readable model-specific specification rows', len(products)==150 and all(len(p['Features'])>=5 and p['Name'] in '|'.join(p['Features']) for p in products))
        check('all model descriptions are distinct',len({p['Description'] for p in products})==150)
        for pid in (1,33,59,106):
            status,_,page = visitor.request('/Catalog/Details/'+str(pid))
            check('product page '+str(pid)+' renders full photo and specifications',status==200 and 'product-photo-fitted' in page and 'Характеристики' in page and 'viewBox=' in page)
        _,url,_ = visitor.request('/Catalog/Favorites')
        check('favorites requires account login','/Account/Login' in url)
        for path in ('/fonts/Manrope.ttf','/fonts/Unbounded.ttf'):
            with visitor.opener.open(BASE+path) as response: check('local font available '+path,response.status==200 and len(response.read())>10000)

        buyer = Client()
        address = 'upgrade-'+str(int(time.time()))+'@example.test'
        _,url,_ = buyer.post('/Account/Register',{'email':address,'password':'UpgradeCheck!2026','confirmation':'UpgradeCheck!2026'}, '/Account/Register')
        check('registered buyer receives usable profile',url.endswith('/Account/Profile'))
        _,_,page = buyer.request('/Catalog/Favorites')
        check('favorites has separate page with empty-state and product IDs','data-favorites-page' in page and 'data-favorites-empty' in page and 'data-product-id="1"' in page)
        data = dict(LastName='Иванов',FirstName='Иван',MiddleName='Нет',Phone='+7 (999) 123-45-67',Email=address,City='Москва',Street='Тверская',House='12, корпус 1',Apartment='42',PaymentMethod='sbp',CartJson=json.dumps([{'id':1,'qty':1}]))
        initial_orders = len(read('orders.json'))
        for field,value in [('LastName','Иванов123'),('FirstName','12'),('MiddleName','Иванович3'),('House','12/4'),('Apartment','42<script>'),('Email','hello@world'),('Email','hello@a..ru')]:
            status,url,_ = buyer.post('/Checkout',{**data,field:value})
            check('server rejects invalid '+field+' '+value, status==200 and '/Checkout/Payment/' not in url and len(read('orders.json'))==initial_orders)
        for email in ('hello@world','hello@a..ru'):
            _,url,_ = visitor.post('/Account/Register',dict(email=email,password='UpgradeCheck!2026',confirmation='UpgradeCheck!2026'),'/Account/Register')
            check('registration rejects incomplete email '+email,not url.endswith('/Account/Profile'))
        for bonus in (-1,501):
            _,url,_ = buyer.post('/Checkout',{**data,'BonusToSpend':bonus})
            check('server rejects invalid bonus spending '+str(bonus),'/Checkout/Payment/' not in url and len(read('orders.json'))==initial_orders)
        _,url,_ = visitor.post('/Checkout',{**data,'BonusToSpend':1})
        check('guest cannot spend account points','/Checkout/Payment/' not in url)
        _,url,_ = buyer.post('/Checkout',{**data,'CartJson':json.dumps([{'id':1,'qty':product['Stock']},{'id':1,'qty':product['Stock']}])})
        check('duplicate cart rows cannot bypass stock check','/Checkout/Payment/' not in url)

        def user(): return next(u for u in read('customers.json') if u['Email']==address)
        _,url,_ = buyer.post('/Checkout',{**data,'BonusToSpend':400})
        check('bonus order reaches payment','/Checkout/Payment/' in url)
        oid=int(url.rsplit('/',1)[-1])
        order=lambda: next(o for o in read('orders.json') if o['Id']==oid)
        check('bonus deducted once and total recalculated on server',user()['LoyaltyPoints']==100 and order()['Total']==product['Price']-400 and order()['BonusSpent']==400)
        expected=100+int((product['Price']-400)*.05)
        buyer.post('/Checkout/ConfirmPayment',{'id':oid})
        check('payment credits five percent',user()['LoyaltyPoints']==expected and order()['LoyaltyProcessed'])
        buyer.post('/Checkout/ConfirmPayment',{'id':oid})
        check('repeat payment does not duplicate points',user()['LoyaltyPoints']==expected)
        _,_,page=buyer.request('/Checkout/Receipt/'+str(oid))
        check('receipt includes spent and earned points','Скидка баллами Melody Club' in page and 'начислено' in page)

        admin=Client()
        _,url,_=admin.post('/Account/Login',{'email':'admin@melody.local','password':'Melody!2026'},'/Account/Login')
        check('admin can authenticate','/Admin' in url)
        def change(status): return admin.post('/Admin/ChangeOrderStatus',{'id':oid,'status':status},'/Admin/Orders')
        visitor.post('/Admin/ChangeOrderStatus',{'id':oid,'status':'Отменён'})
        check('customer cannot mutate order status',order()['Status']=='Оплачен')
        change('Несуществующий статус')
        check('invalid order status is rejected',order()['Status']=='Оплачен')
        change('Подтверждён')
        check('backward order transition rejected',order()['Status']=='Оплачен')
        for step in ('Собирается','Передан в доставку','В пути','Передан курьеру'):
            change(step)
            check('admin sets status '+step,order()['Status']==step)
        _,_,page=buyer.request('/Account/Profile')
        check('buyer sees live status and history','Передан курьеру' in page and 'profile-order-steps' in page)
        change('Отменён')
        stock=lambda: next(p['Stock'] for p in read('products.json') if p['Id']==1)
        check('cancellation restores inventory and net point balance',order()['Status']=='Отменён' and stock()==product['Stock'] and user()['LoyaltyPoints']==500)
        entries=len(user()['LoyaltyHistory'])
        change('Отменён')
        check('repeat cancellation does not duplicate refunds',user()['LoyaltyPoints']==500 and stock()==product['Stock'] and len(user()['LoyaltyHistory'])==entries)
        status,_,_=buyer.post('/Checkout/ConfirmPayment',{'id':oid})
        check('cancelled order cannot be paid',status==400 and order()['Status']=='Отменён')
        _,_,page=buyer.request('/Catalog/Details/1')
        check('cancelled purchase cannot publish review','<form class="review-form"' not in page)

        _,url,_=buyer.post('/Checkout',{**data,'BonusToSpend':100,'PaymentMethod':'cash'})
        oid=int(url.rsplit('/',1)[-1])
        check('cash order reserves points without immediate earning',user()['LoyaltyPoints']==400 and not order()['LoyaltyProcessed'])
        for step in ('Собирается','Передан в доставку','В пути','Передан курьеру','Доставлен'): change(step)
        expected_cash=400+int((product['Price']-100)*.05)
        check('delivered cash order earns points once',order()['IsPaid'] and user()['LoyaltyPoints']==expected_cash)
        server.terminate(); server.wait(timeout=10)
        server=start()
        check('loyalty balance and status survive restart',user()['LoyaltyPoints']==expected_cash and order()['Status']=='Доставлен')
        buyer.post('/Checkout/ConfirmPayment',{'id':oid})
        check('repeated action after restart preserves final status and balance',order()['Status']=='Доставлен' and user()['LoyaltyPoints']==expected_cash)
        if keep:
            preview={'url':BASE,'pid':server.pid,'data':str(isolated)}
            (ROOT/'artifacts/upgrade-preview.json').write_text(json.dumps(preview,indent=2),encoding='utf-8')
            print('PREVIEW '+json.dumps(preview),flush=True)
    finally:
        (ROOT/'artifacts/upgrade-verification.json').write_text(json.dumps(RESULTS,ensure_ascii=False,indent=2),encoding='utf-8')
        if server is not None and server.poll() is None and not (keep and all(x['passed'] for x in RESULTS)):
            server.terminate(); server.wait(timeout=10)
        log.close()

if __name__=='__main__': run()
