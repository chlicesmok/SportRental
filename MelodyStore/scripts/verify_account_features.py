"""Check account isolation and review moderation against disposable copied data."""
import json, os, pathlib, re, shutil, subprocess, tempfile, time
import verify_upgrade as h

ROOT = h.ROOT
DLL = pathlib.Path(os.environ.get('MELODY_TEST_DLL', ROOT/'artifacts/account-features-build/MelodyStore.dll'))
data = pathlib.Path(tempfile.mkdtemp(prefix='account-features-', dir=ROOT/'artifacts'))
shutil.copytree(ROOT/'App_Data', data/'App_Data', ignore=shutil.ignore_patterns('Keys', 'Mailbox', 'admins.json', 'admin-user.json'))
log = (data/'server.log').open('w', encoding='utf-8')
server = None

def start():
    global server
    server = subprocess.Popen(['dotnet', str(DLL), '--contentRoot', str(data), '--webroot', str(ROOT/'wwwroot'), '--urls', h.BASE],
        cwd=ROOT, env={**os.environ, 'ASPNETCORE_ENVIRONMENT':'Development'}, stdout=log, stderr=log,
        creationflags=subprocess.CREATE_NO_WINDOW)
    for _ in range(100):
        if server.poll() is not None: raise RuntimeError('Server exited: '+str(data/'server.log'))
        try:
            if h.Client().request('/')[0] == 200: return
        except OSError: pass
        time.sleep(.15)
    raise RuntimeError('Server startup timeout')

def read(name): return json.loads((data/'App_Data'/name).read_text(encoding='utf-8-sig'))
def favorites(client): return json.loads(client.request('/Catalog/FavoritesData')[2])
def toggle(client, pid): return client.post('/Catalog/ToggleFavorite', {'productId':pid}, '/Catalog')[2]
def login(client, email, password='AccountCheck!2026'):
    return client.post('/Account/Login', {'email':email, 'password':password}, '/Account/Login')

