<div align="center">
  <img src="assets/icon/icon-256.png" width="128" alt="MMAutopilot duck logo">
  <h1>MMAutopilot</h1>
  <p>A Windows auto-farm companion for <b>Mabinogi Mobile</b> (瑪奇 Mobile).</p>
  <p>
    <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D6">
    <img alt=".NET" src="https://img.shields.io/badge/.NET%20Framework-4.8-512BD4">
    <img alt="UI" src="https://img.shields.io/badge/UI-WPF%20%2B%20WebView2-6D3BF5">
    <img alt="Build" src="https://img.shields.io/badge/build-csc.exe%20only-success">
  </p>
  <p><a href="#english">English</a> · <a href="#中文">中文</a></p>
</div>

---

<a id="english"></a>

## English

MMAutopilot runs the boring parts of a Mabinogi Mobile session for you: opening the skill panel, walking to a gatherable, and waiting out timers. It works by looking at the screen, not by touching the network.

You bind the game window once, hit verify, and the app reads your gold, silver, and dungeon entry counts from the currency panel. From there, a script library does the clicking. The library is a plain folder tree on disk, so grouping scripts is the same as grouping files in Explorer.

### What's inside

- **Window binding** — pick the game window from a list, or let it find `UnityWndClass` for you.
- **Panel reading** — finds the three currency icons with template matching, then reads values with a self-trained digit font. Gold is cross-checked between two readers so a half-read number never reaches the screen.
- **Script library** — `.mmap` files in `scripts/`, folders become collapsible nodes. One script per variant (one tree type, one route) beats a wall of dropdowns.
- **Folder grouping** — `scripts/伐木/雷擊樹.mmap` shows up as 伐木 → 雷擊樹 in the list.
- **Script recorder (MMRecorder)** — a separate small app. Press F9, play the game normally, press F10, fill in the metadata, save. It turns your clicks, drags, wheel scrolls and key presses into a replayable script with the original timing.
- **Docked mini window** — the main window can shrink into a 320 px strip that sticks to the left side of the game and follows it around, so the game stays visible while you pick scripts.
- **Log panel** — every action the app takes is printed with a timestamp. Open it from the status bar when something looks wrong.
- **HTTP control** — the app serves a small local API on `127.0.0.1:8737` (token-protected) so you can drive it from another window or a script.

### Requirements

- Windows 10 or 11, 64-bit
- .NET Framework 4.8 (ships with Windows 10 1903+ and Windows 11)
- WebView2 Runtime (already on most Windows installs, otherwise grab it from Microsoft)
- The game running **windowed**, not full-screen exclusive
- The Interception driver, only if you want driver-level mouse input that survives losing focus

### Build and run

```bat
git clone https://github.com/edricding/MMAutopilot.git
cd MMAutopilot
build.ps1
```

`build.ps1` calls the `csc.exe` that's already in Windows. No Visual Studio, no MSBuild, no NuGet restore. It writes both `bin\MMAutopilot.exe` and `bin\MMRecorder.exe`, then sanity-checks that every `.mmap` file made it into `bin\scripts`.

```bat
run.cmd
```

Or launch `bin\MMAutopilot.exe` directly. The app stays above other windows, so the game can sit next to it.

### First run

1. Open the game, log in, sit on the main screen.
2. In the app: **窗口接入** → scan → pick the game window → **绑定此窗口**.
3. Click **校验**. The app opens the currency panel, reads it, closes it, and shows your gold, silver, and tribute counts.
4. Go to **脚本库**, expand a folder, tick a script, set loops and interval, then hit **开始挂机**.

If verification fails, the app says so and leaves the game untouched. It won't keep clicking while blind.

### Recording your own script

Recordings are usually faster than writing coordinates by hand.

1. Open **MMRecorder.exe**.
2. Press **F9**, then play the game the way you want it replayed.
3. Press **F10**.
4. Click **保存脚本**, fill in name, type, author, description, and pick a folder. Save into the app's `scripts` folder if you want it in the library right away.

The recorder captures mouse moves, clicks, drags, wheel scrolls and keystrokes with millisecond timing, and converts the screen coordinates into coordinates relative to the game window, so a replay still lines up after you move the window.

