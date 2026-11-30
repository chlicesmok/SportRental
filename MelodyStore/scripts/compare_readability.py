"""Compare page output and persisted data before/after a behavior-preserving refactor."""
import hashlib, json, os, pathlib, shutil, subprocess, tempfile, time
from html.parser import HTMLParser
import verify_upgrade as h

ROOT = h.ROOT
BEFORE = ROOT/'artifacts/readability-before/MelodyStore.dll'
AFTER = ROOT/'artifacts/readability-after/MelodyStore.dll'
isolated = pathlib.Path(tempfile.mkdtemp(prefix='readability-compare-', dir=ROOT/'artifacts'))
shutil.copytree(ROOT/'App_Data', isolated/'App_Data', ignore=shutil.ignore_patterns('Keys', 'Mailbox', 'admins.json', 'admin-user.json'))
log = (isolated/'server.log').open('w', encoding='utf-8')
server = None

class Page(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.parts = []
    def handle_starttag(self, tag, attrs):
        values = dict(attrs)
        if values.get('name') == '__RequestVerificationToken': values['value'] = '<token>'
        # Static file version hashes deliberately change when source formatting changes.
        for name in ('src', 'href'):
            if values.get(name, '').startswith(('/css/', '/js/')):
                values[name] = values[name].split('?v=')[0]
        self.parts.append(('start', tag, sorted(values.items())))
    def handle_endtag(self, tag): self.parts.append(('end', tag))
    def handle_data(self, text):
        text = ' '.join(text.split())
        if text: self.parts.append(('text', text))

def canonical(html):
    parser = Page()
    parser.feed(html)
    return parser.parts

def start(dll):
    global server
    server = subprocess.Popen(['dotnet', str(dll), '--contentRoot', str(isolated), '--webroot', str(ROOT/'wwwroot'), '--urls', h.BASE],
        cwd=ROOT, env={**os.environ, 'ASPNETCORE_ENVIRONMENT':'Development'}, stdout=log, stderr=log,
        creationflags=subprocess.CREATE_NO_WINDOW)
    for _ in range(100):
        if server.poll() is not None: raise RuntimeError('Server exited: '+str(isolated/'server.log'))
        try:
            if h.Client().request('/')[0] == 200: return
        except OSError: pass
        time.sleep(.15)
    raise RuntimeError('Server startup timeout')

def stop():
    if server is not None and server.poll() is None:
        server.terminate(); server.wait(timeout=10)

def data_hashes():
    return {path.name: hashlib.sha256(path.read_bytes()).hexdigest() for path in (isolated/'App_Data').glob('*.json')}

def login(client, email, password):
    return client.post('/Account/Login', {'email':email,'password':password}, '/Account/Login')

def snapshots(oid):
    guest, buyer, admin = h.Client(), h.Client(), h.Client()
    login(buyer, 'readability-check@example.test', 'Readability!2026')
    login(admin, 'admin@melody.local', 'Melody!2026')
    routes = {
        'guest': (guest, ['/', '/Catalog', '/Catalog?sale=true', '/Catalog?brand=Yamaha&sort=price-asc',
                         '/Catalog/Details/1', '/Catalog/Details/33', '/Info/Loyalty', '/Info/Warranty',
                         '/Account/Login', '/Account/Register', '/Account/ForgotPassword', '/Checkout']),
        'buyer': (buyer, ['/Account/Profile', '/Catalog/Favorites', '/Catalog/Details/1', '/Checkout',
                         '/Checkout/Payment/'+str(oid), '/Checkout/Success/'+str(oid), '/Checkout/Receipt/'+str(oid)]),
        'admin': (admin, ['/Catalog', '/Admin', '/Admin?period=today', '/Admin?period=week', '/Admin?period=month',
                         '/Admin/Products', '/Admin/EditProduct/1', '/Admin/Orders'])}
    result = {}
    for role,(client, paths) in routes.items():
        for path in paths:
            status, url, page = client.request(path)
            result[role+' '+path] = (status, url.replace(h.BASE,''), canonical(page))
    return result

try:
    start(BEFORE)
    buyer = h.Client()
    buyer.post('/Account/Register', {'email':'readability-check@example.test','password':'Readability!2026','confirmation':'Readability!2026'}, '/Account/Register')
    fields = dict(LastName='Иванов', FirstName='Иван', MiddleName='Нет', Email='readability-check@example.test',
                  Phone='+7 (999) 123-45-67', City='Москва', Street='Тверская', House='12', Apartment='42',
                  PaymentMethod='sbp', BonusToSpend=100, CartJson=json.dumps([{'id':1,'qty':1}]))
    _, url, _ = buyer.post('/Checkout', fields)
    oid = int(url.rsplit('/',1)[-1])
    buyer.post('/Checkout/ConfirmPayment', {'id':oid})
    buyer.post('/Catalog/AddReview', {'productId':1,'orderId':oid,'rating':4,'reviewText':'Удобная гитара для занятий, звук понравился.'}, '/Catalog')
    before = snapshots(oid)
    original_data = data_hashes()
    stop()
    start(AFTER)
    after = snapshots(oid)
    for route, expected in before.items():
        actual = after[route]
        if expected != actual:
            (isolated/'difference.json').write_text(json.dumps({'route':route,'before':expected,'after':actual},ensure_ascii=False,indent=2),encoding='utf-8')
        h.check('unchanged page '+route, expected == actual)
    h.check('existing JSON data unchanged on startup and reads', original_data == data_hashes())
finally:
    stop()
    log.close()
    (ROOT/'artifacts/readability-comparison.json').write_text(json.dumps(h.RESULTS,ensure_ascii=False,indent=2),encoding='utf-8')
