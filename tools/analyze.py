# -*- coding: utf-8 -*-
"""分析抓包文件：查找指定数值的各种编码 + 打印包结构"""
import sys
import re
import os

tools = r'E:\Project\GIT\MMautopilot\tools'
cap = os.path.join(tools, 'capture3.txt')

packets = []
with open(cap, 'r', encoding='utf-8', errors='replace') as f:
    for line in f:
        line = line.strip()
        if not line:
            continue
        parts = line.split('|')
        if len(parts) < 5:
            continue
        ts = parts[0]
        flow = parts[2]
        hexdata = parts[4]
        try:
            data = bytes.fromhex(hexdata)
        except Exception:
            continue
        packets.append((ts, flow, data))

print('packets:', len(packets))

def encodings(v):
    out = []
    out.append(('u32le', v.to_bytes(4, 'little') if 0 <= v < 2**32 else None))
    out.append(('u32be', v.to_bytes(4, 'big') if 0 <= v < 2**32 else None))
    out.append(('u64le', v.to_bytes(8, 'little') if 0 <= v < 2**64 else None))
    out.append(('u16le', v.to_bytes(2, 'little') if 0 <= v < 2**16 else None))
    # varint
    n = v
    buf = bytearray()
    while True:
        b = n & 0x7F
        n >>= 7
        if n:
            buf.append(b | 0x80)
        else:
            buf.append(b)
            break
    out.append(('varint', bytes(buf)))
    out.append(('ascii', str(v).encode()))
    return [(k, b) for k, b in out if b]

values = []
for a in sys.argv[1:]:
    try:
        values.append(int(a))
    except ValueError:
        pass
if not values:
    values = [251705, 1070, 13986, 83]

for v in values:
    print('\n=== search %d ===' % v)
    for name, pat in encodings(v):
        for i, (ts, flow, data) in enumerate(packets):
            idx = data.find(pat)
            if idx >= 0:
                print('  [%s] packet#%d %s %s  at offset %d' % (name, i, ts, flow, idx))
                s = max(0, idx - 24)
                e = min(len(data), idx + 24)
                print('      ctx: %s' % data[s:e].hex())
                break
