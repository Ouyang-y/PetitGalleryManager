from __future__ import annotations

import math
import os
import random

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont, ImageOps


BASE = os.path.dirname(os.path.abspath(__file__))
FINAL = 1024
S = 2
N = FINAL * S


def sc(value: float) -> int:
    return int(round(value * S))


def rounded_mask(size: tuple[int, int], radius: int) -> Image.Image:
    mask = Image.new("L", size, 0)
    ImageDraw.Draw(mask).rounded_rectangle(
        (0, 0, size[0] - 1, size[1] - 1), radius=radius, fill=255
    )
    return mask


def rgba(color: tuple[int, int, int], alpha: int = 255) -> tuple[int, int, int, int]:
    return color[0], color[1], color[2], alpha


def four_point_star(draw: ImageDraw.ImageDraw, cx: float, cy: float, radius: float,
                    color: tuple[int, int, int], alpha: int = 255, rotation: float = 0.0,
                    waist: float = 0.20) -> None:
    points = []
    for i in range(8):
        angle = rotation + i * math.pi / 4
        r = radius if i % 2 == 0 else radius * waist
        points.append((cx + math.cos(angle) * r, cy + math.sin(angle) * r))
    draw.polygon(points, fill=rgba(color, alpha))


def make_vertical_gradient(size: tuple[int, int], top: tuple[int, int, int],
                           bottom: tuple[int, int, int]) -> Image.Image:
    height = size[1]
    data = np.zeros((height, 1, 3), dtype=np.float32)
    for y in range(height):
        t = y / max(1, height - 1)
        data[y, 0] = np.array(top, dtype=np.float32) * (1 - t) + np.array(bottom, dtype=np.float32) * t
    gradient = Image.fromarray(np.repeat(data.astype(np.uint8), size[0], axis=1), "RGB")
    return gradient.convert("RGBA")


def build_background() -> Image.Image:
    ny, nx = np.mgrid[0:N, 0:N].astype(np.float32)
    nx /= (N - 1)
    ny /= (N - 1)

    c_tl = np.array([13, 17, 44], dtype=np.float32)
    c_tr = np.array([22, 48, 82], dtype=np.float32)
    c_bl = np.array([11, 36, 62], dtype=np.float32)
    c_br = np.array([10, 74, 82], dtype=np.float32)

    top = c_tl[None, None, :] * (1 - nx[..., None]) + c_tr[None, None, :] * nx[..., None]
    bottom = c_bl[None, None, :] * (1 - nx[..., None]) + c_br[None, None, :] * nx[..., None]
    bg = top * (1 - ny[..., None]) + bottom * ny[..., None]

    def radial(cx: float, cy: float, sx: float, sy: float,
               color: tuple[int, int, int], strength: float) -> None:
        nonlocal bg
        glow = np.exp(-(((nx - cx) ** 2) / (2 * sx * sx) + ((ny - cy) ** 2) / (2 * sy * sy)))
        bg += glow[..., None] * np.array(color, dtype=np.float32) * strength

    # Moon halo, cool teal night light, and a restrained violet nebula.
    radial(0.78, 0.18, 0.22, 0.22, (255, 185, 82), 0.20)
    radial(0.16, 0.78, 0.34, 0.36, (49, 179, 175), 0.24)
    radial(0.16, 0.20, 0.30, 0.28, (95, 70, 165), 0.20)
    radial(0.53, 0.96, 0.40, 0.22, (255, 168, 82), 0.12)

    # Gentle vignette.
    radius = np.sqrt((nx - 0.5) ** 2 + (ny - 0.5) ** 2)
    vignette = 1.0 - 0.24 * np.clip((radius - 0.24) / 0.44, 0.0, 1.0)
    bg *= vignette[..., None]

    rng = np.random.default_rng(20261216)
    bg += rng.normal(0.0, 0.75, size=(N, N, 1)).astype(np.float32)
    bg = np.clip(bg, 0, 255).astype(np.uint8)
    return Image.fromarray(bg, "RGB").convert("RGBA")


