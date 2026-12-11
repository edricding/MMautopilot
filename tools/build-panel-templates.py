# -*- coding: utf-8 -*-
"""从面板截图抽取白色粗体数字字模（改进版：按高度过滤逗号/斜杠，按宽度过滤杂质）"""
import os
import numpy as np
from PIL import Image

repo = r'E:\Project\GIT\MMautopilot'
outdir = os.path.join(repo, 'templates', 'panel-digits')
os.makedirs(outdir, exist_ok=True)


def white_mask(crop, th=150):
    g = np.asarray(crop.convert('L')).astype(np.int32)
    return (g >= th).astype(np.uint8)


def segments(mask):
    cols = mask.sum(axis=0)
    segs, x = [], 0
    while x < len(cols):
        if cols[x] > 0:
            x1 = x
            while x < len(cols) and cols[x] > 0:
                x += 1
            segs.append([x1, x - 1])
        else:
            x += 1
    return segs


def glyphs(crop):
    """返回白体数字的字形（已过滤逗号/斜杠/杂质）"""
    mask = white_mask(crop)
    out = []
    for (x1, x2) in segments(mask):
        sub = mask[:, x1:x2 + 1]
        rows = np.where(sub.sum(axis=1) > 0)[0]
        if len(rows) == 0:
            continue
        y1, y2 = rows.min(), rows.max()
        h, w = y2 - y1 + 1, x2 - x1 + 1
        if h < 10 or w > 14:          # 太矮=逗号/斜杠底；太宽=杂质
            continue
        out.append(crop.crop((x1, y1, x2 + 1, y2 + 1)).resize((16, 22), Image.LANCZOS))
    return out


# 图片 -> [(行中心 y, x 范围, 期望数字串)]
JOBS = {
    'bin/panel-cap2.png': [
        (375, (660, 860), '1783528'),   # 金幣 1,783,528
        (375, (1320, 1430), '73'),      # 銀幣分子 73
        (555, (720, 800), '1'),         # 魔族貢品分子 1
        (230, (660, 860), '738'),       # 上一行（套組點數等）待 OCR 确认，先跳过
    ],
    'bin/panel-now.png': [
        (374, (690, 810), '247346'),    # 金幣 247,346
        (374, (1380, 1450), '83'),      # 銀幣分子 83
        (515, (730, 800), '1'),         # 魔族貢品分子 1
        (239, (725, 790), '1070'),      # M幣 1,070
        (239, (1385, 1460), '13986'),   # 德卡 13,986
    ],
}

# 先只跑明确已知的两张图
JOBS['bin/panel-cap2.png'] = JOBS['bin/panel-cap2.png'][:3]

counts, made = {}, 0
for rel, rows in JOBS.items():
    path = os.path.join(repo, rel)
    if not os.path.exists(path):
        print('缺少', rel)
        continue
    img = Image.open(path).convert('RGB')
    for (cy, (x1, x2), expect) in rows:
        crop = img.crop((x1, cy - 18, x2, cy + 18))
        gs = glyphs(crop)
        if len(gs) != len(expect):
            print('%-18s y=%-4d 期望 %s(%d) 实际 %d -> 跳过' %
                  (os.path.basename(rel), cy, expect, len(expect), len(gs)))
            continue
        for g, ch in zip(gs, expect):
            n = counts.get(ch, 0); counts[ch] = n + 1
            g.save(os.path.join(outdir, '%s_%d.png' % (ch, n)))
            made += 1
        print('%-18s y=%-4d %s ✓ 提取 %d' % (os.path.basename(rel), cy, expect, len(gs)))

print('\n共 %d 个字模' % made)
for k in sorted(counts):
    print('  %s: %d' % (k, counts[k]))
missing = [d for d in '0123456789' if d not in counts]
print('缺失:', missing if missing else '无')
