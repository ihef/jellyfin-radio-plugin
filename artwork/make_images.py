import sys, os
from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen
import cairosvg

OUT = sys.argv[1]
FONT = TTFont('/usr/share/fonts/opentype/inter/Inter-ExtraBold.otf')
GS = FONT.getGlyphSet(); CMAP = FONT.getBestCmap(); UPM = FONT['head'].unitsPerEm
KERN = None

def text_path(s, x, baseline, size):
    sc = size / UPM
    pen = SVGPathPen(GS)
    cx = 0
    for ch in s:
        g = CMAP[ord(ch)]
        tp = TransformPen(pen, (sc, 0, 0, -sc, x + cx * sc, baseline))
        GS[g].draw(tp)
        cx += GS[g].width
    return pen.getCommands(), cx * sc

INK = '#231A1F'
BG = '''<defs>
  <linearGradient id="bg" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0" stop-color="#0F2742"/><stop offset="1" stop-color="#1D6A86"/>
  </linearGradient>
</defs>'''

def bg(w, h, cx, cy):
    rings = ''.join(f'<circle cx="{cx}" cy="{cy}" r="{r}" fill="none" stroke="#FFFFFF" stroke-opacity="0.05" stroke-width="{max(w,h)*0.018:.1f}"/>' for r in [x*max(w,h)*0.16 for x in range(2,9)])
    return f'<rect width="{w}" height="{h}" fill="url(#bg)"/>{rings}'

def waves(cx, cy, radii, sw, color='#FFD166'):
    import math
    out = []
    for i, r in enumerate(radii):
        a0, a1 = math.radians(-150), math.radians(-30)
        x0, y0 = cx + r*math.cos(a0), cy + r*math.sin(a0)
        x1, y1 = cx + r*math.cos(a1), cy + r*math.sin(a1)
        op = [1, 0.75, 0.5][i]
        out.append(f'<path d="M{x0:.1f} {y0:.1f} A{r} {r} 0 0 1 {x1:.1f} {y1:.1f}" fill="none" stroke="{color}" stroke-opacity="{op}" stroke-width="{sw}" stroke-linecap="round"/>')
    return ''.join(out)

def radio():
    # radio drawn in its own coordinates; bbox about x 80..660, y 20..610
    dots = []
    for i in range(-3, 4):
        for j in range(-3, 4):
            x, y = 210 + i*24, 440 + j*24
            if (x-210)**2 + (y-440)**2 <= 60**2:
                dots.append(f'<circle cx="{x}" cy="{y}" r="7.5" fill="{INK}"/>')
    ticks = ''.join(f'<line x1="{x}" y1="368" x2="{x}" y2="{386 if k%2 else 396}" stroke="{INK}" stroke-width="5" stroke-linecap="round"/>' for k, x in enumerate(range(350, 466, 19)))
    return f'''<g id="radio">
  <line x1="430" y1="300" x2="555" y2="125" stroke="{INK}" stroke-width="14" stroke-linecap="round"/>
  {waves(555, 125, [52, 86, 120], 14)}
  <circle cx="555" cy="125" r="20" fill="#FFD166" stroke="{INK}" stroke-width="9"/>
  <path d="M190 306 C190 222 410 222 410 306" fill="none" stroke="{INK}" stroke-width="22" stroke-linecap="round"/>
  <rect x="135" y="572" width="80" height="34" rx="10" fill="{INK}"/>
  <rect x="385" y="572" width="80" height="34" rx="10" fill="{INK}"/>
  <rect x="90" y="300" width="420" height="285" rx="52" fill="#F28C38" stroke="{INK}" stroke-width="12"/>
  <path d="M118 352 Q118 318 152 318 L448 318 Q482 318 482 352" fill="none" stroke="#FFC08A" stroke-width="12" stroke-linecap="round"/>
  <circle cx="210" cy="440" r="96" fill="#FFF3D6" stroke="{INK}" stroke-width="11"/>
  {''.join(dots)}
  <rect x="330" y="352" width="150" height="82" rx="16" fill="#FFF3D6" stroke="{INK}" stroke-width="10"/>
  {ticks}
  <line x1="418" y1="362" x2="418" y2="424" stroke="#E63946" stroke-width="7" stroke-linecap="round"/>
  <circle cx="362" cy="500" r="33" fill="{INK}"/><circle cx="352" cy="488" r="8" fill="#FFF3D6"/>
  <circle cx="450" cy="500" r="33" fill="{INK}"/><circle cx="440" cy="488" r="8" fill="#FFF3D6"/>
</g>'''