def add_stars(image: Image.Image) -> None:
    stars = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    glow = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    draw = ImageDraw.Draw(stars)
    glow_draw = ImageDraw.Draw(glow)
    rng = random.Random(117)

    # Fine dust stars.
    for _ in range(105):
        x = rng.uniform(0.02, 0.98) * FINAL
        y = rng.uniform(0.02, 0.96) * FINAL
        r = rng.uniform(0.55, 1.7)
        color = rng.choice([(255, 247, 222), (255, 232, 168), (166, 232, 229)])
        alpha = rng.randint(65, 185)
        draw.ellipse((sc(x - r), sc(y - r), sc(x + r), sc(y + r)), fill=rgba(color, alpha))

    # Brighter pinpoints.
    for _ in range(22):
        x = rng.uniform(0.04, 0.96) * FINAL
        y = rng.uniform(0.04, 0.92) * FINAL
        r = rng.uniform(1.5, 2.8)
        color = rng.choice([(255, 249, 226), (255, 217, 139), (154, 235, 235)])
        alpha = rng.randint(170, 245)
        draw.ellipse((sc(x - r), sc(y - r), sc(x + r), sc(y + r)), fill=rgba(color, alpha))

    sparkles = [
        (148, 126, 20, (255, 244, 211), 238),
        (330, 66, 12, (178, 241, 237), 225),
        (590, 88, 16, (255, 248, 222), 235),
        (930, 300, 11, (255, 219, 146), 225),
        (104, 388, 13, (156, 236, 232), 205),
        (920, 492, 15, (255, 239, 197), 220),
        (112, 866, 14, (255, 217, 143), 220),
        (922, 902, 12, (175, 240, 235), 205),
    ]
    for x, y, radius, color, alpha in sparkles:
        four_point_star(draw, sc(x), sc(y), sc(radius), color, alpha, rotation=-math.pi / 2)
        glow_draw.ellipse(
            (sc(x - radius * 2.6), sc(y - radius * 2.6),
             sc(x + radius * 2.6), sc(y + radius * 2.6)),
            fill=rgba(color, 95),
        )

    # A short shooting-star trace in the upper-left sky.
    draw.line([(sc(228), sc(92)), (sc(280), sc(78))], fill=rgba((255, 239, 196), 95), width=sc(1.5))
    draw.line([(sc(280), sc(78)), (sc(293), sc(74))], fill=rgba((255, 250, 232), 190), width=sc(2.2))
    draw.ellipse((sc(288), sc(69), sc(297), sc(78)), fill=rgba((255, 248, 225), 225))

    glow = glow.filter(ImageFilter.GaussianBlur(sc(15)))
    image.alpha_composite(glow)
    image.alpha_composite(stars)


def add_moon(image: Image.Image) -> None:
    outer_center = (770, 186)
    inner_center = (826, 164)
    outer_r = 149
    inner_r = 134

    outer = Image.new("L", (N, N), 0)
    ImageDraw.Draw(outer).ellipse(
        (sc(outer_center[0] - outer_r), sc(outer_center[1] - outer_r),
         sc(outer_center[0] + outer_r), sc(outer_center[1] + outer_r)), fill=255
    )
    inner = Image.new("L", (N, N), 0)
    ImageDraw.Draw(inner).ellipse(
        (sc(inner_center[0] - inner_r), sc(inner_center[1] - inner_r),
         sc(inner_center[0] + inner_r), sc(inner_center[1] + inner_r)), fill=255
    )
    crescent = ImageChops.subtract(outer, inner)

    # Warm halo behind the moon.
    halo = crescent.filter(ImageFilter.GaussianBlur(sc(23)))
    halo_rgba = Image.new("RGBA", (N, N), (255, 210, 124, 0))
    halo_rgba.putalpha(halo.point(lambda p: int(p * 0.26)))
    image.alpha_composite(halo_rgba)

    # Soft cream-to-gold fill.
    gradient = make_vertical_gradient((N, N), (255, 247, 220), (242, 172, 70))
    gradient.putalpha(crescent)
    image.alpha_composite(gradient)

    # A restrained inner glow on the lower-left thickness of the crescent.
    highlight = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    hd = ImageDraw.Draw(highlight)
    hd.ellipse((sc(610), sc(118), sc(835), sc(310)), fill=(255, 250, 226, 90))
    highlight.putalpha(ImageChops.multiply(highlight.getchannel("A"), crescent))
    image.alpha_composite(highlight)


