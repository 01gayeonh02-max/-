"""Local TripoSR batch for the tailor redesign. Inputs are crops of the supplied references / approved VARCO art.
No network: weights and DINO config are the ones already installed in work/tripo-weights."""
import os, sys, time, json
from pathlib import Path
from PIL import Image, ImageDraw

HERE = Path(__file__).resolve().parent
T = HERE.parent
WORK = T.parent
R = T / 'references'
S = Path(r'C:/workspace/BlurryMemory/ArtSource/BukchonDusk/shops')
# name: (source image, crop box, foreground polygon in crop pixels or None = whole crop)
JOBS = {
    'TailorFront': (R / '01-storefront.png', (12, 100, 552, 528), None),
    'TailorMirror': (R / '04-fitting-corner.png', (70, 45, 350, 352),
                     [(8, 40), (22, 36), (100, 40), (108, 18), (238, 16), (240, 30), (280, 18), (280, 262), (240, 258),
                      (238, 298), (100, 300), (100, 262), (24, 250), (22, 300), (4, 300), (6, 40)]),
    'TailorBoltShelf': (S / 'VARCO-Shops.png', (166, 438, 366, 652), None),
    'TailorCuttingTable': (S / 'VARCO-Shops.png', (488, 640, 768, 864),
                           [(4, 14), (170, 8), (280, 10), (280, 224), (205, 224), (205, 150), (50, 95), (50, 224),
                            (20, 224), (20, 62), (4, 40)]),
}
only = [a for a in sys.argv[1:] if not a.startswith('-')]
conditions = []
for name, (src, box, poly) in JOBS.items():
    if only and name not in only:
        continue
    part = Image.open(src).convert('RGB').crop(box)
    mask = Image.new('L', part.size, 255 if poly is None else 0)
    if poly is not None:
        ImageDraw.Draw(mask).polygon(poly, fill=255)
    edge = int(max(part.size) * 1.18)
    square = Image.new('RGB', (edge, edge), (128, 128, 128))
    square.paste(part, ((edge - part.width) // 2, (edge - part.height) // 2), mask)
    condition = square.resize((512, 512), Image.Resampling.LANCZOS)
    condition.save(HERE / 'inputs' / f'{name}-Tripo-input.png')
    conditions.append((name, condition))
if '--inputs-only' in sys.argv:
    sys.exit(0)

sys.path.insert(0, str(WORK / 'TripoSR'))
os.environ['TRIPOSR_DINO_CONFIG'] = str(WORK / 'tripo-weights/dino-config.json')
os.environ['HF_HUB_OFFLINE'] = '1'
import torch
from omegaconf import OmegaConf
from tsr.system import TSR
torch.set_num_threads(4)
torch.set_num_interop_threads(1)
config = OmegaConf.load(WORK / 'tripo-weights/config.yaml')
OmegaConf.resolve(config)
model = TSR(config).eval()
weights = torch.load(WORK / 'tripo-weights/model.ckpt', map_location='cpu', mmap=True, weights_only=True)
model.load_state_dict(weights, assign=True)
del weights
model.renderer.set_chunk_size(8192)
log = HERE / 'out' / 'tripo-log.jsonl'
for name, condition in conditions:
    out = HERE / 'out' / f'{name}-Tripo.ply'
    if out.exists():
        continue
    start = time.monotonic()
    with torch.inference_mode():
        latent = model([condition], device='cpu')
        mesh = model.extract_mesh(latent, has_vertex_color=True, resolution=192)[0]
    pieces = mesh.split(only_watertight=False)
    if len(pieces):
        mesh = max(pieces, key=lambda m: m.area)
    mesh.fix_normals()
    mesh.export(out)
    report = dict(prop=name, verts=len(mesh.vertices), faces=len(mesh.faces), bounds=mesh.extents.tolist(),
                  seconds=round(time.monotonic() - start, 1), resolution=192, model='TripoSR local CPU')
    with open(log, 'a', encoding='utf-8') as fh:
        fh.write(json.dumps(report) + '\n')
    print(report, flush=True)
print('TRIPO_BATCH_DONE', flush=True)
