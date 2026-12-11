# -*- coding: utf-8 -*-
"""分析抓包：包结构、熵、是否压缩/加密"""
import os
import math
import zlib

tools = r'E:\Project\GIT\MMautopilot\tools'
cap = os.path.join(tools, 'capture3.txt')
import sys
try:
    sys.stdout.reconfigure(encoding='utf-8')
except Exception:
    pass

packets = []
with open(cap, 'r', encoding='utf-8', errors='replace') as f:
    for line in f:
        parts = line.replace('﻿','').strip().split('|')
        if len(parts) < 5:
            continue
        try:
            data = bytes.fromhex(parts[4])
        except Exception:
            continue
        packets.append((parts[0], parts[1], parts[2], data))


def entropy(b):
    if not b:
        return 0.0
    from collections import Counter
    c = Counter(b)
    n = len(b)
    return -sum((v / n) * math.log2(v / n) for v in c.values())


print('packets:', len(packets))
print()
print('%-16s %-6s %-6s %5s  %-9s %-9s %s' % ('time', 'len', 'dir', 'ent', 'zlib?', 'head8', 'note'))
for ts, elapsed, flow, data in packets[:60]:
    ent = entropy(data)
    z = ''
    for off in range(0, min(8, len(data) - 2)):
        try:
            zlib.decompress(data[off:])
            z = 'deflate@%d' % off
            break
        except Exception:
            pass
    hdr = data[:8].hex()
    note = ''
    if len(data) >= 8:
        typ = int.from_bytes(data[0:4], 'little')
        ln = int.from_bytes(data[4:8], 'little')
        if ln == len(data) - 8 or ln == len(data) - 8 - 4:
            note = 'type=%d len=%d MATCH' % (typ, ln)
        else:
            note = 'type=%d len_field=%d (actual=%d)' % (typ, ln, len(data) - 8)
    print('%-16s %-6d %-6s %5.2f  %-9s %-9s %s' % (ts[:16], len(data), data[:1].hex(), ent, z, hdr, note))
