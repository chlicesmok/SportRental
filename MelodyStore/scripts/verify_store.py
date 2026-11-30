"""Integration checks against an isolated copy; customer/order JSON stays untouched."""
import base64, hashlib, html, http.cookiejar, json, os, pathlib, re, shutil, subprocess, tempfile, time, urllib.request, urllib.parse
from concurrent.futures import ThreadPoolExecutor
from PIL import Image

ROOT=pathlib.Path(__file__).resolve().parents[1]
BASE='http://localhost:5257'
DLL=pathlib.Path(os.environ.get('MELODY_TEST_DLL', ROOT/'bin/Debug/net8.0/MelodyStore.dll'))
results=[]
def check(name,condition):
    results.append({'check':name,'passed':bool(condition)})
    print(('PASS ' if condition else 'FAIL ')+name,flush=True)
    if not condition:raise AssertionError(name)

class Client:
    def __init__(self):self.opener=urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
    def get(self,path):
        with self.opener.open(BASE+path,timeout=15) as r:return r.url,html.unescape(r.read().decode('utf-8'))
    def post(self,path,fields):
        _,page=self.get(path)
        token=re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"',page)[1]
        fields={'__RequestVerificationToken':token,**fields}
        with self.opener.open(BASE+path,urllib.parse.urlencode(fields).encode(),timeout=15) as r:return r.url,html.unescape(r.read().decode('utf-8'))