def svg(w, h, body):
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}">{BG}{body}</svg>\n'

# channel 16:9
W, H = 1280, 720
size = 140
d1, w1 = text_path('Internet', 0, 0, size)
d2, w2 = text_path('Radio', 0, 0, size)
tx = 670
avail = W - tx - 70
if w1 > avail:
    size = size * avail / w1
d1, w1 = text_path('Internet', tx, 352, size)
d2, w2 = text_path('Radio', tx, 352 + size * 1.12, size)
channel = svg(W, H, bg(W, H, 330, 450) + f'<g transform="translate(20 30)">{radio()}</g>'
              + f'<path d="{d1}" fill="#FFFFFF"/><path d="{d2}" fill="#FFD166"/>')

# station square
S = 512
sc = 400 / 590
tx_, ty_ = (S - 580*sc)/2 - 80*sc, (S - 590*sc)/2 - 20*sc
station = svg(S, S, bg(S, S, S/2, S*0.62) + f'<g transform="translate({tx_:.1f} {ty_:.1f}) scale({sc:.4f})">{radio()}</g>')

# folder square: folder with broadcast symbol
fx, fy = 256, 280
folder_body = f'''<path d="M86 150 Q86 126 110 126 L206 126 Q222 126 232 140 L248 160 L402 160 Q426 160 426 184 L426 380 Q426 404 402 404 L110 404 Q86 404 86 380 Z" fill="#E0A82E" stroke="{INK}" stroke-width="12" stroke-linejoin="round"/>
<path d="M86 214 Q86 192 108 192 L404 192 Q426 192 426 214 L426 380 Q426 404 402 404 L110 404 Q86 404 86 380 Z" fill="#FFD166" stroke="{INK}" stroke-width="12" stroke-linejoin="round"/>'''
import math
def arcs(cx, cy, side, radii, sw):
    out = []
    for r in radii:
        a0, a1 = (math.radians(-45), math.radians(45)) if side > 0 else (math.radians(135), math.radians(225))
        x0, y0 = cx + r*math.cos(a0), cy + r*math.sin(a0)
        x1, y1 = cx + r*math.cos(a1), cy + r*math.sin(a1)
        out.append(f'<path d="M{x0:.1f} {y0:.1f} A{r} {r} 0 0 1 {x1:.1f} {y1:.1f}" fill="none" stroke="{INK}" stroke-width="{sw}" stroke-linecap="round"/>')
    return ''.join(out)
sym = f'<circle cx="{fx}" cy="{fy+18}" r="20" fill="#F28C38" stroke="{INK}" stroke-width="9"/>' + arcs(fx, fy+18, 1, [48, 80], 13) + arcs(fx, fy+18, -1, [48, 80], 13)
folder = svg(S, S, bg(S, S, S/2, S*0.55) + folder_body + sym)

os.makedirs(OUT, exist_ok=True)
for name, s, sizes in [('channel', channel, [(1280, 720), (640, 360)]), ('station', station, [(512, 512), (256, 256)]), ('folder', folder, [(512, 512), (256, 256)])]:
    open(f'{OUT}/{name}.svg', 'w').write(s)
    for (w, h) in sizes:
        suffix = '' if (w, h) == sizes[0] else f'-{w}x{h}'
        cairosvg.svg2png(bytestring=s.encode(), write_to=f'{OUT}/{name}{suffix}.png', output_width=w, output_height=h)
print('ok', size)
