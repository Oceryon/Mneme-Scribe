"""Dessine l'icône : une onde sonore qui devient des lignes de texte. Demande Pillow."""
import sys
from PIL import Image, ImageDraw

def dessiner(cote):
    g = 8                                   # suréchantillonnage
    n = cote * g
    fond = Image.new("RGB", (1, n))
    for y in range(n):
        t = y / n
        fond.putpixel((0, y), tuple(round(a + (b - a) * t) for a, b in zip((74, 78, 200), (32, 26, 96))))
    masque = Image.new("L", (n, n), 0)
    marge = 0 if cote <= 32 else n * 0.03
    ImageDraw.Draw(masque).rounded_rectangle((marge, marge, n - marge, n - marge), n * 0.23, fill=255)
    im = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    im.paste(fond.resize((n, n)), (0, 0), masque)
    d = ImageDraw.Draw(im)
    u = n / 100
    e = 8.5 * u if cote > 24 else 11 * u
    # L'onde : quatre barres (trois en petit, sinon elles se touchent).
    barres = [(18, 20), (31, 46), (44, 28)] if cote > 24 else [(20, 28), (38, 54)]
    for x, h in barres:
        d.rounded_rectangle((x * u - e / 2, (50 - h / 2) * u, x * u + e / 2, (50 + h / 2) * u), e / 2, fill=(255, 196, 92))
    # Le texte.
    x0 = 57 if cote > 24 else 56
    for y, x1 in ([(33, 84), (50, 78), (67, 84)] if cote > 24 else [(35, 88), (65, 80)]):
        d.rounded_rectangle((x0 * u, y * u - e / 2, x1 * u, y * u + e / 2), e / 2, fill=(255, 255, 255))
    return im.resize((cote, cote), Image.LANCZOS)

if __name__ == "__main__":
    ico, png = sys.argv[1:3]
    tailles = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    images = [dessiner(t) for t in tailles]
    images[-1].save(ico, sizes=[(t, t) for t in tailles], append_images=images[:-1])
    dessiner(512).save(png)
