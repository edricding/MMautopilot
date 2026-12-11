# -*- coding: utf-8 -*-
"""从抓包消息里提取可读文本（UTF-8 汉字/ASCII 串），看明文消息里都有什么"""
import os
import sys
import re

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
        typ = int(parts[2].split('=')[1])
        ln = int(parts[3].split('=')[1])
        if (':' + str(ONLY_GAME_PORT)) not in parts[1]:
            continue
        try:
            body = bytes.fromhex(parts[4])
        except Exception:
            continue
        frames.append((typ, ln, body))

def extract_text(b):
    """从字节里抽 UTF-8 文本片段（汉字/字母数字/常见符号）"""
    out = []
    cur = bytearray()
    for byte in b:
        if 0x20 <= byte <= 0x7E or byte >= 0x80:
            cur.append(byte)
        else:
            if len(cur) >= 2:
                out.append(bytes(cur))
            cur = bytearray()
    if len(cur) >= 2:
        out.append(bytes(cur))

    results = []
    for seg in out:
        try:
            s = seg.decode('utf-8')
        except Exception:
            continue
        # 只保留含汉字或较长字母数字的
        cjk = re.findall(r'[\u4e00-\u9fff]', s)
        if len(cjk) >= 1 or len(s) >= 6:
            results.append(s)
    return results

for typ, ln, body in frames:
    if ln < 16:
        continue
    texts = extract_text(body)
    if not texts:
        continue
    print('\n=== type=%d len=%d ===' % (typ, ln))
    for t in texts[:12]:
        print('   %r' % t[:80])
