# -*- coding: utf-8 -*-
"""尝试把 190007/210012 的数据体当 LZ4 block 解压（自带最小实现，无需三方库）"""
import os
import sys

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


def lz4_block_decompress(src, max_out=1 << 20):
    """LZ4 block 格式解压（无帧头）"""
    out = bytearray()
    i = 0
    n = len(src)
    while i < n:
        token = src[i]; i += 1
        lit_len = token >> 4
        if lit_len == 15:
            while True:
                if i >= n:
                    raise ValueError('truncated lit len')
                b = src[i]; i += 1
                lit_len += b
                if b != 255:
                    break
        if i + lit_len > n:
            raise ValueError('literal overrun')
        out += src[i:i + lit_len]
        i += lit_len
        if i >= n:
            break
        if i + 2 > n:
            raise ValueError('offset overrun')
        offset = src[i] | (src[i + 1] << 8)
        i += 2
        if offset == 0:
            raise ValueError('zero offset')
        match_len = token & 0x0F
        if match_len == 15:
            while True:
                if i >= n:
                    raise ValueError('truncated match len')
                b = src[i]; i += 1
                match_len += b
                if b != 255:
                    break
        match_len += 4
        start = len(out) - offset
        if start < 0:
            raise ValueError('bad offset')
        for _ in range(match_len):
            out.append(out[start])
            start += 1
        if len(out) > max_out:
            raise ValueError('too large')
    return bytes(out)


print('packets:', len(packets))
hits = 0
for ts, d in packets:
    if len(d) < 16:
        continue
    typ = int.from_bytes(d[0:4], 'little')
    body = d[8:]
    # 尾部 4-5 字节可能是校验，逐个尝试截断
    for cut in (0, 1, 4, 5, 8):
        if len(body) - cut < 8:
            continue
        chunk = body[:len(body) - cut] if cut else body
        try:
            out = lz4_block_decompress(chunk)
        except Exception:
            continue
        if len(out) >= 4:
            printable = sum(1 for b in out[:64] if 32 <= b < 127)
            print('  LZ4 OK type=%d %s 压缩 %d -> 解出 %d 字节  head=%s' %
                  (typ, ts, len(chunk), len(out), out[:40].hex()))
            if printable > 8:
                print('       可打印片段:', out[:64])
            hits += 1
            break

print('LZ4 命中:', hits)
