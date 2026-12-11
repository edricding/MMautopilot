# -*- coding: utf-8 -*-
"""逐帧检查：按 flow 分组，找出含可读文本（汉字/字母）的游戏消息"""
import os
import re
import sys

try:
    sys.stdout.reconfigure(encoding='utf-8')
except Exception:
    pass

repo = r'E:\Project\GIT\MMautopilot'
dump = os.path.join(repo, 'bin', 'packet-dump.txt')

rows = []
with open(dump, 'r', encoding='utf-8', errors='replace') as f:
    for line in f:
        p = line.replace('\ufeff', '').strip().split('|')
        if len(p) < 5:
            continue
        try:
            body = bytes.fromhex(p[4])
        except Exception:
            continue
        rows.append({'ts': p[0], 'flow': p[1], 'type': int(p[2].split('=')[1]),
                     'len': int(p[3].split('=')[1]), 'body': body})

print('总消息:', len(rows))

print('\n=== 各 flow 的消息数 ===')
flows = {}
for r in rows:
    flows[r['flow']] = flows.get(r['flow'], 0) + 1
for fl, n in sorted(flows.items(), key=lambda kv: -kv[1]):
    print('  %-45s %d 条' % (fl, n))


def readable_utf8(b):
    """抽 UTF-8 可读片段"""
    out = []
    cur = bytearray()
    for byte in b:
        if 0x20 <= byte <= 0x7E or 0xE0 <= byte <= 0xEF or 0x80 <= byte <= 0xBF:
            cur.append(byte)
        else:
            if len(cur) >= 3:
                out.append(bytes(cur))
            cur = bytearray()
    if len(cur) >= 3:
        out.append(bytes(cur))
    res = []
    for s in out:
        try:
            t = s.decode('utf-8')
        except Exception:
            continue
        if re.search(r'[\u4e00-\u9fff]{1,}|[A-Za-z]{4,}', t):
            res.append(t)
    return res


print('\n=== 含可读文本的消息 ===')
for r in rows:
    if r['len'] < 8:
        continue
    txt = readable_utf8(r['body'])
    if not txt:
        continue
    print('\n  %s  %s  type=%d len=%d' % (r['ts'], r['flow'], r['type'], r['len']))
    for t in txt[:6]:
        print('      %r' % t[:100])
