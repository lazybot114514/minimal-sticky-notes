# Minimal Sticky Notes · 极简分格待办便签

> 温润纸感极简风格的 Windows 桌面分格待办便签 — 原生 C# + WPF 单文件 `.exe`（仅 ~96 KB，零外部运行库依赖，高分屏清晰渲染）。
>
> A warm-paper minimalist partitioned to-do sticky notes widget for Windows. Single ~96 KB native WPF `.exe`, zero external dependencies, PerMonitorV2 HiDPI crisp rendering, portable JSON storage.

![Preview](docs/preview.png)

## ✨ 核心特性 / Features

- **三栏自适应分格（长期目标 / 昨天收尾 / 今日目标）**
  - 外层缩放窗口时，三个分格按比例自动适配宽高，各自拥有独立超细滚动条，互不挤压。
  - 拖动两格之间的隐形分隔条即可自由调整比例（自动记忆），**双击分隔条**一键恢复三等分。
  - 点击分格标题可直接重命名；任意待办条目**右键菜单**支持跨格移动（如把昨日未完成项移至「昨天收尾」）。
- **左侧中段一键贴右收起 + 小尾巴点击弹回**
  - 便签左侧中段常驻一枚 `24×92` 纸感收起耳（`›`，快捷键 `Ctrl + H`），一点即贴屏幕右缘收起。
  - 收起态留一枚 `34×104` 圆角纸感小尾巴（显示剩余未完成数，自动置顶防被全屏窗口遮挡）；**单击任意像素**即刻弹回原位置与原尺寸，**按住上下拖动**可自由调整停靠高度并记住位置。
- **温润纸感美学 · 6 款低饱和主题**
  - 暖米纸、淡鹅黄、鼠尾草、雾海蓝、烟熏粉、曜石炭（深色），支持透明度（45%–100%）与字号实时调节。
  - 平时自动隐去顶栏与底栏（置顶时仅在右上角留一枚柔和圆点提示），鼠标移入平滑浮现工具栏。
- **便携单文件 · 极低资源占用**
  - 无需安装，双击即用；同目录自动生成可读 UTF-8 `notes.json`（350ms 防抖原子写入），整个文件夹拷走数据不丢。
  - 驻留系统托盘（不占任务栏），支持单实例防重开与可选开机自启。

## 🚀 快速使用 / Quick Start

1. 从 [Releases](../../releases) 下载最新的 `StickyNote.exe`（或直接使用仓库内的 `dist/StickyNote.exe`），放到任意文件夹双击打开即可。
2. 同目录会自动创建 `notes.json` 保存你的待办数据与窗口布局。

## ⌨️ 快捷键 / Shortcuts

| 快捷键 | 功能 |
| :--- | :--- |
| `Ctrl + H` | 收起至屏幕右侧 / 从右侧展开 |
| `Ctrl + N` | 新建一张分格待办便签 |
| `Ctrl + T` | 置顶 / 取消置顶 |
| `Ctrl + +` / `Ctrl + -` / `Ctrl + 滚轮` | 放大 / 缩小字号 |
| `Alt + 滚轮` | 调节便签透明度 |
| `Enter` / 空行 `Backspace` | 分格内快速新增 / 删除待办项 |
| `Ctrl + W` | 收起（隐藏）或删除当前便签 |
| `Esc` | 关闭外观浮层或确认栏 |

## 🛠️ 本地编译 / Build from Source

只需 Windows 10 / 11 自带的 `.NET Framework 4.x` 编译器（`csc.exe`），无需安装 Visual Studio 或额外 SDK：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

编译产物会输出到 `dist\StickyNote.exe`。

## 📄 License

[MIT License](LICENSE)
