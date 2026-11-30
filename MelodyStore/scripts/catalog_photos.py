"""Fetch exact-model catalog assets and keep their provenance for review."""
import ssl, urllib.request, urllib.parse, re, json, pathlib, html, sys, io, hashlib
from concurrent.futures import ThreadPoolExecutor, as_completed
from PIL import Image, ImageOps, ImageDraw, ImageChops

ROOT = pathlib.Path(__file__).resolve().parents[1]
sys.stdout.reconfigure(encoding='utf-8', errors='replace')
CTX = ssl.create_default_context()
for store in ('ROOT', 'CA'):
    for cert, encoding, trust in ssl.enum_certificates(store):
        if encoding == 'x509_asn':
            try: CTX.load_verify_locations(cadata=ssl.DER_cert_to_PEM_cert(cert))
            except ssl.SSLError: pass

def fetch(url):
    req = urllib.request.Request(url, headers={'User-Agent': 'Mozilla/5.0'})
    with urllib.request.urlopen(req, context=CTX, timeout=35) as r:
        return r.read()

def tokens(value):
    value=value.lower().replace('generation five','5').replace('generation','gen').replace('mark','mk').replace('collection','').replace('inspired by gibson','').replace('standard','standard')
    return re.findall(r'[a-z0-9]+',value)

def search(query):
    page=fetch('https://www.sweetwater.com/store/search?s='+urllib.parse.quote(query)).decode()
    match=re.search(r'<script id="__NEXT_DATA__"[^>]*>(.*?)</script>',page,re.S)
    if not match: return []
    data=json.loads(match[1])['props']['pageProps']['resultsState']['results']
    return data[0].get('hits',[]) if data else []

