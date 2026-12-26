# banner.py <folder with the _name.npy pictures from build.py> <out.png>: the installer's picture, made only from our own characters
import sys, numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
src, out = sys.argv[1:3]; W, H = 320, 136; rng = np.random.default_rng(4)
who = ['babysitter', 'trucker', 'nurse', 'viking', 'nietzsche', 'butcher', 'punk']; order = [0, 6, 1, 5, 2, 4, 3]
scene = np.zeros((H, W, 3)); y = np.linspace(0, 1, H)[:, None]; x = np.linspace(-1, 1, W)[None]
scene[..., 2] = 0.05 * (1 - y); scene[..., 0] = 0.10 * np.clip(1 - np.abs(x), 0, 1) * y
for i in order:
    a = np.load(f'{src}/_{who[i]}.npy')[:, 616:]; bg = a[2, 2]; far = abs(i - 3)
    h = [112, 100, 94, 90][far]; m = (np.abs(a - bg).max(2) > 0.012).astype(float); m[:, 0] = m[:, -1] = 0
    w = int(a.shape[1] * h / a.shape[0]); f = lambda p: np.asarray(Image.fromarray((np.clip(p, 0, 1) * 255).astype('uint8')).resize((w, h), Image.BOX)) / 255
    c, k = f(a), f(m); cx = int(W / 2 + (i - 3) * 44 - w * 0.47); top = H - h - 22
    yy, xx = np.mgrid[0:h, 0:w]; s = (yy + top < H) & (xx + cx >= 0) & (xx + cx < W); yy, xx = yy[s], xx[s]; Y, X = yy + top, xx + cx
    light = [1.7, 1.35, 1.1, 0.8][far] * np.clip(1.75 - yy / h * 1.75, 0, 1); tint = np.array([1.05, 0.72, 0.68]) if i % 2 else np.array([0.72, 0.82, 1.1])
    kk = k[yy, xx][:, None]; scene[Y, X] = scene[Y, X] * (1 - kk) + c[yy, xx] * light[:, None] * tint * kk
im = Image.fromarray((np.clip(scene, 0, 1) * 255).astype('uint8')); d = ImageDraw.Draw(im)
def text(t, size, yy, col):
    f = ImageFont.truetype('/System/Library/Fonts/Menlo.ttc', size, index=1); w = d.textlength(t, font=f)
    for dx, dy in ((-1, 0), (1, 0), (0, 1), (0, -1), (1, 1), (2, 2)): d.text(((W - w) / 2 + dx, yy + dy), t, font=f, fill=(0, 0, 0))
    d.text(((W - w) / 2, yy), t, font=f, fill=col)
text('NUN MASSACRE', 30, 86, (190, 12, 14)); text('M U L T I P L A Y E R', 12, 118, (225, 225, 225))
a = np.asarray(im).astype(float) / 255; b = np.stack([np.roll(a[..., 0], 1, 1), a[..., 1], np.roll(a[..., 2], -1, 1)], 2)
b = b * 0.85 + 0.15 * np.asarray(im.filter(ImageFilter.GaussianBlur(2))) / 255; b += rng.normal(0, 0.022, b.shape[:2])[..., None]
b = np.repeat(np.repeat(np.round(np.clip(b, 0, 1) * 31) / 31, 4, 0), 4, 1); b[::4] *= 0.72; b[1::4] *= 0.92
Image.fromarray((np.clip(b, 0, 1) * 255).astype('uint8')).save(out); print(b.shape)