### Script format

A `.mmap` file is JSON:

```json
{
  "id": "伐木/雷擊樹",
  "name": "伐木 · 雷擊樹（Lv.30）",
  "type": "生活技能",
  "loop": { "times": 3, "intervalSec": 30 },
  "steps": [
    { "op": "key", "key": "c" },
    { "op": "wait", "ms": 1200 },
    { "op": "tap", "x": 102, "y": 566, "desc": "生活技能" },
    { "op": "scroll", "x": 1200, "y": 900, "delta": -120, "times": 3 },
    { "op": "swipe", "x1": 800, "y1": 700, "x2": 400, "y2": 400, "ms": 300 }
  ]
}
```

| Step | Does |
| --- | --- |
| `tap` | Click at game-window coordinates |
| `swipe` | Drag from one point to another |
| `scroll` | Hover a point, spin the wheel |
| `key` | Send a single key to the game window |
| `wait` | Sleep for N ms |
| `ask` | Show a dropdown, wait for the user, stop everything if they cancel |
| `loop` | Repeat a nested step list |
| `detect` / `branch` | Template check, then take one of two paths |

Coordinates are relative to the game window's client area, so they survive moving the window but not changing its size.

### Repository layout

```
src/            C# sources (app, script runner, panel reader, recorder)
src/ui/         HTML/CSS/JS for the main window
src/recorder/   the separate MMRecorder app and its UI
scripts/        script library, one folder per activity
templates/      icon and digit templates used for panel reading
tools/          capture and analysis helpers from the reverse-engineering phase
lib/            WebView2, Interception and WinDivert binaries
build.ps1       compiles everything with csc.exe
```

### Things worth knowing

- Reading the currency panel is OCR and template matching. It is reliable at the game's default window size and gets shaky if you scale the UI heavily.
- Packet capture was the first approach and it dead-ended: the interesting server frames are encrypted with a per-session key. The code is still in `tools/` for anyone curious.
- Scripts are just files. Rename them, move them between folders, edit them in a text editor. The app reloads on directory change.
- This is a personal project for one game and one account. Expect rough edges, and check the game's terms of service before using it for long stretches.

---

<a id="中文"></a>

## 中文

MMAutopilot 帮你做玛奇 Mobile 里那些重复的动作：开技能面板、走到采集点、等计时器。它是靠看屏幕工作的，不碰网络。

绑定一次游戏窗口，点校验，程序会打开货币面板读出错币、金幣和魔族貢品。之后交给脚本库去点。脚本库就是磁盘上的普通文件夹，用资源管理器怎么整理，界面上就是怎么分组。

### 里面有什么

- **窗口绑定**：从列表里挑游戏窗口，或者让它自己找 `UnityWndClass`。
- **面板读取**：模板匹配定位三个货币图标，再用自建的数字字模读数值。金幣由两路识别交叉验证，读不准就放弃，不会把半截数字显示出来。
- **脚本库**：`scripts/` 下的 `.mmap` 文件，子文件夹在界面上是可展开的节点。一个变体一个脚本（一种树、一条路线），比一堆下拉框省事。
- **文件夹分组**：`scripts/伐木/雷擊樹.mmap` 在列表里就是 伐木 → 雷擊樹。
- **脚本录制器（MMRecorder）**：独立小软件。按 F9 开始，正常玩，按 F10 停，填好信息保存。你点过的位置、拖拽、滚轮、按键连同时间间隔都会变成可回放的脚本。
- **吸附小窗**：主窗口能收成 320px 宽的一条，贴在游戏窗口左边跟着走，选脚本的时候游戏画面还看得见。
- **运行日志**：每一步操作都带时间戳。觉得哪里不对，从状态栏打开日志看。
- **HTTP 控制**：程序在 `127.0.0.1:8737` 开了个本地接口（带 token），可以用别的窗口或者脚本遥控它。

### 运行环境

- Windows 10 或 11，64 位
- .NET Framework 4.8（Windows 10 1903 以后自带）
- WebView2 运行时（大多数 Windows 上已经有，没有就去微软官网装）
- 游戏用**窗口模式**跑，别用独占全屏
- Interception 驱动只在需要"失焦也能点"的驱动级鼠标时才用

