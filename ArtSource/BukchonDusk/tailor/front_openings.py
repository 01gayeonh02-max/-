"""Find the glass openings of the storefront reference (crop used for TripoSR) and write them as fractions of the crop."""
import json, numpy as np
from PIL import Image, ImageDraw
from pathlib import Path
HERE = Path(__file__).resolve().parent
im = Image.open(HERE.parent / 'references' / '01-storefront.png').convert('RGB').crop((12, 100, 552, 528))
a = np.asarray(im).astype(float)
r, g, b = a[..., 0], a[..., 1], a[..., 2]
mx, mn = a.max(-1), a.min(-1)
sat = (mx - mn) / np.maximum(mx, 1)
wood = (r > g) & (g > b) & (sat > 0.42) & (r > 70)
# first guesses (crop pixels): x0, x1, y0, y1
guess = {'transomL': (36, 131, 32, 90), 'windowL': (36, 131, 100, 370), 'returnL': (154, 188, 95, 360),
         'door': (210, 333, 85, 348), 'returnR': (363, 396, 95, 360), 'windowR': (416, 510, 100, 370),
         'transomR': (416, 510, 32, 90)}
glass = ~wood
out = {}
for name, (x0, x1, y0, y1) in guess.items():
    box = [x0, x1, y0, y1]
    for _ in range(3):
        for k in range(4):
            best, arg = -9, box[k]
            for c in range(box[k] - 14, box[k] + 15):
                if k < 2:
                    if c < 2 or c >= im.width - 2: continue
                    col = glass[box[2] + 6:box[3] - 6]
                    inside = col[:, c + 1 if k == 0 else c - 1].mean(); outside = col[:, c - 2 if k == 0 else c + 2].mean()
                else:
                    if c < 2 or c >= im.height - 2: continue
                    row = glass[:, box[0] + 6:box[1] - 6]
                    inside = row[c + 1 if k == 2 else c - 1].mean(); outside = row[c - 2 if k == 2 else c + 2].mean()
                if inside - outside > best: best, arg = inside - outside, c
            box[k] = arg
    out[name] = box
frame = {'doorLeaf': (195, 350, 68, 428)}
W, H = im.size
json.dump({'crop': [W, H], 'openings': {k: [v[0] / W, v[1] / W, v[2] / H, v[3] / H] for k, v in out.items()},
           'doorLeaf': [195 / W, 350 / W, 68 / H, 1.0]}, open(HERE / 'front-openings.json', 'w'), indent=1)
big = im.resize((W * 2, H * 2))
d = ImageDraw.Draw(big)
for k, v in out.items(): d.rectangle((v[0] * 2, v[2] * 2, v[1] * 2, v[3] * 2), outline=(0, 255, 0), width=2)
d.rectangle((195 * 2, 68 * 2, 350 * 2, 427 * 2), outline=(255, 0, 255), width=2)
big.save(HERE / 'front-openings.jpg', quality=85)
print(out)
