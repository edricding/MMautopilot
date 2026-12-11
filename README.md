# MMautopilot

玛奇M（Mabinogi Mobile）桌面挂机助手 —— **C# / WPF / WebView2**，纯本地、无注入、不碰游戏协议。

通过 Windows 自带的截图 + OCR + 图像模板识别来「看」游戏画面，用驱动级输入来「点」游戏，
两者都不修改游戏内存、不篡改网络报文。

![主界面](docs/screenshots/main.png)

---

## 为什么是「看屏幕」而不是「读内存 / 抓包」

| 方案 | 可行性 | 代价 |
|---|---|---|
| 读内存 | 需要逆 Unity IL2CPP 结构 | 反作弊检测、随版本失效、封号风险 |
| 抓包解密 | TLS 1.3 + 证书固定 + 自定义二进制协议 | 逆协议工作量以周计、随版本失效、封号风险 |
| **截图 + OCR + 模板匹配**（本方案） | 游戏只要有画面就能读 | 单次读取 3 秒内、不接触游戏内部 |

实测三条货币数据读取稳定命中：金幣 `274,620` ｜ 銀幣 `82/100` ｜ 魔族貢品 `2/10`。

---

## 功能

- **窗口接入**：扫描桌面上的游戏 / 模拟器窗口，手动绑定，实时预览
- **状态校验**：切到游戏 → 点金币图标 → 打开「持有的貨幣」面板 → 读三个数值 → ESC 回主界面
- **脚本库**：`scripts/` 下的 `.mmap` 文件自动发现，支持导入、搜索、执行队列
- **脚本执行器**：`tap / swipe / wait / detect / log / loop / branch` 六类指令，可暂停 / 继续 / 停止
- **远程接口**：局域网 HTTP API（默认 8737），可用 M5Stack Cardputer 等设备遥控
- **拟人化**：点击坐标随机抖动 ±2px、动作前后随机延迟 80~380ms

---

## 界面流程

```
打开 app
  └─ 启动只扫描一次窗口（不自动绑定）

用户点「自动选择」→ 绑定游戏窗口
用户点「校验」  → ① 切游戏到前台
                  ② 模板匹配定位金币图标 → 驱动级点击
                  ③ 截图识别「持有的貨幣」面板
                  ④ 读到数据 → ESC 回主界面
                  ⑤ 显示角色信息 → 解锁「启动脚本」
校验失败 → 提示原因，按钮保持禁用，可重新点击
```

---

## 技术架构

```
┌──────────────────────────────────────────────┐
│  WPF 外壳 (App.cs)                            │
│   ├─ 无边框窗口 + 霓虹描边                       │
│   └─ WebView2 承载界面                          │
│        ↑ 同源 HTTP（http://127.0.0.1:8737/ui）  │
├──────────────────────────────────────────────┤
│  前端 (src/ui)  index.html + app.js + style.css│
│   每 700ms 轮询 /api/status 刷新状态             │
├──────────────────────────────────────────────┤
│  Bridge (App.cs)  ←→  ApiServer (RemoteApi.cs) │
│   校验 / 绑定 / 读面板 / 脚本控制 / 事件流        │
├──────────────────────────────────────────────┤
│  ScriptRunner.cs    .mmap 步骤解释器            │
│  PanelReader.cs     面板读取（图标定位 + 数字）   │
│  HudReader.cs       HUD 图标模板匹配 / 名字等级   │
│  DigitReader.cs     字模识别（兜底）             │
│  Ocr.cs             Windows.Media.Ocr 子进程     │
│  Core.cs            GDI 截图 / 窗口枚举 / 模板匹配│
│  InterceptionInput  驱动级鼠标（推荐）            │
│  Input.cs           系统级鼠标键盘（兜底）        │
└──────────────────────────────────────────────┘
```

---

## 编译

无需 Visual Studio / MSBuild，用系统自带的 `csc.exe` 直接编译：

```powershell
.\build.ps1
```

产物在 `bin\MMautopilot.exe`，并把 `ui / templates / scripts / lib / ocr.ps1` 一并复制过去。

**依赖**：

- .NET Framework 4.8（系统自带）
- WebView2 Runtime（Win10/11 一般已安装）
- `lib\` 下的三个 WebView2 程序集（来自 NuGet 包 `Microsoft.Web.WebView2`）

---

## 驱动级输入（必须）

游戏会过滤 `SendInput` / `mouse_event` / `PostMessage` 这类软件注入的鼠标事件，
所以**必须**安装 Interception 内核驱动，用硬件级事件才能点得动游戏 UI。

```cmd
install-driver.cmd     :: 以管理员身份运行，装完必须重启
```

驱动来源：[oblitum/Interception](https://github.com/oblitum/Interception)（BSD-3）。
`lib\interception.dll` 已随仓库提供；`install-interception.exe` 请从上游 Releases 下载后放进 `driver\`。

装好后程序启动日志里会出现 `interception click screen ...`。

> 如果驱动不可用，程序会退回系统级点击 —— 能点亮按钮，但游戏内 UI 不会响应。

---

## 目录结构

```
src/                 C# 源码
  ui/                网页界面（HTML/CSS/JS）
scripts/            .mmap 挂机脚本
templates/          图像模板（图标 / 面板货币图标 / 数字字模）
lib/                第三方 DLL（WebView2 + Interception）
docs/               脚本格式、远程 API 文档
assets/icon/        应用图标
build.ps1           编译脚本
ocr.ps1             WinRT OCR 辅助脚本
install-driver.cmd  Interception 驱动安装
```

---

## 脚本格式

见 [docs/script-format.md](docs/script-format.md)。示例：

```json
{
  "format": "mmap",
  "version": 1,
  "id": "selftest",
  "name": "自检 · 执行器测试",
  "loop": { "times": 3, "intervalSec": 1 },
  "steps": [
    { "op": "log", "message": "开始" },
    { "op": "wait", "ms": 600 },
    { "op": "loop", "times": 3, "steps": [
      { "op": "tap", "x": 640, "y": 520, "desc": "点击目标" },
      { "op": "wait", "ms": 800 }
    ]}
  ]
}
```

---

## 远程 API

```bash
GET /api/status                       # 完整状态 JSON
GET /api/preview                      # 当前游戏画面 PNG
GET /api/cmd?c=bind&k=TOKEN           # 绑定游戏窗口
GET /api/cmd?c=verify&k=TOKEN         # 执行校验
GET /api/cmd?c=start&task=ID&k=TOKEN  # 启动脚本
GET /api/cmd?c=pause|stop&k=TOKEN     # 暂停 / 停止
```

Token 启动时用 `--token=xxx` 指定，为空则不校验。

---

## 已知限制

- 目前仅适配 **1600×1200 窗口模式**（模板按该分辨率采集，其他分辨率需重新采集模板）
- 角色名偶尔会少识别一个字（HUD 双行小字号）
- 脚本坐标需按自己屏幕采集；内置示例为占位坐标

---

## 声明

仅供个人学习与自动化研究。使用挂机程序可能违反游戏服务条款，账号风险由使用者自行承担。

---

## 仓库维护

```powershell
.\sync.ps1                       # 自动生成提交信息并推送
.\sync.ps1 "fix: 修复面板读取"    # 使用自定义提交信息
```