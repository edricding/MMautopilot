# app-icon — Autopilot 桌面应用图标资源包

源文件：`source/icon.ai`（Adobe Illustrator，矢量）
所有位图均由该矢量文件渲染 / 降采样得到，没有使用第三方素材。

---

## 1. 目录结构

```
app-icon/
├─ app.ico                 ★ 主图标（满版），Windows 用这个
├─ app-rounded.ico         ○ 圆角变体（四角透明），Win11 风格
├─ preview.png             各尺寸预览（浅色/深色背景对照）
├─ png/                    单张 PNG，给非 .ico 场景用
│  ├─ master-2048.png      矢量渲染出的 2048 母版（重新生成时的输入）
│  ├─ icon-16.png … icon-1024.png
│  └─ icon-rounded-16.png … icon-rounded-1024.png
├─ source/
│  └─ icon.ai              原始矢量源（副本，母版请保留）
└─ tools/
   ├─ render-pdf.ps1       .ai → master png（Windows 自带 PDF 渲染器，无需装软件）
   └─ make-icons.py        master png → 全部尺寸 + .ico + preview
```

`.ico` 内含 **10 个尺寸帧**：16 / 20 / 24 / 32 / 40 / 48 / 64 / 96 / 128 / 256。
其中 16–128 为 32bpp BMP 帧（兼容性最好），256 为 PNG 压缩帧。

---

## 2. 两种变体怎么选

| | 适用 | 说明 |
|---|---|---|
| `app.ico` **满版** | 默认推荐 | 完全忠实原设计，色块铺满画布；资源管理器/任务栏里更“抢眼” |
| `app-rounded.ico` **圆角** | Win11 原生观感 | 22% 圆角 + 四角透明，和系统自带 App 排在一起更协调 |

两者尺寸、DPI 覆盖一致，随时可换，代码里改个文件名即可。

> Windows **不会**自动帮你圆角或加底板，圆角必须画在图标里——所以给了两个版本。

---

## 3. 尺寸与 DPI 对照

| 逻辑尺寸 | 100% | 125% | 150% | 200% | 300% |
|---|---|---|---|---|---|
| 16（列表/树/标题栏） | 16 | 20 | 24 | 32 | 48 |
| 24（任务栏） | 24 | 30 | 36 | 48 | 72 |
| 32（Alt+Tab/大标题栏） | 32 | 40 | 48 | 64 | 96 |
| 48（中图标） | 48 | 60 | 72 | 96 | 144 |
| 96（大图标） | 96 | 120 | 144 | 192 | 288 |
| 256（超大图标） | 256 | — | — | — | — |

包里已覆盖上表绝大多数物理像素；缺失的档位系统会用最接近的帧缩放（会略糊）。

---

## 4. 接入你的项目

```xml
<!-- .NET (WPF / WinForms) *.csproj -->
<ApplicationIcon>app.ico</ApplicationIcon>
```

```js
// Electron + electron-builder  package.json
"build": { "icon": "build/app.ico" }
```

```powershell
# Tauri：直接给 1024 或其他大图，它自己生成图标族
npx tauri icon png\icon-1024.png
```

```cmake
# Qt (app.rc 里) : IDI_ICON1 ICON DISCARDABLE "app.ico"
# CMakeLists.txt: 把 app.rc 加入 sources 即可
```

```yaml
# Flutter Windows: 覆盖 windows/runner/resources/app_icon.ico
```

```powershell
# PyInstaller
pyinstaller --icon app.ico --windowed main.py
```

```ini
; Inno Setup
SetupIconFile=app.ico
```

```nsis
; NSIS
!define MUI_ICON "app.ico"
```

托盘图标用同一个 `app.ico` 即可（16/20/24/32 帧都齐）。

---

## 5. 重新生成

改了 `source/icon.ai` 之后：

```powershell
# ① 矢量 → 2048 母版（需要 Windows 10/11，无需安装 Adobe / Ghostscript）
powershell -ExecutionPolicy Bypass -File tools\render-pdf.ps1 `
    -InFile source\icon.ai -OutFile png\master-2048.png -Width 2048

# ② 母版 → 全部尺寸 + ico + 预览（需要 Python 3.9+ / Pillow / numpy）
python tools\make-icons.py
```

只改圆角半径、尺寸档位等参数，改 `tools/make-icons.py` 顶部的
`SIZES` / `ICO_SIZES` / `SMALL` / `RADIUS_RATIO` 即可。

---

## 6. 换图之后不生效？

Windows 有图标缓存，替换后可能仍显示旧图：

```powershell
ie4uinit.exe -show
# 还不行：删除 %localappdata%\IconCache.db，然后在任务管理器里重启 explorer.exe
```

---

## 7. 已知限制

- **16 / 20 / 24 是自动降采样的**。这三个尺寸下原图的细描边（约占画面 1%）会被平均掉，
  大图上的黑色勾边在小图里几乎看不见。如果要极致精细，需要另外手绘一版“简化 glyph”
  （去掉背景条纹、加粗描边、只留鸭子轮廓）——这是设计动作，不是脚本能替代的。
- `.ico` 单帧上限 **256×256**，更大尺寸（512/1024）只存在于 `png/` 目录，留给商店、
  网页、文档、安装器使用。
- **.NET Framework 的 `System.Drawing.Icon` 不支持 256 的 PNG 帧**：用
  `new Icon(path, 256, 256)` 会退回到 128 帧（Windows 外壳本身没这个问题）。
  WPF/WinForms 在 csproj 里写 `<ApplicationIcon>` 由系统读取，不受影响；
  若确实需要在 .NET 代码里手动取 256 图标，把 `make-icons.py` 里
  `write_ico` 的判断条件 `size >= 256` 改成不可能成立（即 256 也用 DIB 帧）再生成一次，
  代价是 .ico 体积从约 170KB 涨到约 440KB。
- 若将来上架 **Microsoft Store / 用 MSIX 打包**，需要另外一套 PNG 资产
  （44/50/150/310 及 100/125/150/200/400 缩放），`.ico` 只用于未打包的 exe。
