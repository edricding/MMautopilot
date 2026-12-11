# -*- coding: utf-8 -*-
"""决定性检验：抓包数据体到底是「压缩」还是「加密」
   - 尝试 zlib/gzip/bz2/lzma 解压（多种偏移）
   - 检查是否有 LZ4 特征
   - 统计同一类型多条报文的字节相似度（真加密则几乎无相似）
"""
import os
import sys
import zlib
import gzip
import bz2
import lzma
from collections import Counter

try:
    sys.stdout.reconfigure(encoding='utf-8')
except Exception:
    pass

repo = r'E:\Project\GIT\MMautopilot'
cap = os.path.join(repo, 'tools', 'capture3.txt')

packets = []
with open(cap, 'r', encoding='utf-8', errors='replace') as f:
    for line in f:
        parts = line.replace('\ufeff', '').strip().split('|')
        if len(parts) < 5:
            continue
        try:
            data = bytes.fromhex(parts[4])
        except Exception:
            continue
        packets.append((parts[0].replace('@', ''), data))

print('packets:', len(packets))

# 按类型分组
groups = {}
for ts, d in packets:
    if len(d) < 8:
        continue
    typ = int.from_bytes(d[0:4], 'little')
    body = d[8:]
    groups.setdefault(typ, []).append((ts, body))

print('\n=== 各类型统计 ===')
for typ, items in sorted(groups.items(), key=lambda kv: -len(kv[1])):
    sizes = [len(b) for _, b in items]
    uniq = len(set(b for _, b in items))
    print('type=%-7d count=%-3d sizes=%s  unique_bodies=%d' % (typ, len(items), sizes[:8], uniq))

# 压缩尝试
print('\n=== 压缩格式尝试（所有类型的前 3 条）===')
decoders = [('zlib', lambda b: zlib.decompress(b)),
            ('raw-deflate', lambda b: zlib.decompress(b, -15)),
            ('gzip', lambda b: gzip.decompress(b)),
            ('bz2', lambda b: bz2.decompress(b)),
            ('lzma', lambda b: lzma.decompress(b))]

found = False
for typ, items in groups.items():
    for ts, body in items[:3]:
        for off in range(0, min(8, max(0, len(body) - 2))):
            chunk = body[off:]
            for name, fn in decoders:
                try:
                    out = fn(chunk)
                    if len(out) > 8:
                        print('  HIT type=%d off=%d %s -> %d bytes: %s' % (typ, off, name, len(out), out[:60]))
                        found = True
                except Exception:
                    pass
if not found:
    print('  没有可直接解压的数据（不是 zlib/gzip/bz2/lzma）')

# LZ4 特征：块头通常是大端 4 字节长度，紧跟 token
print('\n=== LZ4 特征检查 ===')
for typ, items in groups.items():
    for ts, body in items[:2]:
        if len(body) >= 5:
            blk = int.from_bytes(body[0:4], 'big')
            tok = body[4]
            lit = tok >> 4
            if blk < 10_000_000 and lit < 16:
                print('  type=%d 可能 LZ4 块: blockSize=%d token=0x%02x' % (typ, blk, tok))

# 相似度：同类型不同报文之间逐字节相同的位置比例
print('\n=== 同类型报文相似度（加密则接近随机 1/256）===')
for typ, items in groups.items():
    if len(items) < 2:
        continue
    a = items[0][1]
    b = items[1][1]
    n = min(len(a), len(b))
    if n == 0:
        continue
    same = sum(1 for i in range(n) if a[i] == b[i])
    print('  type=%-7d 长度 %d/%d  相同字节 %d/%d = %.1f%%' % (typ, len(a), len(b), same, n, same * 100.0 / n))