try:
    start()
    guest, a, b, admin = (h.Client() for _ in range(4))
    _,_,page = guest.request('/Catalog')
    h.check('delivery navigation removed', 'asp-action="Delivery"' not in page and 'href="/Info/Delivery"' not in page)
    count = len(read('orders.json'))
    for path in ('/Checkout', '/Checkout/Payment/1', '/Checkout/Success/1', '/Checkout/Receipt/1', '/Catalog/Favorites'):
        h.check('guest redirected to login '+path, '/Account/Login' in guest.request(path)[1])
    h.check('guest cannot submit order directly', '/Account/Login' in guest.post('/Checkout', {}, '/Catalog')[1] and len(read('orders.json')) == count)
    h.check('guest favorites empty', favorites(guest) == {'account':'', 'ids':[]})
    for client,email in ((a,'account-a@example.test'), (b,'account-b@example.test')):
        _,url,_ = client.post('/Account/Register', {'email':email,'password':'AccountCheck!2026','confirmation':'AccountCheck!2026'}, '/Account/Register')
        h.check('register '+email, url.endswith('/Account/Profile'))
    h.check('favorite mutation requires csrf', a.request('/Catalog/ToggleFavorite', {'productId':1})[0] == 400)
    toggle(a, 1)
    h.check('favorite saved for A', favorites(a)['ids'] == [1])
    h.check('B does not inherit A favorites', favorites(b)['ids'] == [])
    toggle(b, 33)
    h.check('accounts have independent selections', favorites(a)['ids'] == [1] and favorites(b)['ids'] == [33])
    a.post('/Account/Logout', {}, '/Catalog')
    h.check('logout hides favorite selection', favorites(a)['ids'] == [] and favorites(a)['account'] == '')
    login(a, 'account-a@example.test')
    h.check('favorites restored after login', favorites(a)['ids'] == [1])
    fields = dict(LastName='Иванов',FirstName='Иван',MiddleName='Нет',Phone='+7 (999) 123-45-67',Email='account-a@example.test',City='Москва',Street='Тверская',House='12',Apartment='42',PaymentMethod='cash',CartJson=json.dumps([{'id':1,'qty':1}]))
    _,url,_ = a.post('/Checkout', fields)
    oid = int(url.rsplit('/',1)[-1])
    h.check('authenticated checkout works', '/Checkout/Success/' in url)
    _,_,page = a.request('/Catalog/Details/1')
    h.check('profile text removed from menu', '>Профиль</a>' not in page)
    h.check('management hidden from customer', '>Управление</a>' not in page)
    a.post('/Catalog/AddReview', {'productId':1,'orderId':oid,'rating':5,'reviewText':'Удобный инструмент для занятий, покупкой доволен.'}, '/Catalog')
    owned = next(r for r in read('reviews.json') if r['OrderId']==oid and not r.get('IsDeleted'))
    def owner_review(): return next(r for r in read('reviews.json') if r['Id']==owned['Id'])
    edit = {'productId':1,'reviewId':owned['Id'],'rating':4,'reviewText':'После месяца занятий всё нравится, немного настроил высоту струн.'}
    _,_,page = a.request('/Catalog/Details/1')
    h.check('author sees edit and delete controls', 'action="/Catalog/EditReview"' in page and 'action="/Catalog/DeleteOwnReview"' in page)
    _,_,page = b.request('/Catalog/Details/1')
    h.check('other buyer does not see author controls', 'action="/Catalog/EditReview"' not in page and 'action="/Catalog/DeleteOwnReview"' not in page)
    h.check('author edit requires csrf', a.request('/Catalog/EditReview', edit)[0] == 400)
    h.check('author delete requires csrf', a.request('/Catalog/DeleteOwnReview', edit)[0] == 400)
    b.post('/Catalog/EditReview', edit, '/Catalog')
    h.check('another account cannot edit author review', owner_review()['Rating']==5)
    b.post('/Catalog/DeleteOwnReview', edit, '/Catalog')
    h.check('another account cannot delete author review', not owner_review()['IsDeleted'])
    a.post('/Catalog/EditReview', {**edit,'rating':6}, '/Catalog')
    a.post('/Catalog/EditReview', {**edit,'reviewText':'Коротко'}, '/Catalog')
    h.check('author edit validates rating and text', owner_review()['Rating']==5 and owner_review()['Text']==owned['Text'])
    a.post('/Catalog/EditReview', {**edit,'productId':2}, '/Catalog')
    h.check('wrong product id cannot redirect review mutation', owner_review()['Rating']==5)
    a.post('/Catalog/EditReview', edit, '/Catalog')
    h.check('author updates text and rating', owner_review()['Text']==edit['reviewText'] and owner_review()['Rating']==4 and owner_review()['UpdatedAt'])
    active = [r for r in read('reviews.json') if r['ProductId']==1 and not r.get('IsDeleted')]
    h.check('edited rating reflected in catalog', next(p for p in read('products.json') if p['Id']==1)['Rating']==round(sum(r['Rating'] for r in active)/len(active),1))
    a.post('/Catalog/DeleteOwnReview', edit, '/Catalog')
    h.check('author can delete own review', owner_review()['IsDeleted'] and owner_review()['DeletedByAuthor'])
    a.post('/Catalog/EditReview', edit, '/Catalog')
    h.check('deleted review cannot be edited back into catalog', owner_review()['IsDeleted'])
    a.post('/Catalog/AddReview', {'productId':1,'orderId':oid,'rating':4,'reviewText':edit['reviewText']}, '/Catalog')
    h.check('author can publish again after own deletion', len([r for r in read('reviews.json') if r['OrderId']==oid and not r.get('IsDeleted')])==1)
    a.post('/Account/Logout', {}, '/Catalog')
    login(a, 'account-b@example.test')
    h.check('switching accounts cannot reuse purchase cookie', '/Account/Login' in a.request('/Checkout/Receipt/'+str(oid))[1])
    login(admin, 'admin@melody.local', 'Melody!2026')
    _,_,page = admin.request('/Catalog')
    h.check('administrator has management menu link', '>Управление</a>' in page and 'href="/Admin"' in page)
    rows = [r for r in read('reviews.json') if r['ProductId']==1 and not r.get('IsDeleted')]
    rid = rows[0]['Id']
    _,_,page = admin.request('/Catalog/Details/1')
    h.check('admin sees delete control on product page', 'action="/Admin/DeleteReview"' in page)
    _,_,page = b.request('/Catalog/Details/1')
    h.check('customer does not see delete control', 'action="/Admin/DeleteReview"' not in page)
    b.post('/Admin/DeleteReview', {'reviewId':rid,'productId':1}, '/Catalog')
    h.check('customer cannot delete review by direct post', not next(r for r in read('reviews.json') if r['Id']==rid).get('IsDeleted'))
    h.check('moderation requires csrf', admin.request('/Admin/DeleteReview', {'reviewId':rid,'productId':1})[0] == 400)
    admin.post('/Admin/DeleteReview', {'reviewId':rid,'productId':1}, '/Catalog')
    h.check('admin review deletion persists', next(r for r in read('reviews.json') if r['Id']==rid)['IsDeleted'])
    h.check('review statistics updated', next(p for p in read('products.json') if p['Id']==1)['Reviews'] == len(rows)-1)
    guest.request('/Catalog/Details/1')
    h.check('catalog refresh does not recreate deleted sample', len([r for r in read('reviews.json') if r['ProductId']==1 and not r.get('IsDeleted')]) == len(rows)-1)
    server.terminate(); server.wait(timeout=10)
    start()
    login(a, 'account-a@example.test')
    h.check('favorites survive restart', favorites(a)['ids'] == [1])
    h.check('review stays deleted after restart', next(p for p in read('products.json') if p['Id']==1)['Reviews'] == len(rows)-1)
    h.check('author edit and deletion persist across restart', owner_review()['IsDeleted'] and owner_review()['Rating']==4 and owner_review()['Text']==edit['reviewText'])
finally:
    if server is not None and server.poll() is None:
        server.terminate(); server.wait(timeout=10)
    log.close()
    (ROOT/'artifacts/account-features-verification.json').write_text(json.dumps(h.RESULTS, ensure_ascii=False, indent=2), encoding='utf-8')