def collect(product):
    pid=product['Id']; brand=product['Brand']; name=product['Name']
    wanted=set(tokens(brand+' '+name))
    hits=search(brand+' '+name)
    def score(hit):
        title=hit.get('brand','')+' '+hit.get('productName','')
        actual=set(tokens(title))
        overlap=len(wanted & actual)/len(wanted)
        penalty=sum(word in actual and word not in wanted for word in ['modified','left','bundle','pack','bag','case','cover','stand','cable','strap','pickup','pickguard'])*.15
        return overlap-penalty
    hits=sorted(hits,key=score,reverse=True)
    report={'id':pid,'brand':brand,'model':name,'candidates':[{'title':h.get('brand','')+' '+h.get('productName',''),'score':round(score(h),3),'url':'https://www.sweetwater.com'+h.get('url',''),'image':h.get('image',{}).get('pathAbsolute','')} for h in hits[:5]]}
    if hits and score(hits[0]) >= .69:
        hit=hits[0]; url=hit['image']['pathAbsolute']
        raw=fetch(url)
        image=Image.open(io.BytesIO(raw)).convert('RGB')
        image.thumbnail((1000,1000),Image.Resampling.LANCZOS)
        canvas=Image.new('RGB',(1040,1040),'white')
        canvas.paste(image,((1040-image.width)//2,(1040-image.height)//2))
        path=ROOT/'wwwroot/images/products'/f'model-{pid:03}.jpg'
        canvas.save(path,quality=90,optimize=True)
        report.update({'local':f'/images/products/{path.name}','source':url,'page':'https://www.sweetwater.com'+hit['url'],'title':hit['brand']+' '+hit['productName'],'score':round(score(hit),3),'sha256':hashlib.sha256(raw).hexdigest(),'originalSize':Image.open(io.BytesIO(raw)).size})
    return report

def sheets(reports):
    folder=ROOT/'artifacts/photo-review'; folder.mkdir(parents=True,exist_ok=True)
    for start in range(0,150,15):
        sheet=Image.new('RGB',(1500,900),'#e5e7eb'); draw=ImageDraw.Draw(sheet)
        for i in range(15):
            pid=start+i+1; path=ROOT/'wwwroot/images/products'/f'model-{pid:03}.jpg'
            x=(i%5)*300; y=(i//5)*300
            if path.exists():
                img=Image.open(path); img.thumbnail((284,255))
                sheet.paste(img,(x+(300-img.width)//2,y))
            p=next((r for r in reports if r['id']==pid),{})
            draw.text((x+8,y+258),f"{pid}: {p.get('brand','')} {p.get('model','')}"[:43],fill='black')
            draw.text((x+8,y+277),p.get('title','MISSING')[:43],fill='black')
        sheet.save(folder/f'category-{start//15+1:02}.jpg')

def download_searched(p):
    wanted=set(tokens(p['brand']+' '+p['name']))
    is_guitar=p['id']<=45
    def relevance(c):
        actual=set(tokens(c['title']))
        score=len(wanted&actual)/max(1,len(wanted))
        desc=c['description'].lower()
        for bad in ['close-up','closeup','headstock only','rear view','back view','neck only','body only','detail view']:
            if bad in c['title'].lower(): score-=1
        if 'front view' in c['title'].lower():score+=.15
        return score
    choices=sorted(p['candidates'],key=relevance,reverse=True)
    selected=None; best=-10; errors=[]
    for c in choices[:5]:
        try:
            raw=fetch(c['image']); opened=Image.open(io.BytesIO(raw)).convert('RGBA')
            img=Image.alpha_composite(Image.new('RGBA',opened.size,'white'),opened).convert('RGB')
            if min(img.size)<130:continue
            thumb=img.copy();thumb.thumbnail((300,300))
            mask=ImageChops.difference(thumb,Image.new('RGB',thumb.size,'white')).convert('L').point(lambda v:255 if v>45 else 0)
            box=mask.getbbox() or (0,0,*thumb.size)
            ratio=(box[3]-box[1])/max(1,box[2]-box[0])
            score=relevance(c)
            if is_guitar:score+=.8 if ratio>2.0 or ratio<.5 else -.8
            corners=[thumb.getpixel(pt) for pt in [(0,0),(thumb.width-1,0),(0,thumb.height-1),(thumb.width-1,thumb.height-1)]]
            score+=sum(min(rgb)>230 for rgb in corners)*.05
            if score>best:selected=(c,raw,img,ratio);best=score
            if score>=1.95:break
            if not is_guitar and score>=1.15:break
        except Exception as ex:errors.append(str(ex))
    if selected is None:return {'id':p['id'],'brand':p['brand'],'model':p['name'],'error':str(errors)}
    c,raw,img,ratio=selected
    original=img.size
    img.thumbnail((940,940),Image.Resampling.LANCZOS)
    canvas=Image.new('RGB',(1040,1040),'white');canvas.paste(img,((1040-img.width)//2,(1040-img.height)//2))
    path=ROOT/'wwwroot/images/products'/f"model-{p['id']:03}.jpg"
    canvas.save(path,quality=90,optimize=True)
    return {'id':p['id'],'brand':p['brand'],'model':p['name'],'title':c['title'],'local':f'/images/products/{path.name}','source':c['image'],'page':c['page'],'originalSize':original,'foregroundRatio':round(ratio,2),'selectionScore':round(best,2),'sha256':hashlib.sha256(raw).hexdigest()}

if __name__ == '__main__' and '--fix-reviewed' in sys.argv:
    overrides={41:2,97:0,113:4}
    candidates=json.loads((ROOT/'App_Data/photo-search-results.json').read_text(encoding='utf-8'))
    reports=json.loads((ROOT/'App_Data/product-photo-sources.json').read_text(encoding='utf-8'))
    for pid,index in overrides.items():
        p=next(p for p in candidates if p['id']==pid)
        p['candidates']=[p['candidates'][index]]
        r=download_searched(p)
        if 'error' in r:print(pid,r['error'],flush=True);continue
        reports=[r if old['id']==pid else old for old in reports]
        print(pid,r['title'],flush=True)
    (ROOT/'App_Data/product-photo-sources.json').write_text(json.dumps(reports,ensure_ascii=False,indent=2),encoding='utf-8')
    sheets(reports)
elif __name__ == '__main__' and '--download-searched' in sys.argv:
    candidates=json.loads((ROOT/'App_Data/photo-search-results.json').read_text(encoding='utf-8'))
    reports=[]
    with ThreadPoolExecutor(max_workers=8) as pool:
        futures={pool.submit(download_searched,p):p for p in candidates}
        for future in as_completed(futures):
            p=futures[future]
            try:r=future.result()
            except Exception as ex:r={'id':p['id'],'brand':p['brand'],'model':p['name'],'error':str(ex)}
            reports.append(r); print(r['id'],r.get('title',r.get('error')),r.get('selectionScore',''),flush=True)
    reports.sort(key=lambda r:r['id'])
    (ROOT/'App_Data/product-photo-sources.json').write_text(json.dumps(reports,ensure_ascii=False,indent=2),encoding='utf-8')
    sheets(reports)
elif __name__ == '__main__' and '--all' in sys.argv:
    products=json.loads((ROOT/'App_Data/products.json').read_text(encoding='utf-8-sig'))
    reports=[]
    with ThreadPoolExecutor(max_workers=5) as pool:
        futures={pool.submit(collect,p):p for p in products if p['Id']<=150}
        for future in as_completed(futures):
            p=futures[future]
            try: r=future.result()
            except Exception as ex: r={'id':p['Id'],'brand':p['Brand'],'model':p['Name'],'error':str(ex)}
            reports.append(r)
            print(r['id'],r.get('title',r.get('error','NO MATCH')),r.get('score',''),flush=True)
    reports.sort(key=lambda r:r['id'])
    (ROOT/'App_Data/product-photo-sources.json').write_text(json.dumps(reports,ensure_ascii=False,indent=2),encoding='utf-8')
    sheets(reports)
elif __name__ == '__main__' and '--inspect' in sys.argv:
    s=fetch('https://www.sweetwater.com/store/search?s=Fender%20Player%20II%20Stratocaster').decode()
    print('\n'.join(re.findall(r'.{0,80}(?:algolia|apiKey|appId|applicationId).{0,160}',s,re.I)[:20]))
    for src in re.findall(r'<script[^>]+src="([^"]+)',s):
        if '_next/static' in src:
            u=src if src.startswith('http') else 'https://www.sweetwater.com'+src
            js=fetch(u).decode()
            snippets=re.findall(r'.{0,100}(?:algolia|apiKey|applicationId|algoliasearch).{0,160}',js,re.I)
            if snippets: print(src, '\n'.join(snippets[:12]))
elif __name__ == '__main__':
    query = ' '.join(sys.argv[1:]) or 'Fender Player II Stratocaster'
    page = fetch('https://www.sweetwater.com/store/search?s='+urllib.parse.quote(query)).decode()
    match = re.search(r'<script id="__NEXT_DATA__"[^>]*>(.*?)</script>', page, re.S)
    print('page', len(page), 'next', bool(match))
    if match:
        data=json.loads(match[1])
        hits=data['props']['pageProps']['resultsState']['results'][0]['hits']
        print(json.dumps([{'title':h.get('brand','')+' '+h.get('productName',''),'image':h.get('image',{}),'url':h.get('url')} for h in hits[:8]],ensure_ascii=False,indent=2))
    else:
        print('\n'.join(re.findall(r'https[^\s<>"\\]+(?:jpg|png|webp)',page)[:20]))