### 编译和启动

```bat
git clone https://github.com/edricding/MMAutopilot.git
cd MMAutopilot
build.ps1
```

`build.ps1` 用的是 Windows 自带的 `csc.exe`，不需要 Visual Studio、MSBuild 或 NuGet 还原。编译出 `bin\MMAutopilot.exe` 和 `bin\MMRecorder.exe`，最后会核对 `bin\scripts` 里的 `.mmap` 数量和源目录一致，对不上就直接报错。

```bat
run.cmd
```

也可以直接开 `bin\MMAutopilot.exe`。程序默认置顶，游戏放旁边就行。

### 第一次用

1. 打开游戏，登录，停在主界面。
2. 程序里进 **窗口接入** → 扫描 → 选游戏窗口 → **绑定此窗口**。
3. 点 **校验**。程序会打开货币面板、读数、关掉面板，然后把金币、银币、贡品数量显示出来。
4. 进 **脚本库**，展开文件夹，勾选脚本，设好循环次数和间隔，点 **开始挂机**。

校验失败时程序会直接说失败，不会在没读通的情况下继续乱点。

### 录制自己的脚本

录制通常比手写坐标快。

1. 打开 **MMRecorder.exe**。
2. 按 **F9**，然后按你希望被回放的方式玩。
3. 按 **F10**。
4. 点 **保存脚本**，填名称、类型、作者、描述，选保存文件夹。想让它直接出现在脚本库里，就存到程序的 `scripts` 目录。

录制器会记下鼠标移动、点击、拖拽、滚轮和按键，连时间间隔一起记。屏幕坐标会自动换算成游戏窗口内的相对坐标，所以窗口挪了位置，回放依然对得上。

### 脚本格式

`.mmap` 就是 JSON：

```json
{
  "id": "伐木/雷擊樹",
  "name": "伐木 · 雷擊樹（Lv.30）",
  "type": "生活技能",
  "loop": { "times": 3, "intervalSec": 30 },
  "steps": [
    { "op": "key", "key": "c" },
    { "op": "wait", "ms": 1200 },
    { "op": "tap", "x": 102, "y": 566, "desc": "生活技能" },
    { "op": "scroll", "x": 1200, "y": 900, "delta": -120, "times": 3 },
    { "op": "swipe", "x1": 800, "y1": 700, "x2": 400, "y2": 400, "ms": 300 }
  ]
}
```

| 步骤 | 作用 |
| --- | --- |
| `tap` | 在游戏窗口坐标处点击 |
| `swipe` | 从一点拖到另一点 |
| `scroll` | 移到某点后滚轮 |
| `key` | 向游戏窗口发送单个按键 |
| `wait` | 等待 N 毫秒 |
| `ask` | 弹出下拉选择，等用户确认；点取消就停掉整个脚本 |
| `loop` | 重复一组子步骤 |
| `detect` / `branch` | 模板检测后走两条分支之一 |

坐标是相对游戏窗口客户区的，所以移动窗口不会失效，但改窗口大小会。

### 仓库结构

```
src/            C# 源码（主程序、脚本执行器、面板识别、录制器）
src/ui/         主窗口的 HTML/CSS/JS
src/recorder/   独立的 MMRecorder 程序及其界面
scripts/        脚本库，一个活动一个文件夹
templates/      面板识别用的图标和数字字模
tools/          逆向阶段留下的抓包和分析脚本
lib/            WebView2、Interception、WinDivert 等二进制
build.ps1       用 csc.exe 编译全部
```

### 一些实话

- 读货币面板靠的是 OCR 加模板匹配。游戏默认窗口尺寸下比较稳，UI 缩放拉得太大就开始飘。
- 最早试过抓包，走不通：有用的服务器帧用了会话级加密。相关代码还留在 `tools/` 里，供参考。
- 脚本就是文件。改名、挪文件夹、用记事本改都行，目录一变程序会自己重新读。
- 这是个只服务于一个游戏、一个账号的个人项目。别指望处处打磨过，长时间挂机之前先看看游戏的用户协议。

---

<div align="center">
  <sub>Built with csc.exe, WebView2, and a duck.</sub>
</div>
