"""Measure existing photos; write SVG view boxes without changing raster assets."""
import json
from pathlib import Path
from PIL import Image, ImageChops, ImageFilter

root = Path(__file__).resolve().parents[1]
layouts = {}
for path in sorted((root / 'wwwroot/images/products').glob('model-*.jpg')):
    image = Image.open(path).convert('RGB')
    difference = ImageChops.difference(image, Image.new('RGB', image.size, 'white'))
    channels = difference.split()
    foreground = ImageChops.lighter(ImageChops.lighter(channels[0], channels[1]), channels[2])
    mask = foreground.point(lambda v: 255 if v > 48 else 0).filter(ImageFilter.MedianFilter(3))
    bounds = mask.getbbox()
    if not bounds:
        continue
    left, top, right, bottom = bounds
    padding = max(15, round(max(right - left, bottom - top) * .055))
    left, top = max(0, left - padding), max(0, top - padding)
    right, bottom = min(image.width, right + padding), min(image.height, bottom + padding)
    layouts[path.name] = {'viewBox': f'{left} {top} {right-left} {bottom-top}', 'width': image.width, 'height': image.height}
(root / 'App_Data/product-image-layouts.json').write_text(json.dumps(layouts, indent=2), encoding='utf-8')
print(f'Measured {len(layouts)} original assets; image files unchanged.')
