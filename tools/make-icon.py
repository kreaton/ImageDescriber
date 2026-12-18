# Draws the app icon: a flat picture (mountains and sun) with a pencil on top.
# Writes <out>.png (1024 px) and <out>.ico (16-256 px). Needs Pillow.
# Run from the repository root:
#   python tools/make-icon.py src/ImageDescriber/app     (app.ico for the app; delete the extra app.png)
#   python tools/make-icon.py docs/logo                  (logo.png for the README; delete the extra logo.ico)
import math
import sys

from PIL import Image, ImageDraw

S = 4                      # supersampling factor for smooth edges
N = 1024 * S


def p(x):                  # design units (0-1024) to pixels
    return int(round(x * S))


BG = (37, 99, 235)         # blue tile
FRAME = (255, 255, 255)
SKY = (191, 219, 254)
SUN = (251, 191, 36)
HILL_BACK = (34, 197, 94)
HILL_FRONT = (21, 128, 61)
PENCIL = (250, 204, 21)
PENCIL_EDGE = (234, 179, 8)
WOOD = (253, 230, 186)
LEAD = (31, 41, 55)
FERRULE = (203, 213, 225)
ERASER = (244, 114, 182)

img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

# Tile
d.rounded_rectangle([p(48), p(48), p(976), p(976)], radius=p(200), fill=BG)

# Picture: white frame, sky, sun, two hills (clipped to the inner area)
frame = (176, 210, 848, 750)
d.rounded_rectangle([p(v) for v in frame], radius=p(56), fill=FRAME)
inner = (frame[0] + 44, frame[1] + 44, frame[2] - 44, frame[3] - 44)

scene = Image.new("RGBA", (N, N), (0, 0, 0, 0))
sd = ImageDraw.Draw(scene)
x0, y0, x1, y1 = inner
sd.rectangle([p(x0), p(y0), p(x1), p(y1)], fill=SKY)
sd.ellipse([p(x0 + 70), p(y0 + 60), p(x0 + 190), p(y0 + 180)], fill=SUN)
sd.polygon([(p(x0 - 20), p(y1)), (p(x0 + 190), p(y0 + 190)), (p(x0 + 420), p(y1))], fill=HILL_BACK)
sd.polygon([(p(x0 + 200), p(y1)), (p(x0 + 410), p(y0 + 120)), (p(x1 + 40), p(y1))], fill=HILL_FRONT)
mask = Image.new("L", (N, N), 0)
ImageDraw.Draw(mask).rounded_rectangle([p(v) for v in inner], radius=p(20), fill=255)
img.paste(scene, (0, 0), mask)


def pencil(tip, angle_deg, length, width):
    """A flat pencil from its tip, pointing down-left, eraser up-right."""
    a = math.radians(angle_deg)
    ux, uy = math.cos(a), -math.sin(a)          # along the pencil, tip -> eraser
    nx, ny = -uy, ux                            # across
    hw = width / 2

    def pt(t, s):                               # t along, s across (design units)
        return (p(tip[0] + ux * t + nx * s), p(tip[1] + uy * t + ny * s))

    tip_len = width * 1.05
    lead_len = tip_len * 0.36
    ferrule_len = width * 0.42
    eraser_len = width * 0.55
    body_end = length - ferrule_len - eraser_len

    # eraser first (with its rounded end), so the ferrule can cover the circle's back half
    e0 = body_end + ferrule_len
    e1 = length - hw
    cx, cy = pt(e1, 0)
    r = p(hw)
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=ERASER)
    d.polygon([pt(e0, -hw), pt(e1, -hw), pt(e1, hw), pt(e0, hw)], fill=ERASER)
    d.polygon([pt(body_end, -hw), pt(e0, -hw), pt(e0, hw), pt(body_end, hw)], fill=FERRULE)
    # body with a darker stripe along one side for a flat two-tone look
    d.polygon([pt(tip_len, -hw), pt(body_end, -hw), pt(body_end, hw), pt(tip_len, hw)], fill=PENCIL)
    d.polygon([pt(tip_len, hw * 0.25), pt(body_end, hw * 0.25), pt(body_end, hw), pt(tip_len, hw)], fill=PENCIL_EDGE)
    # sharpened wood and lead
    d.polygon([pt(0, 0), pt(tip_len, -hw), pt(tip_len, hw)], fill=WOOD)
    k = lead_len / tip_len
    d.polygon([pt(0, 0), pt(lead_len, -hw * k), pt(lead_len, hw * k)], fill=LEAD)


pencil(tip=(330, 860), angle_deg=42, length=760, width=170)

out = sys.argv[1] if len(sys.argv) > 1 else "app"
final = img.resize((1024, 1024), Image.LANCZOS)
final.save(out + ".png")
final.save(out + ".ico", sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (24, 24), (16, 16)])
print("wrote", out + ".png", out + ".ico")
