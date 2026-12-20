"""Makes the Android app icon from the master artwork: without its baked-in shadow, centered by its shape, and as
big as the circle that every launcher keeps (66 of 108) allows.
Run: python Android/icon.py Resources/app-icon-master.png Android/Resources/drawable-nodpi/app_icon_art.png"""
import sys
import numpy as np
from PIL import Image, ImageFilter

SIZE, CANVAS, SAFE = 512, 108, 66
pixels = np.array(Image.open(sys.argv[1]).convert("RGBA"))
solid = pixels[..., 3] >= 250                       # the shadow is see-through, the shape is not

# The color of the shape carried outward, so the smooth edge has no shadow in it.
color, known = pixels[..., :3].astype(float), solid.copy()
for _ in range(12):
    total, count = np.zeros_like(color), np.zeros(known.shape)
    for step in ((0, 1), (0, -1), (1, 0), (-1, 0)):
        near = np.roll(known, step, (0, 1))
        total += np.roll(color, step, (0, 1)) * near[..., None]
        count += near
    new = ~known & (count > 0)
    color[new] = total[new] / count[new][:, None]
    known |= new

ys, xs = np.nonzero(solid)
cx, cy = (xs.min() + xs.max() + 1) / 2, (ys.min() + ys.max() + 1) / 2
reach = np.hypot(xs + 0.5 - cx, ys + 0.5 - cy).max() + 1
half = reach * CANVAS / SAFE                        # half of the whole canvas, in pixels of the master
pad = int(half) + 10                                # it reaches past the picture


def place(image):
    big = Image.new(image.mode, (image.width + 2 * pad, image.height + 2 * pad))
    big.paste(image, (pad, pad))
    return big.resize((SIZE, SIZE), Image.LANCZOS, tuple(v + pad for v in (cx - half, cy - half, cx + half, cy + half)))


art = place(Image.fromarray(color.round().astype("uint8")))
art.putalpha(place(Image.fromarray((solid * 255).astype("uint8")).filter(ImageFilter.GaussianBlur(1))))
art.save(sys.argv[2], optimize=True)
