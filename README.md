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

MMAutopilot handles the repetitive parts of a Mabinogi Mobile session: opening the skill panel, walking to a gatherable, waiting out timers. It works from the screen: no packet sniffing involved.

You bind the game window once and run a verification pass. The app opens the currency panel, reads your gold, silver, and dungeon entry counts, then closes it. After that, a script library does the clicking. The library is a folder tree on disk, so grouping scripts works the way grouping files works in Explorer.

### What it does

| Feature | Detail |
| --- | --- |
| Window binding | Pick the game window from a list, or let the app find `UnityWndClass` on its own. |
| Panel reading | Template matching locates the three currency icons. Values come from a self-trained digit font. Gold is read twice by different methods and only accepted when both agree. |
| Script library | `.mmap` files under `scripts/`. Subfolders become collapsible nodes in the UI. |
| Folder grouping | `scripts/伐木/雷擊樹.mmap` shows up as 伐木 → 雷擊樹. |
| Script recorder | A separate small app, MMRecorder. Press F9, play normally, press F10, fill in a few fields, save. Your clicks, drags, wheel scrolls, and key presses become a replayable script with the original timing. |
| Docked mini window | The main window can shrink to a 320 px strip that sticks to the left side of the game and follows it around, so the game stays visible while you pick scripts. |
| Log panel | Every action is printed with a timestamp. Open it from the status bar when something looks off. |
| HTTP control | The app serves a token-protected local API on `127.0.0.1:8737`, so another window or a script can drive it. |

### Requirements

- Windows 10 or 11, 64-bit
- .NET Framework 4.8 (included with Windows 10 1903 and later, and with Windows 11)
- WebView2 Runtime (most Windows installs have it; otherwise get it from Microsoft)
- The game running windowed, not in exclusive full screen
- The Interception driver, only if you want driver-level mouse input that keeps working when the game loses focus

### Build and run

```bat
git clone https://github.com/edricding/MMAutopilot.git
cd MMAutopilot
build.ps1
```

`build.ps1` calls the `csc.exe` that ships with Windows. No Visual Studio, no MSBuild, no NuGet restore. It builds `bin\MMAutopilot.exe` and `bin\MMRecorder.exe`, then checks that every `.mmap` file reached `bin\scripts`.

```bat
run.cmd
```

You can also launch `bin\MMAutopilot.exe` directly. The window stays on top by default, so the game fits next to it.

### First run

1. Open the game, log in, and stay on the main screen.
2. In the app: **窗口接入** → scan → select the game window → **绑定此窗口**.
3. Click **校验**. The app opens the currency panel, reads it, closes it, and shows your gold, silver, and tribute counts.
4. Go to **脚本库**, expand a folder, tick a script, set loops and interval, then click **开始挂机**.

If verification fails, the app says so and leaves the game alone. It will not keep clicking blind.

### Recording your own script

Recording is usually faster than writing coordinates by hand.

1. Open **MMRecorder.exe**.
2. Press **F9**, then play the way you want it replayed.
3. Press **F10**.
4. Click **保存脚本**, fill in name, type, author, and description, pick a folder, and save. Save into the app's `scripts` folder if you want it in the library right away.

The recorder captures mouse moves, clicks, drags, wheel scrolls, and keystrokes with millisecond timing. Screen coordinates are converted into coordinates relative to the game window, so a replay still lines up after you move the window.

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

| Step | Action |
| --- | --- |
| `tap` | Click at game-window coordinates |
| `swipe` | Drag from one point to another |
| `scroll` | Hover a point, spin the wheel |
| `key` | Send a single key to the game window |
| `wait` | Sleep for N milliseconds |
| `ask` | Show a dropdown and wait; cancelling stops the whole script |
| `loop` | Repeat a nested step list |
| `detect` / `branch` | Template check, then take one of two paths |

Coordinates are relative to the game window's client area, so moving the window does not break them. Resizing the window does.

### Repository layout

```
src/            C# sources (app, script runner, panel reader, recorder)
src/ui/         HTML/CSS/JS for the main window
src/recorder/   the separate MMRecorder app and its UI
scripts/        script library, one folder per activity
templates/      icon and digit templates used for panel reading
tools/          small debug helpers (api.cmd, template capture)
docs/           script format + remote control API (Cardputer 等设备)
lib/            WebView2, Interception and WinDivert binaries
build.ps1       compiles everything with csc.exe
```

### Notes

Panel reading depends on OCR and template matching. It works well at the game's default window size and gets unreliable once you scale the UI far from default.

Packet capture was the first approach and it went nowhere. The server frames that carry names, currency, and damage are encrypted with a per-session key. The sniffing experiments were not kept.

Scripts are plain files. Rename them, move them between folders, edit them in a text editor. The app reloads when the directory changes.

This is a personal project built for one game and one account. Expect rough edges. Read the game's terms of service before running it for long stretches.

---

<a id="中文"></a>

## 中文