def build_card(art: Image.Image, card_w: int = 784, card_h: int = 512,
               photo_w: int = 736, photo_h: int = 420, top: int = 22,
               side: int = 24, angle: float = -4.0,
               center: tuple[int, int] = (512, 632)) -> Image.Image:
    cw, ch = sc(card_w), sc(card_h)
    card = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))

    base_mask = rounded_mask((cw, ch), sc(44))
    base = make_vertical_gradient((cw, ch), (255, 249, 235), (247, 232, 207))
    base.putalpha(base_mask)
    card.alpha_composite(base)

    draw = ImageDraw.Draw(card)
    draw.rounded_rectangle(
        (sc(1.5), sc(1.5), cw - sc(1.5), ch - sc(1.5)),
        radius=sc(43), outline=rgba((224, 199, 158), 220), width=sc(2),
    )

    # Photo.
    pw, ph = sc(photo_w), sc(photo_h)
    left, top_px = (cw - pw) // 2, sc(top)
    art_rgb = ImageOps.fit(art, (pw, ph), method=Image.Resampling.LANCZOS).convert("RGBA")
    art_rgb = art_rgb.filter(ImageFilter.UnsharpMask(radius=1.7, percent=70, threshold=2))
    art_mask = rounded_mask((pw, ph), sc(22))
    art_rgb.putalpha(art_mask)
    card.alpha_composite(art_rgb, (left, top_px))
    draw = ImageDraw.Draw(card)
    draw.rounded_rectangle(
        (left, top_px, left + pw - 1, top_px + ph - 1),
        radius=sc(22), outline=rgba((226, 198, 151), 200), width=sc(2),
    )

    # Small gold foil star in the instant-photo bottom margin.
    four_point_star(draw, cw - sc(62), ch - sc(42), sc(12), (238, 177, 72), 235,
                    rotation=-math.pi / 2, waist=0.18)
    draw.ellipse((cw - sc(96), ch - sc(49), cw - sc(85), ch - sc(38)),
                 fill=rgba((94, 178, 187), 205))
    draw.ellipse((cw - sc(110), ch - sc(40), cw - sc(102), ch - sc(32)),
                 fill=rgba((242, 204, 125), 195))

    rotated = card.rotate(angle, resample=Image.Resampling.BICUBIC, expand=True)

    cx, cy = sc(center[0]), sc(center[1])
    paste_x = cx - rotated.width // 2
    paste_y = cy - rotated.height // 2

    # Broad ambient shadow.
    shadow_alpha = rotated.getchannel("A").filter(ImageFilter.GaussianBlur(sc(32)))
    shadow_alpha = shadow_alpha.point(lambda p: int(p * 0.62))
    shadow = Image.new("RGBA", rotated.size, (0, 0, 0, 0))
    shadow.putalpha(shadow_alpha)
    card_layer = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    card_layer.alpha_composite(shadow, (max(0, paste_x + sc(5)), max(0, paste_y + sc(24))))
    card_layer.alpha_composite(rotated, (max(0, paste_x), max(0, paste_y)))
    return card_layer


def make_primary() -> Image.Image:
    art = Image.open(os.path.join(BASE, "reference", "concept-key-art.png")).convert("RGB")
    background = build_background()
    add_stars(background)
    add_moon(background)

    card = build_card(art)
    background.alpha_composite(card)

    # Rounded-square app icon silhouette.
    icon_mask = rounded_mask((N, N), sc(224))
    background.putalpha(icon_mask)

    return background.resize((FINAL, FINAL), Image.Resampling.LANCZOS)


