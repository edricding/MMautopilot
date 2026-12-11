# -*- coding: utf-8 -*-
"""在程序抓到的消息里搜索货币数值，并按类型分析明文/加密"""
import os
import sys
import math
from collections import Counter

try:
    sys.stdout.reconfigure(encoding='utf-8')
except Exception:
    pass

repo = r'E:\Project\GIT\MMautopilot'
ONLY_GAME_PORT = 16000
dump = os.path.join(repo, 'bin', 'packet-dump.txt')

frames = []
with open(dump, 'r', encoding='utf-8', errors='replace') as f:
    for line in f:
        parts = line.replace('\ufeff', '').strip().split('|')
        if len(parts) < 5:
            continue
        ts = parts[0]
        flow = parts[1]
        typ = int(parts[2].split('=')[1])
        ln = int(parts[3].split('=')[1])
        if (':' + str(ONLY_GAME_PORT)) not in parts[1]:
            continue
        try:
            body = bytes.fromhex(parts[4])
        except Exception:
            continue
        frames.append((ts, flow, typ, body))

print('frames:', len(frames))


def entropy(b):
    if not b:
        return 0.0
    c = Counter(b)
    n = len(b)
    return -sum((v / n) * math.log2(v / n) for v in c.values())


print('\n=== 按类型：条数 / 长度 / 平均熵（>6.5 基本是加密）===')
by = {}
for ts, flow, typ, body in frames:
    by.setdefault(typ, []).append(body)
for typ, items in sorted(by.items(), key=lambda kv: -len(kv[1])):
    ents = [entropy(b) for b in items if len(b) > 8]
    avg = sum(ents) / len(ents) if ents else 0
    lens = [len(b) for b in items]
    print('type=%-9d n=%-3d len=%s 熵=%.2f' % (typ, len(items), lens[:6], avg))

TARGET = 339426
print('\n=== 搜索金幣 %d 的各种编码 ===' % TARGET)
pats = {
    'u32le': TARGET.to_bytes(4, 'little'),
    'u32be': TARGET.to_bytes(4, 'big'),
    'u64le': TARGET.to_bytes(8, 'little'),
    'ascii': str(TARGET).encode(),
}
# varint
n = TARGET
vb = bytearray()
while True:
    b = n & 0x7F
    n >>= 7
    vb.append(b | (0x80 if n else 0))
    if not n:
        break
pats['varint'] = bytes(vb)

for name, p in pats.items():
    hit = False
    for ts, flow, typ, body in frames:
        i = body.find(p)
        if i >= 0:
            print('  [%s] type=%d %s %s  偏移=%d' % (name, typ, ts, flow, i))
            s = max(0, i - 24)
            print('       ctx: %s' % body[s:i + 32].hex())
            hit = True
    if not hit:
        print('  [%s] 无命中' % name)

print('\n=== 搜索 银币 4 / 贡品 0 / 分母 100 与 10 的组合（找 0x64=100）===')
for ts, flow, typ, body in frames:
    if len(body) < 8 or typ in (20132, 190006):
        continue
    # 找连续的小整数对（分子, 分母）模式
    for i in range(len(body) - 2):
        v = body[i]
        if body[i + 1] in (100, 10) and v <= 100:
            print('  type=%-9d 偏移%-4d bytes=%s  (%d, %d)' % (typ, i, body[i:i+2].hex(), v, body[i + 1]))
            break