MMAutopilot 接手玛奇 Mobile 里那些重复的操作：开技能面板、走到采集点、等计时器。它读的是屏幕，不碰网络。

绑定一次游戏窗口，跑一次校验。程序会打开货币面板，读出错币、金幣和魔族贡品，然后关掉面板。之后交给脚本库点。脚本库就是磁盘上的文件夹树，资源管理器里怎么分文件夹，界面上就是怎么分组。

### 功能

| 功能 | 说明 |
| --- | --- |
| 窗口绑定 | 从列表里挑游戏窗口，或者让程序自己找 `UnityWndClass`。 |
| 面板读取 | 模板匹配定位三个货币图标，数值用自建的数字字模读出。金幣用两种方式各读一遍，两边一致才算数。 |
| 脚本库 | `scripts/` 下的 `.mmap` 文件，子文件夹在界面上是可展开的节点。 |
| 文件夹分组 | `scripts/伐木/雷擊樹.mmap` 显示成 伐木 → 雷擊樹。 |
| 脚本录制 | 独立小软件 MMRecorder。按 F9 开始，正常玩，按 F10 停，填几项信息保存。点过的位置、拖拽、滚轮、按键连同时间间隔都会变成可回放的脚本。 |
| 吸附小窗 | 主窗口能收成 320px 宽的一条，贴在游戏窗口左边跟着走，选脚本时游戏画面还看得见。 |
| 运行日志 | 每步操作带时间戳。觉得哪里不对，从状态栏打开日志。 |
| HTTP 控制 | 程序在 `127.0.0.1:8737` 开了带 token 的本地接口，别的窗口或脚本可以遥控它。 |

### 运行环境

- Windows 10 或 11，64 位
- .NET Framework 4.8（Windows 10 1903 以后和 Windows 11 自带）
- WebView2 运行时（多数 Windows 已有，没有就去微软官网装）
- 游戏用窗口模式跑，别用独占全屏
- Interception 驱动只在需要“失焦也能点”的驱动级鼠标时才装

### 编译和启动

```bat
git clone https://github.com/edricding/MMAutopilot.git
cd MMAutopilot
build.ps1
```

`build.ps1` 用 Windows 自带的 `csc.exe`，不需要 Visual Studio、MSBuild 或 NuGet 还原。编译出 `bin\MMAutopilot.exe` 和 `bin\MMRecorder.exe`，最后核对 `bin\scripts` 里的 `.mmap` 数量和源目录一致，对不上就报错。

```bat
run.cmd
```

也可以直接开 `bin\MMAutopilot.exe`。程序默认置顶，游戏放旁边就行。

### 第一次用

1. 打开游戏，登录，停在主界面。
2. 程序里进 **窗口接入** → 扫描 → 选游戏窗口 → **绑定此窗口**。
3. 点 **校验**。程序打开货币面板、读数、关掉面板，然后把金币、银币、贡品数量显示出来。
4. 进 **脚本库**，展开文件夹，勾选脚本，设好循环次数和间隔，点 **开始挂机**。

校验失败时程序会直接说失败，不会在没读通的情况下继续乱点。

### 录制自己的脚本

录制通常比手写坐标快。

1. 打开 **MMRecorder.exe**。
2. 按 **F9**，然后按你希望被回放的方式玩。
3. 按 **F10**。
4. 点 **保存脚本**，填名称、类型、作者、描述，选保存文件夹。想让它直接出现在脚本库里，就存到程序的 `scripts` 目录。

录制器会记下鼠标移动、点击、拖拽、滚轮和按键，连时间间隔一起记。屏幕坐标会自动换算成游戏窗口内的相对坐标，窗口挪了位置，回放依然对得上。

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
| `ask` | 弹出下拉选择并等待，点取消会停掉整个脚本 |
| `loop` | 重复一组子步骤 |
| `detect` / `branch` | 模板检测后走两条分支之一 |

坐标相对游戏窗口客户区，移动窗口不会失效，改窗口大小会。

### 仓库结构

```
src/            C# 源码（主程序、脚本执行器、面板识别、录制器）
src/ui/         主窗口的 HTML/CSS/JS
src/recorder/   独立的 MMRecorder 程序及其界面
scripts/        脚本库，一个活动一个文件夹
templates/      面板识别用的图标和数字字模
tools/          调试小工具（api.cmd、截图模板工具）
lib/            WebView2、Interception、WinDivert 等二进制
build.ps1       用 csc.exe 编译全部
```

### 备注

面板识别靠 OCR 加模板匹配。游戏默认窗口尺寸下比较稳，UI 缩放拉得太大就开始飘。

最早试过抓包，走不通。带名字、货币和伤害的服务器帧用了会话级加密。抓包实验没有保留。

脚本就是文件。改名、挪文件夹、用记事本改都行，目录一变程序会自己重新读。

这是个只服务于一个游戏、一个账号的个人项目，别指望处处打磨过。长时间挂机之前，先看看游戏的用户协议。

---

<div align="center">
  <sub>Built with csc.exe, WebView2, and a duck.</sub>
</div>