def make_preview(icon: Image.Image) -> Image.Image:
    width, height = 1600, 1000
    preview = make_vertical_gradient((width, height), (10, 15, 31), (18, 27, 49)).convert("RGB")

    def font(path: str, size: int) -> ImageFont.FreeTypeFont:
        return ImageFont.truetype(path, size)

    yahei = r"C:\Windows\Fonts\msyh.ttc"
    yahei_bold = r"C:\Windows\Fonts\msyhbd.ttc"
    segoe = r"C:\Windows\Fonts\segoeui.ttf"

    draw = ImageDraw.Draw(preview)
    draw.text((80, 56), "星布谷地外置图库管理", font=font(yahei_bold, 42), fill=(255, 246, 222))
    draw.text((82, 118), "PetitGalleryManager  ·  月夜相册", font=font(yahei, 20), fill=(143, 166, 197))

    # Large hero icon with a soft, diffused shadow.
    hero_size = 620
    hero = icon.resize((hero_size, hero_size), Image.Resampling.LANCZOS)
    shadow_alpha = hero.getchannel("A").filter(ImageFilter.GaussianBlur(28)).point(lambda p: int(p * 0.55))
    shadow = Image.new("RGBA", hero.size, (0, 0, 0, 0))
    shadow.putalpha(shadow_alpha)
    preview_rgba = preview.convert("RGBA")
    preview_rgba.alpha_composite(shadow, (80 + 10, 190 + 24))
    preview_rgba.alpha_composite(hero, (80, 190))
    preview = preview_rgba.convert("RGB")
    draw = ImageDraw.Draw(preview)
    draw.text((80, 838), "1024 × 1024  /  透明圆角  /  无文字", font=font(yahei, 18), fill=(130, 151, 183))

    sizes = [256, 128, 64, 48, 32, 24, 16]
    for panel_index, (panel_y, heading, panel_fill, heading_fill, label_fill, border) in enumerate([
        (196, "深色背景", (8, 13, 26), (231, 238, 251), (146, 163, 193), (45, 61, 92)),
        (580, "浅色背景", (242, 245, 250), (231, 238, 251), (93, 108, 132), (207, 216, 230)),
    ]):
        panel_x, panel_w, panel_h = 760, 760, 330
        panel = Image.new("RGBA", (width, height), (0, 0, 0, 0))
        pd = ImageDraw.Draw(panel)
        pd.rounded_rectangle(
            (panel_x, panel_y, panel_x + panel_w, panel_y + panel_h),
            radius=26, fill=rgba(panel_fill, 255), outline=rgba(border, 255), width=2,
        )
        preview.paste(panel, (0, 0), panel)
        draw = ImageDraw.Draw(preview)
        draw.text((panel_x + 2, panel_y - 41), heading, font=font(yahei, 19), fill=heading_fill)

        total_width = sum(sizes) + 12 * (len(sizes) - 1)
        x = panel_x + (panel_w - total_width) // 2
        icon_bottom = panel_y + panel_h - 54
        for size in sizes:
            small = icon.resize((size, size), Image.Resampling.LANCZOS)
            top = icon_bottom - size
            preview.paste(small, (x, top), small)
            label = str(size)
            draw.text((x + size / 2, icon_bottom + 22), label, font=font(segoe, 14),
                      fill=label_fill, anchor="mm")
            x += size + 12

    draw.text((80, 934), "PetitGalleryManager  ·  图标", font=font(yahei, 17),
              fill=(118, 139, 173))
    return preview


def save_outputs(image: Image.Image) -> None:
    out_dir = os.path.join(BASE, "output")
    sizes_dir = os.path.join(out_dir, "sizes")
    os.makedirs(out_dir, exist_ok=True)
    os.makedirs(sizes_dir, exist_ok=True)
    image.save(os.path.join(out_dir, "PetitGalleryManager_icon_1024.png"))
    for size in (512, 256, 128, 64, 48, 32, 24, 16):
        image.resize((size, size), Image.Resampling.LANCZOS).save(
            os.path.join(sizes_dir, f"PetitGalleryManager_icon_{size}.png")
        )

    icon_256 = image.resize((256, 256), Image.Resampling.LANCZOS)
    icon_256.save(
        os.path.join(out_dir, "PetitGalleryManager_icon.ico"),
        format="ICO",
        sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)],
    )
    make_preview(image).save(os.path.join(out_dir, "PetitGalleryManager_icon_preview.png"))


if __name__ == "__main__":
    icon = make_primary()
    save_outputs(icon)
