"""Collect model specifications from the already recorded product source pages."""
import concurrent.futures, html, json, pathlib, re, ssl, urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[1]
SOURCES = json.loads((ROOT / 'App_Data/product-photo-sources.json').read_text(encoding='utf-8-sig'))
LABELS = {
 'body material':'Материал корпуса', 'body shape':'Форма корпуса', 'body type':'Тип корпуса',
 'neck material':'Материал грифа', 'neck shape':'Профиль грифа', 'neck profile':'Профиль грифа',
 'fingerboard material':'Накладка грифа', 'fretboard material':'Накладка грифа',
 'scale length':'Мензура', 'number of frets':'Количество ладов', 'fret size':'Размер ладов',
 'number of strings':'Количество струн', 'pickup configuration':'Звукосниматели',
 'pickups':'Звукосниматели', 'bridge':'Бридж', 'nut width':'Ширина порожка',
 'top material':'Верхняя дека', 'top':'Верхняя дека', 'back and sides':'Задняя дека и обечайки',
 'number of keys':'Количество клавиш', 'key action':'Механика клавиатуры', 'polyphony':'Полифония',
 'number of presets':'Пресеты', 'presets':'Пресеты', 'pads':'Пэды',
 'type':'Тип', 'headphones type':'Конструкция', 'impedance':'Импеданс',
 'frequency response':'Частотный диапазон', 'driver size':'Диаметр излучателя',
 'microphone type':'Тип микрофона', 'polar pattern':'Диаграмма направленности',
 'connector':'Разъём', 'connectors':'Разъёмы', 'diaphragm size':'Размер диафрагмы',
 'power':'Мощность', 'output power':'Выходная мощность', 'speakers':'Динамики', 'speaker size':'Размер динамика',
 'number of channels':'Количество каналов', 'channels':'Каналы', 'inputs':'Входы', 'outputs':'Выходы',
 'analog inputs':'Аналоговые входы', 'analog outputs':'Аналоговые выходы',
 'computer connectivity':'Подключение к компьютеру', 'audio resolution':'Разрешение аудио',
 'phantom power':'Фантомное питание', 'usb':'USB', 'midi i/o':'MIDI',
 'number of pieces':'Количество барабанов', 'shell material':'Материал корпусов',
 'kick':'Бас-барабан', 'snare':'Малый барабан', 'module':'Модуль',
 'woofers':'НЧ-динамик', 'tweeters':'ВЧ-динамик', 'max spl':'Максимальный SPL',
 'number of decks':'Количество дек', 'jog wheels':'Джог-колёса', 'software':'Программное обеспечение'
}
def clean(text):
    text = re.sub(r'<(script|style)\b[^>]*>.*?</\1>', '', text, flags=re.S|re.I)
    return re.sub(r'\s+', ' ', html.unescape(re.sub('<[^>]+>', ' ', text))).strip()

def collect(source):
    result = {'id': source['id'], 'source': source.get('page', ''), 'features': []}
    try:
        request = urllib.request.Request(result['source'], headers={'User-Agent':'Mozilla/5.0'})
        with urllib.request.urlopen(request, timeout=18, context=ssl.create_default_context()) as response:
            page = response.read(4_000_000).decode('utf-8', errors='replace')
        pairs = []
        for row in re.findall(r'<tr\b[^>]*>(.*?)</tr>', page, re.S|re.I):
            cells = re.findall(r'<t[dh]\b[^>]*>(.*?)</t[dh]>', row, re.S|re.I)
            if len(cells) == 2: pairs.append(tuple(map(clean, cells)))
        pairs += [(clean(k), clean(v)) for k,v in re.findall(r'<dt\b[^>]*>(.*?)</dt>\s*<dd\b[^>]*>(.*?)</dd>', page, re.S|re.I)]
        for row in re.findall(r'<li\b[^>]*>(.*?)</li>', page, re.S|re.I):
            line = clean(row)
            if ':' in line and len(line) < 220: pairs.append(tuple(line.split(':', 1)))
        seen = set()
        for key,value in pairs:
            label = LABELS.get(key.lower().strip().rstrip(':'))
            value = value.strip()
            if label and label not in seen and 0 < len(value) < 170:
                result['features'].append(f'{label}: {value}')
                seen.add(label)
            if len(result['features']) == 9: break
    except Exception as error:
        result['error'] = type(error).__name__
    return result

with concurrent.futures.ThreadPoolExecutor(max_workers=8) as pool:
    records = list(pool.map(collect, SOURCES))

# Verified directly against manufacturer specifications, links retained below.
overrides = {
 1: ('https://www.fender.com/products/player-ii-stratocaster', ['Тип: электрогитара Stratocaster', 'Корпус: ольха (Polar White)', 'Гриф: клён, профиль Modern C', 'Накладка грифа: палисандр (Polar White)', 'Мензура: 25,5 дюйма (648 мм)', 'Количество ладов: 22 Medium Jumbo', 'Звукосниматели: 3 × Player Series Alnico V Single-Coil', 'Бридж: двухопорное синхронизированное тремоло', 'Переключатель: 5 положений']),
 33: ('https://www.fender.com/products/classic-vibe-60s-jazz-bass', ['Тип: четырёхструнная бас-гитара', 'Мензура: 34 дюйма (864 мм)', 'Звукосниматели: 2 × Fender-Designed Alnico Single-Coil', 'Профиль грифа: C', 'Количество ладов: 20']),
 59: ('https://www.arturia.com/products/hybrid-synths/keylab-essential-mk3/overview', ['Тип: USB/MIDI-контроллер', 'Количество клавиш: 61, чувствительные к скорости нажатия', 'Пэды: 8 RGB, чувствительные к нажатию', 'Энкодеры: 9', 'Фейдеры: 9', 'Функции: арпеджиатор, аккорды, гаммы', 'Подключение: USB-C, MIDI Out, вход педали']),
 106: ('https://www.fender.com/products/mustang-lt25', ['Тип: цифровой гитарный комбоусилитель', 'Выходная мощность: 25 Вт', 'Динамик: 1 × 8 дюймов Fender Special Design', 'Пресеты: 60 ячеек', 'Модели усилителей: 20', 'Эффекты: 25', 'Подключение: инструментальный вход, AUX, наушники, USB'])
}
for record in records:
    if record['id'] in overrides:
        record['source'], record['features'] = overrides[record['id']]
        record.pop('error', None)
(ROOT / 'App_Data/product-specifications.json').write_text(json.dumps(records, ensure_ascii=False, indent=2), encoding='utf-8')
print('Sources processed:', len(records), 'With model specifications:', sum(bool(r['features']) for r in records), flush=True)
