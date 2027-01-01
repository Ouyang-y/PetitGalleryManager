"""Generate a synthetic gallery for development/testing."""
from PIL import Image, ImageDraw, ImageFont
import os
import random
import tempfile

BASE = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "sample", "测试图库"))
random.seed(20261214)


def font(size):
    for name in ("msyhbd.ttc", "msyh.ttc", "seguiemj.ttf", "arialbd.ttf"):
        path = os.path.join(os.environ.get("WINDIR", r"C:\Windows"), "Fonts", name)
        if os.path.exists(path):
            try:
                return ImageFont.truetype(path, size)
            except OSError:
                pass
    return ImageFont.load_default()


PALETTES = [
    ((255, 154, 158), (250, 208, 196), (254, 207, 239)),
    ((161, 196, 253), (194, 233, 251), (161, 196, 253)),
    ((255, 236, 179), (255, 209, 128), (255, 154, 68)),
    ((168, 237, 234), (254, 214, 227), (255, 182, 185)),
    ((212, 252, 121), (150, 230, 161), (129, 236, 236)),
    ((247, 211, 255), (208, 188, 255), (184, 212, 255)),
    ((255, 207, 210), (255, 177, 153), (255, 138, 128)),
    ((179, 229, 252), (129, 212, 250), (100, 181, 246)),
]


def make_image(path, item_id, width, height, seed, label=True):
    random.seed(seed)
    palette = PALETTES[seed % len(PALETTES)]
    img = Image.new("RGB", (width, height), palette[0])
    d = ImageDraw.Draw(img)
    for y in range(height):
        t = y / max(1, height - 1)
        c = tuple(int(palette[0][i] + (palette[1][i] - palette[0][i]) * t) for i in range(3))
        d.line((0, y, width, y), fill=c)
    for _ in range(5):
        r = random.randint(width // 7, width // 3)
        x = random.randint(-r // 2, width - r // 2)
        yy = random.randint(-r // 2, height - r // 2)
        color = tuple(int(c * 0.75 + 255 * 0.25) for c in palette[random.randint(0, 2)])
        d.ellipse((x, yy, x + r, yy + r), fill=color)
    # a couple of translucent bands
    band = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    bd = ImageDraw.Draw(band)
    for i in range(3):
        y0 = random.randint(0, height)
        bd.rectangle((0, y0, width, y0 + random.randint(8, 26)), fill=(255, 255, 255, 52))
    img = Image.alpha_composite(img.convert("RGBA"), band).convert("RGB")
    d = ImageDraw.Draw(img)
    if label:
        f = font(max(28, width // 12))
        text = str(item_id)
        box = d.textbbox((0, 0), text, font=f)
        tw, th = box[2] - box[0], box[3] - box[1]
        pad = max(14, width // 40)
        x, y = width - tw - pad * 2, height - th - pad * 2
        d.rounded_rectangle((x - pad, y - pad, x + tw + pad, y + th + pad), radius=pad, fill=(20, 26, 45, 150))
        d.text((x, y - box[1]), text, font=f, fill=(255, 255, 255))
    img.save(path, quality=92)


def write_companions(folder, item_id, seed):
    random.seed(seed)
    sizes = {".cache": random.randint(3000, 9000), ".tn": random.randint(500, 1800), ".up": random.randint(200, 900)}
    for ext, size in sizes.items():
        with open(os.path.join(folder, f"{item_id}{ext}"), "wb") as f:
            f.write(b"GALLERY-SAMPLE-" + ext.encode() + b"\x00" + os.urandom(size))


def create_item(folder, render_folder, item_id, seed, originals=True, thumbs=True, previews=True, companions=True):
    os.makedirs(render_folder, exist_ok=True)
    if originals:
        make_image(os.path.join(render_folder, f"{item_id}_原图.png"), item_id, 960, 720, seed, label=False)
    if thumbs:
        make_image(os.path.join(render_folder, f"{item_id}_缩略图.jpg"), item_id, 360, 270, seed, label=False)
    if previews:
        make_image(os.path.join(render_folder, f"{item_id}_预览.jpg"), item_id, 760, 570, seed, label=False)
    if companions:
        write_companions(folder, item_id, seed + 7)


def main():
    # Keep previous developer fixtures intact and use the same UID layout as the app.
    os.makedirs(BASE, exist_ok=True)
    root = tempfile.mkdtemp(prefix="gallery-", dir=BASE)
    folder = os.path.join(root, "外置图库", "123456789")
    os.makedirs(os.path.join(root, "PetitPlanet Game", "PetitPlanet_Data", "Persistent", "PhData", "123456789"))
    os.makedirs(os.path.join(folder, "已还原"))
    ids = list(range(1796408034801, 1796408034801 + 36))
    for i, item_id in enumerate(ids):
        create_item(folder, os.path.join(folder, "已还原"), item_id, 1000 + i)

    # Edge cases
    create_item(folder, os.path.join(folder, "已还原"), 1796408034900, 77, originals=False)          # 缺原图
    create_item(folder, os.path.join(folder, "已还原"), 1796408034901, 78, thumbs=False, previews=False)  # 仅原图
    create_item(folder, os.path.join(folder, "已还原"), 1796408034902, 79,
                originals=False, thumbs=False, previews=False)                                  # 仅附属文件
    create_item(folder, os.path.join(folder, "已还原"), 1796408034903, 80, companions=False)        # 仅图片

    # A second UID
    sub = os.path.join(root, "外置图库", "987654321")
    os.makedirs(os.path.join(sub, "已还原"), exist_ok=True)
    for i, item_id in enumerate(range(1796408035001, 1796408035007)):
        create_item(sub, os.path.join(sub, "已还原"), item_id, 2000 + i)

    # Some unrelated files that must be ignored
    with open(os.path.join(folder, "说明.txt"), "w", encoding="utf-8") as f:
        f.write("测试图库：两个 UID 共 46 个编号，附属文件为占位数据。\n")
    with open(os.path.join(folder, "已还原", "cover.jpg"), "wb") as f:
        f.write(b"not a numbered image")

    total = sum(len(files) for _, _, files in os.walk(root))
    size = sum(os.path.getsize(os.path.join(r, n)) for r, _, fs in os.walk(root) for n in fs)
    print(f"created {root}: {total} files, {size/1024/1024:.1f} MB")


if __name__ == "__main__":
    main()
