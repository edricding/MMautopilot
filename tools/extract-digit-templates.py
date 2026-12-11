# -*- coding: utf-8 -*-
"""从已有面板截图自动抽取数字字模（按已知数值顺序标注），存入 templates/panel-digits/"""
import os
import numpy as np
from PIL import Image

repo = r'E:\Project\GIT\MMautopilot'
outdir = os.path.join(repo, 'templates', 'panel-digits')
os.makedirs(outdir, exist_ok=True)

# (图片, 裁剪区域, 期望的数字序列)
SAMPLES = [
    ('bin/panel-now.png', (700, 365, 800, 397), '247346'),
    ('bin/panel-now.png', (1385, 365, 1455, 397), '83100'),
    ('bin/panel-now.png', (730, 505, 800, 537), '110'),
    ('bin/panel-cap.png', (700, 365, 800, 397), '274620'),
    ('bin/panel-cap.png', (1385, 365, 1455, 397), '82100'),
    ('bin/panel-cap.png', (730, 505, 800, 537), '210'),
]

def binarize(crop, th=150):
    a = np.asarray(crop.convert('L')).astype(np.int32)
    return (a >= th).astype(np.uint8)

def segments(mask, min_width=2):
    """列投影分割"""
    colsum = mask.sum(axis=0)
    segs = []
    x = 0
    w = len(colsum)
    while x < w:
        if colsum[x] > 0:
            x1 = x
            while x < w and colsum[x] > 0:
                x += 1
            segs.append((x1, x - 1))
        else:
            x += 1
    # 合并间距过小的段（字符内部间隙）
    merged = []
    for s in segs:
        if merged and s[0] - merged[-1][1] <= 2:
            merged[-1] = (merged[-1][0], s[1])
        else:
            merged.append(list(s))
    return [(a, b) for a, b in merged if (b - a + 1) >= min_width]

def glyph_box(mask, seg):
    x1, x2 = seg
    sub = mask[:, x1:x2 + 1]
    rows = np.where(sub.sum(axis=1) > 0)[0]
    if len(rows) == 0:
        return None
    return (x1, rows.min(), x2, rows.max())

counts = {}
made = 0
for rel, (x1, y1, x2, y2), expect in SAMPLES:
    path = os.path.join(repo, rel)
    if not os.path.exists(path):
        print('missing', rel)
        continue
    img = Image.open(path).convert('RGB')
    # 把裁剪区域向下扩展一点，保证数字完整
    crop = img.crop((x1, y1, x2, y2))
    mask = binarize(crop)
    segs = segments(mask)
    boxes = [glyph_box(mask, s) for s in segs]
    boxes = [b for b in boxes if b is not None]
    if len(boxes) != len(expect):
        print('%s %s: 段数 %d != 期望位数 %d -> 跳过' % (rel, expect, len(boxes), len(expect)))
        continue
    for (bx1, by1, bx2, by2), ch in zip(boxes, expect):
        g = crop.crop((bx1, by1, bx2 + 1, by2 + 1))
        if g.width < 2 or g.height < 4:
            continue
        g = g.resize((20, 28), Image.LANCZOS)
        n = counts.get(ch, 0)
        counts[ch] = n + 1
        g.save(os.path.join(outdir, '%s_%d.png' % (ch, n)))
        made += 1

print('生成字模 %d 个:' % made)
for k in sorted(counts):
    print('  %s: %d 个样本' % (k, counts[k]))
