# -*- coding: utf-8 -*-
"""打印打开面板时段前后的包（含明文包完整内容），并解析帧结构"""
import os
import sys

try:
    sys.stdout.reconfigure(encoding='utf-8')
except Exception:
    pass

tools = r'E:\Project\GIT\MMautopilot\tools'
cap = os.path.join(tools, 'capture3.txt')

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
        ts = parts[0].replace('@', '')
        packets.append((ts, data))

# 打开面板时刻（markers3.txt）
opens = ['13:27:39.812', '13:27:46.843', '13:27:53.737']

print('=== 所有包（时间 / 长度 / 类型 / 载荷预览）===')
for ts, data in packets:
    if len(data) < 8:
        continue
    typ = int.from_bytes(data[0:4], 'little')
    ln = int.from_bytes(data[4:8], 'little')
    body = data[8:]
    near = ''
    for o in opens:
        if abs(ts > o) and ts[:11] == o[:11]:
            near = ' <<< after open ' + o
    txt = body[:40].hex()
    print('%s  len=%-4d type=%-7d body_len=%-4d  %s%s' % (ts, len(data), typ, len(body), txt, near))