def run():
    root=pathlib.Path(tempfile.mkdtemp(prefix='store-check-',dir=ROOT/'artifacts'))
    shutil.copytree(ROOT/'App_Data',root/'App_Data',ignore=shutil.ignore_patterns('Mailbox','Keys','photo-search-results.json'))
    shutil.copytree(ROOT/'wwwroot',root/'wwwroot')
    env={**os.environ,'ASPNETCORE_ENVIRONMENT':'Development'}
    log=open(root/'server.log','w',encoding='utf-8')
    server=subprocess.Popen(['dotnet',str(DLL),'--contentRoot',str(root),'--webroot',str(root/'wwwroot'),'--urls',BASE],cwd=ROOT,env=env,stdout=log,stderr=log,creationflags=subprocess.CREATE_NO_WINDOW)
    try:
        for attempt in range(40):
            try:Client().get('/Catalog');break
            except Exception:time.sleep(.25)
        c=Client(); _,catalog=c.get('/Catalog')
        products=json.loads((root/'App_Data/products.json').read_text(encoding='utf-8-sig'))
        check('150 real catalog models',len(products)==150)
        check('150 local images',all(p['ImageUrl'].startswith('/images/products/model-') for p in products))
        hashes=[]
        for p in products:
            file=root/'wwwroot'/p['ImageUrl'].lstrip('/')
            with Image.open(file) as img:img.verify()
            hashes.append(hashlib.sha256(file.read_bytes()).hexdigest())
        check('150 distinct valid photo files',len(set(hashes))==150)
        def image_status(p):
            with urllib.request.urlopen(BASE+p['ImageUrl'],timeout=15) as r:return r.status==200
        with ThreadPoolExecutor(max_workers=6) as pool:check('all 150 image routes respond',all(pool.map(image_status,products)))
        check('brand sidebar removed','filter-brand' not in catalog)
        _,filtered=c.get('/Catalog?category='+urllib.parse.quote('Наушники'))
        check('category filter gives 15 items',filtered.count('class="product-card"')==15)
        _,register=c.get('/Account/Register')
        check('registration has no name field','name="name"' not in register)
        email='qa-check@example.test'; password='StoreCheck!2026'
        _,bad=c.post('/Account/Register',{'email':email,'password':'short','confirmation':'short'})
        check('short password rejected','8 символов' in bad)
        _,bad=c.post('/Account/Register',{'email':email,'password':password,'confirmation':'different'})
        check('password confirmation checked','Пароли не совпадают' in bad)
        url,profile=c.post('/Account/Register',{'email':email,'password':password,'confirmation':password})
        check('email-only registration succeeds',url.endswith('/Account/Profile') and email in profile)
        users=json.loads((root/'App_Data/customers.json').read_text(encoding='utf-8-sig'))
        check('neutral customer display name',next(u for u in users if u['Email']==email)['Name']=='Покупатель')
        checkout={'LastName':'Проверочный','FirstName':'Покупатель','MiddleName':'Иванович','Email':email,'Phone':'+7 (999) 123-45-67','City':'Москва','Street':'Проверочная','House':'12, корпус 1','Apartment':'42','Comment':'Позвонить перед доставкой','PaymentMethod':'sbp','CartJson':json.dumps([{'id':1,'qty':1}])}
        _,invalid=c.post('/Checkout',dict(checkout,Phone='123'))
        check('server rejects invalid phone','Введите телефон в формате' in invalid)
        _,invalid=c.post('/Checkout',dict(checkout,House=''))
        check('server requires house','Укажите дом' in invalid)
        url,payment=c.post('/Checkout',checkout)
        check('valid delivery order reaches payment','/Checkout/Payment/' in url)
        oid=int(url.rsplit('/',1)[1])
        with c.opener.open(BASE+'/Checkout/ConfirmPayment',urllib.parse.urlencode({'id':oid,'__RequestVerificationToken':re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"',payment)[1]}).encode()) as r:success=html.unescape(r.read().decode())
        saved=json.loads((root/'App_Data/orders.json').read_text(encoding='utf-8-sig'))[-1]
        check('payment confirmed',saved['Status']=='Оплачен')
        check('full recipient/address/comment persisted',all(saved[k]==checkout[k] for k in ['LastName','FirstName','MiddleName','Phone','Email','City','Street','House','Apartment','Comment','PaymentMethod']))
        _,receipt=c.get('/Checkout/Receipt/'+str(oid))
        check('receipt shows email and items',email in receipt and 'Player II Stratocaster' in receipt)
        for login,pw in [('admin@melody.local','Melody!2026'),('anya@melody.local','Anya!2026')]:
            admin=Client();url,page=admin.post('/Account/Login',{'email':login,'password':pw})
            check('admin login '+login,'/Admin' in url and 'Администратор' in page)
            check('personal admin names hidden '+login,'Добрый день, Александр' not in page and '<strong>Аня</strong>' not in page)
            _,daily=admin.get('/Admin?period=month');check('30 daily chart bars',daily.count('title="')>=30)
            _,orders=admin.get('/Admin/Orders')
            check('admin sees every delivery field '+login,all(s in orders for s in [checkout['LastName'],checkout['Phone'],checkout['Street'],checkout['House'],checkout['Apartment'],checkout['Comment'],'Система быстрых платежей']))
        reset=Client();url,page=reset.post('/Account/ForgotPassword',{'emailAddress':email})
        check('password recovery sends code','/Account/VerifyCode' in url)
        message=sorted((root/'App_Data/Mailbox').glob('*.txt'))[-1].read_text(encoding='utf-8-sig')
        code=re.search(r'Код: (\d{6})',message)[1]
        _,bad=reset.post('/Account/VerifyCode',{'code':'000000'});check('wrong reset code rejected','Код неверен' in bad)
        url,_=reset.post('/Account/VerifyCode',{'code':code});check('correct reset code accepted','/Account/ResetPassword' in url)
        url,_=reset.post('/Account/ResetPassword',{'password':'ChangedStore!2026','confirmation':'ChangedStore!2026'})
        url,_=reset.post('/Account/Login',{'email':email,'password':'ChangedStore!2026'});check('recovered password works','/Account/Profile' in url)
        _,page=admin.get('/Admin/Products');token=re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"',page)[1]
        boundary='----MelodyCheckBoundary'
        fields={'__RequestVerificationToken':token,'Name':'Проверка загрузки','Brand':'Проверка','Category':'Электрогитары','Price':'10000','Stock':'1'}
        chunks=[]
        for key,value in fields.items():chunks.append(f'--{boundary}\r\nContent-Disposition: form-data; name="{key}"\r\n\r\n{value}\r\n'.encode())
        chunks.append(f'--{boundary}\r\nContent-Disposition: form-data; name="photo"; filename="test.jpg"\r\nContent-Type: image/jpeg\r\n\r\n'.encode()+(root/'wwwroot/images/products/model-001.jpg').read_bytes()+b'\r\n')
        chunks.append(f'--{boundary}--\r\n'.encode())
        request=urllib.request.Request(BASE+'/Admin/AddProduct',data=b''.join(chunks),headers={'Content-Type':'multipart/form-data; boundary='+boundary})
        with admin.opener.open(request) as r:r.read()
        added=json.loads((root/'App_Data/products.json').read_text(encoding='utf-8-sig'))[0]
        check('admin photo upload preserves asset',added['ImageUrl'].startswith('/images/products/upload-'))
        with urllib.request.urlopen(BASE+added['ImageUrl']) as r:check('newly uploaded photo serves without rebuild',r.status==200)
        _,page=admin.get('/Admin/Products');token=re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"',page)[1]
        with admin.opener.open(BASE+'/Admin/DeleteProduct',urllib.parse.urlencode({'id':added['Id'],'__RequestVerificationToken':token}).encode()) as r:r.read()
        check('admin deletes product',len(json.loads((root/'App_Data/products.json').read_text(encoding='utf-8-sig')))==150)
        check('all checks passed',True)
    finally:
        server.terminate();server.wait(timeout=15);log.close()
        (ROOT/'artifacts/verification.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),encoding='utf-8')
        print('Isolated data: '+str(root),flush=True)

if __name__=='__main__':run()
