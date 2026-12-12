# 远程控制 API

给 Cardputer、M5Stack、手机网页之类的小设备用。同一局域网内直接发 HTTP 请求即可，不需要装客户端。

基地址：`http://<电脑局域网IP>:8737`（端口在程序状态栏和「窗口接入」页都能看到，默认 8737）

所有接口都要带 token：`&k=<token>`。token 在状态栏显示（启动参数 `--token=xxx` 可固定，默认每次随机）。

---

## 1. 精简状态（适合小屏幕）

```
GET /api/rc/state?k=TOKEN
```

```json
{
  "ok": true,
  "seq": 42,
  "state": "running",
  "task": "钓鱼 · 自动循环",
  "round": 1,
  "rounds": 3,
  "elapsed": 12,
  "ready": true,
  "gold": 529760,
  "ended": false,
  "endedText": "",
  "last": "找到「钓竿按钮（抛竿）」"
}
```

| 字段 | 说明 |
| --- | --- |
| `seq` | 日志序号，一直递增；跟 `wait` 配合用来只取新日志 |
| `state` | `idle` / `running` / `paused` / `done` / `error` / `stopped` |
| `round` / `rounds` | 当前第几轮 / 总共几轮（`rounds` 为 0 表示无限） |
| `elapsed` | 已运行秒数 |
| `ready` | 是否已完成校验（`false` 时不能启动） |
| `gold` | 当前金币，未读取过是 -1 |
| `ended` | 本次挂机是否已结束 |
| `endedText` | 结束原因，如「队列完成，共 1 个脚本」「手动停止」 |
| `last` | 最新一条日志 |

### 纯文本版（更省流量）

```
GET /api/rc/state.txt?k=TOKEN
```

```
run|钓鱼 · 自动循环|1/3|12s|seq=42|gold=529760|ended=0|找到「钓竿按钮（抛竿）」
```

竖线分隔，依次是：状态码 / 任务名 / 当前轮/总轮 / 已运行秒 / seq / gold / ended / 最新日志。

---

## 2. 实时同步日志（长轮询）

```
GET /api/rc/wait?k=TOKEN&since=<seq>&timeout=25
```

- `since`：上次拿到的 `seq`，只返回比它新的日志
- `timeout`：最多等多少秒，0–30，默认 25

行为：有新日志就立刻返回；没新日志就一直挂着，直到超时；**挂机结束时也会立刻返回**，`ended: true`。

```json
{
  "ok": true,
  "seq": 45,
  "ended": false,
  "endedText": "",
  "lines": ["按键：tab", "找到「上钩鱼图标」…", "点击 1531,1154"],
  "last": "点击 1531,1154"
}
```

小设备上的循环大概是这样（伪代码）：

```cpp
long seq = 0;
while (true) {
  auto r = httpGet("/api/rc/wait?k=" + token + "&since=" + seq + "&timeout=25");
  seq = r.seq;
  for (auto& line : r.lines) showLog(line);
  drawBanner(r.state, r.last);
  if (r.ended) { beep(); showToast(r.endedText); }
}
```

设备离线重连时不用补全历史：`since` 传上次的值，返回的就是期间的新日志；传 0 会拿到最近 300 条。

---

## 3. 挂机结束推送（webhook）

```
GET /api/rc/notify?k=TOKEN&url=http://<设备IP>/notify
```

设置后，本机在挂机结束时（完成 / 手动停止 / 出错）向该地址 POST：

```json
{"event":"done","state":"stopped","task":"钓鱼 · 自动循环","rounds":1,"elapsed":107,"message":"手动停止"}
```

- `url` 传空就是关闭推送
- 地址会存到 `bin/notify-url.txt`，下次启动自动恢复
- 请求超时 5 秒，不发送 `Expect: 100-continue`，ESP32 上普通的 `WebServer` 就能接
- 推送失败只写日志，不影响挂机

Cardputer 上只要开一个 `/notify` 路由，收到就响铃 + 刷屏，不用一直轮询。

---

## 4. 控制（沿用原有接口）

```
GET /api/cmd?c=queue&task=<id1;id2>|loops|gap|retry|seq&k=TOKEN   启动队列
GET /api/cmd?c=start&task=<脚本ID>|loops|gap|retry&k=TOKEN       启动单个脚本
GET /api/cmd?c=stop&k=TOKEN                                       停止
GET /api/cmd?c=pause&k=TOKEN                                      暂停 / 继续
GET /api/cmd?c=verify&k=TOKEN                                     校验（读金币面板）
GET /api/cmd?c=bind&k=TOKEN                                       绑定游戏窗口
GET /api/cmd?c=scan&k=TOKEN                                       重新扫描窗口
```

`queue` 的 `task` 参数：脚本 ID 用 `;` 分隔；`loops` 循环次数（0 = 用脚本默认）；`gap` 每轮间隔秒；`retry` 失败重试次数；`order` 是 `seq` 或 `rand`。

例：

```
curl "http://192.168.50.107:8737/api/cmd?c=queue&task=战斗/tab锁定攻击|5|0|1|seq&k=mmp"
```

ID 里有中文和斜杠，做 URL 编码更稳（空格用 `%20`，`/` 可以直接放，中文建议 UTF-8 百分号编码）。

---

## 5. 推荐设备侧流程

1. 开机：`GET /api/rc/state?k=T` → 显示 ready / 金币
2. 点「开始」：`GET /api/cmd?c=queue&task=...&k=T`
3. 循环：`GET /api/rc/wait?k=T&since=<seq>&timeout=25`
   - 有 `lines` 就滚屏
   - `ended: true` → 响铃、显示 `endedText`
4. 可选：设置一次 `/api/rc/notify`，之后连轮询都可以省掉

---

## 6. 注意

- 只能在局域网访问：程序监听 `0.0.0.0:8737`，公网需要自己做端口映射 / 内网穿透，注意 token 泄露
- 必须完成「校验」才能启动脚本，`ready: false` 时 `queue` 会被拒绝
- 同一时间只有一个 MMAutopilot 实例（单实例锁），端口不会被占用
- 程序退出后 webhook 不会补发；需要可靠通知时，设备侧保留 `ended` 判断
