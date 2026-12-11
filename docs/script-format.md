# `.mmap` 脚本格式（v1）

一个脚本 = 一个 `.mmap` 文件，内容是 **UTF-8 的 JSON**。
放在程序目录下的 `scripts\` 文件夹里，程序会自动发现、自动刷新，不需要重启。

> 为什么选 JSON：人类可读、任何语言都能生成、改一行不用重新编译、diff 友好。
> 不选 YAML（缩进容易错）、不选二进制（无法手改）、不选脚本语言（要带解释器，还要考虑安全）。

---

## 最小可用示例

```json
{
  "format": "mmap",
  "version": 1,
  "id": "dungeon-farm",
  "name": "骷髅洞窟 · 自动狩猎",
  "type": "战斗",
  "author": "内置",
  "description": "进入骷髅洞窟 B2，循环清理 20 波怪，血量低于 40% 自动喝药。",
  "estMinutes": 42,
  "requires": { "resolution": "1280x720", "game": "Mabinogi Mobile" },
  "loop": { "times": 100, "intervalSec": 30, "onError": "retry", "retry": 2 },
  "steps": [
    { "op": "log", "message": "开始 · 骷髅洞窟" },
    { "op": "tap", "x": 640, "y": 520, "desc": "点击进入副本" },
    { "op": "wait", "ms": 3000 },
    { "op": "detect", "region": [420, 120, 860, 240], "expect": "combat_ui", "timeoutMs": 8000 },
    { "op": "loop", "times": 20, "steps": [
        { "op": "tap", "x": 760, "y": 600 },
        { "op": "wait", "ms": 1200 },
        { "op": "tap", "x": 700, "y": 660 },
        { "op": "wait", "ms": 2500 }
    ]}
  ]
}
```

---

## 顶层字段

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| `format` | string | ✔ | 固定 `"mmap"`，用于识别和校验 |
| `version` | int | ✔ | 目前为 `1` |
| `id` | string | 建议 | 唯一标识；不写就用文件名 |
| `name` | string | ✔ | 列表里显示的名字 |
| `type` | string | | `战斗` / `采集` / `日常` / `挂机` / 其他 |
| `author` | string | | 作者署名 |
| `description` | string | | 一句话说明 |
| `estMinutes` | int | | 预计单轮耗时（分钟），用于算总时长 |
| `requires` | object | | 运行前提，仅供提示：`resolution` / `game` / `characterLevel` |
| `loop` | object | | 默认循环策略，会被界面里的「执行方案」覆盖：`times` / `intervalSec` / `onError` / `retry` |
| `steps` | array | ✔ | 步骤列表 |

> `id`、`name` 之外的字段缺失都不会导致文件失效；`format` 不对会被标记为损坏。

---

## 步骤（steps）的指令集

每个步骤是一个对象，`op` 决定类型：

| op | 参数 | 说明 |
|---|---|---|
| `tap` | `x`, `y`, `desc?` | 点击屏幕坐标（游戏窗口内，左上角为 0,0） |
| `swipe` | `x1`,`y1`,`x2`,`y2`,`ms?` | 滑动，`ms` 是持续时间 |
| `wait` | `ms` | 等待毫秒 |
| `detect` | `region:[x1,y1,x2,y2]`, `expect`, `timeoutMs?` | 在区域里等某个画面特征出现（截图 + 模板/OCR） |
| `log` | `message` | 向事件流写一条日志 |
| `loop` | `times`, `steps:[...]` | 子循环 |
| `branch` | `if`, `then:[...]`, `else:[...]` | 条件分支（`if` 用 `detect` 的写法） |

`region` 用 `[左, 上, 右, 下]` 的像素坐标，坐标系跟游戏窗口一致。

---

## 为什么用「步骤数组」而不是「写代码」

1. **安全**：不需要执行任意代码，天然没有「脚本里跑一段恶意 JS/Python」的问题
2. **可序列化**：界面上拖拽/勾选改出来的顺序，直接就是一个数组
3. **可校验**：加载时就能检查 op 拼写、坐标越界、timeout 缺失
4. **可跨语言生成**：以后要写录屏转脚本工具，输出 JSON 就行

如果以后复杂度上来了（变量、条件跳转、表达式），v2 可以在这个骨架上加 `vars` / `expr` 字段，
不需要换格式。

---

## 文件命名与冲突

- 导入时同名文件自动改名 `xxx (2).mmap`，不会覆盖
- 直接往 `scripts\` 里拖文件也可以，程序检测到目录变化会立刻刷新列表
- 建议用英文小写 + 连字符命名，例如 `dungeon-farm.mmap`

---

## 当前实现状态

| 能力 | 状态 |
|---|---|
| 读取 `scripts\*.mmap`、列出名称/类型/作者/步数/大小 | ✅ 已实现 |
| 导入（文件选择框 → 复制进文件夹） | ✅ 已实现 |
| 浏览脚本库（打开文件夹） | ✅ 已实现 |
| 目录变化自动刷新 | ✅ 已实现（每秒比对文件签名） |
| **执行 `steps`** | ⏳ 待接（现在是模拟引擎，接真实引擎时按这张表逐条翻译） |
