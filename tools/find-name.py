# -*- coding: utf-8 -*-
"""在抓包数据里搜索角色名（UTF-8 / UTF-16LE），判断名字是明文还是加密"""
import os
import sys

try:
    sys.stdout.reconfigure(encoding='utf-8')
except Exception:
    pass

repo = r'E:\Project\GIT\MMautopilot'
ONLY_GAME_PORT = 16000

TARGETS = ['清蒸魚', '清蒸鱼', '全能天才', 'Mabinogi', 'Madaro']
encs = {}
for t in TARGETS:
    encs[t + '(utf8)'] = t.encode('utf-8')
    encs[t + '(utf16le)'] = t.encode('utf-16-le')

# 1) 原始抓包 capture3.txt（55 个包，端口 16000）
cap = os.path.join(repo, 'tools', 'capture3.txt')
packets = []
if os.path.exists(cap):
    with open(cap, 'r', encoding='utf-8', errors='replace') as f:
        for line in f:
            parts = line.replace('\ufeff', '').strip().split('|')
            if len(parts) < 5:
                continue
            if (':16000') not in parts[1]:
                continue
            try:
                packets.append(bytes.fromhex(parts[4]))
            except Exception:
                pass
print('原始抓包: %d 个包' % len(packets))

# 2) 程序抓的消息 dump（如果存在）
dump = os.path.join(repo, 'bin', 'packet-dump.txt')
frames = []
if os.path.exists(dump):
    with open(dump, 'r', encoding='utf-8', errors='replace') as f:
        for line in f:
            parts = line.replace('\ufeff', '').strip().split('|')
            if len(parts) < 5:
                continue
            try:
                frames.append((parts[2], bytes.fromhex(parts[4])))
            except Exception:
                pass
print('程序消息: %d 条' % len(frames))

print('\n=== 在原始包里搜索 ===')
for name, pat in encs.items():
    hits = [i for i, p in enumerate(packets) if p.find(pat) >= 0]
    if hits:
        print('  %-18s 命中 %d 个包: %s' % (name, len(hits), hits[:5]))

print('\n=== 在程序消息里搜索 ===')
for name, pat in encs.items():
    hits = [(t, i) for i, (t, b) in enumerate(frames) if b.find(pat) >= 0]
    if hits:
        print('  %-18s 命中 %d 条: %s' % (name, len(hits), hits[:5]))

# 3) 附带：搜索任何一个完整的中文 3 字串（UTF-8 三字节汉字）以判断有无文本
print('\n=== 各包里是否存在 CJK UTF-8 文本（3 字节汉字序列）===')
def has_cjk_utf8(b):
    i = 0
    cnt = 0
    while i < len(b) - 2:
        if 0xE4 <= b[i] <= 0xE9 and 0x80 <= b[i+1] <= 0xBF and 0x80 <= b[i+2] <= 0xBF:
            cnt += 1
            i += 3
        else:
            i += 1
    return cnt

for i, p in enumerate(packets):
    c = has_cjk_utf8(p)
    if c >= 2:
        print('  包#%d 有 %d 个汉字序列: %s' % (i, c, p[:60].hex()))
for t, b in frames:
    c = has_cjk_utf8(b)
    if c >= 2:
        print('  %s 有 %d 个汉字序列' % (t, c))
