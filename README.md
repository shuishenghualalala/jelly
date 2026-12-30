<p align="center">
  <img src="assets/jelly.png" width="76" alt="Jelly Logo" />
</p>

<h1 align="center">Jelly 果冻助手</h1>

<p align="center">
  轻量干净的 Windows 桌面效率悬浮球：类 macOS 文件标签、极速截图标注贴图、应用启动与文件收件箱。
</p>

<p align="center">
  <strong>简体中文</strong> · <a href="README.en.md">English</a>
</p>

---

## 亮点功能

### 1. 类 Mac 文件标签管理（资源管理器深度集成）

像 macOS Finder 一样用彩色圆点整理本地文件与文件夹：

- **统一标签库**：支持自定义标签名称、颜色和排序，支持文件/文件夹多标签与快速检索。
- **资源管理器联动**：在资源管理器左侧栏生成「标签」视图，支持右键菜单「Jelly 标签」（Win11 下位于「显示更多选项」或 `Shift+右键`）及「发送到」批量打标。
- **文件夹自动着色**：已标记文件夹自动生成彩色圆点徽标或纯彩色图标；清除标签或卸载时自动恢复原状。

<p align="center">
  <img src="assets/preview-tags.png" width="780" alt="Jelly 文件标签管理与快速打标浮窗" />
</p>
<p align="center">
  <img src="assets/preview-explorer-tags.png" width="780" alt="Windows 资源管理器左侧栏「标签」分类、文件夹着色与右键菜单" />
</p>

---

### 2. 快速截图、标注与桌面贴图

双击悬浮球或按 `Alt+A` 立即呼出，截图前自动隐藏 Jelly 自有窗口，适配多显示器与混合 DPI 缩放：

- **轻量标注**：框选后可直接使用 **文字（`T`）/ 方框（`□`）/ 箭头（`↗`）** 与 **撤销（`Ctrl+Z`）**。
- **一步完成或钉在桌面**：`Enter` / 双击选区写入剪贴板并保存 PNG；点「钉在桌面」可把截图置顶贴图，支持多张并存、左键拖动与滚轮缩放。

<p align="center">
  <img src="assets/preview-screenshot.png" width="760" alt="Jelly 区域截图与标注工具栏" />
</p>

---

### 3. 悬浮球效率小工具（侧边栏启动 / 收件箱 / 设置）

- **不打扰的桌面果冻球**：空闲 3 秒自动半透明，拖动松手贴近屏幕边缘，拖拽任意文件/文件夹到球上直接收进收件箱。
- **极速应用启动器**：单击悬浮球或 `Alt+J` 展开面板，支持搜索桌面/开始菜单快捷方式及 UWP 商店应用，支持固定常用或便携绿色软件。
- **清晰简洁的设置中心**：集中管理开机自启、悬浮球尺寸、收件箱/截图路径、资源管理器集成开关与固定应用列表。

<p align="center">
  <img src="assets/preview-launcher.png" width="405" alt="Jelly 悬浮球、收件箱提示与侧边栏启动器" />
  <img src="assets/preview-settings.png" width="435" alt="Jelly 设置中心" />
</p>

---

## 快捷操作一览

| 操作 | 功能 |
|---|---|
| 单击悬浮球 / `Alt+J` | 展开或收起侧边栏 |
| 双击悬浮球 / `Alt+A` | 区域截图（支持标注与钉在桌面） |
| 拖文件到悬浮球 | 移动到收件箱（默认 `文档\JellyInbox`） |
| 右键悬浮球 / 托盘 | 打开文件标签、设置、开机自启或退出 |

---

## 安装与构建

支持 **Windows 10（2004+）/ Windows 11 x64**，前往 [Releases](https://github.com/shuishenghualalala/jelly/releases/latest) 或直接下载安装包：

- **零依赖便携版（推荐）**：[Jelly-v0.2.0-win-x64-standalone.zip](https://github.com/shuishenghualalala/jelly/releases/download/v0.2.0/Jelly-v0.2.0-win-x64-standalone.zip)（约 69 MB）—— 内置运行时，解压后直接双击 `Jelly.exe` 运行，或双击 `安装.cmd` 注册快捷方式与开机自启。
- **轻量版**：[Jelly-v0.2.0-win-x64-lite.zip](https://github.com/shuishenghualalala/jelly/releases/download/v0.2.0/Jelly-v0.2.0-win-x64-lite.zip)（约 6.3 MB）—— 需系统已安装 [.NET 8+ Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)（运行 `安装.cmd` 时会自动检测并提示）。
- **卸载**：双击 `卸载.cmd` 即可清理快捷方式、自启项与资源管理器标签注册（自动还原文件夹图标）。

**从源码打包发行包：**

```powershell
# 一键生成 standalone 与 lite 两个发行 zip（输出到 release/）
.\scripts\build-release.ps1
```

---

## TODO

- [ ] **截图文字识别（OCR）**：框选截图后一键提取图片中的文字并复制到剪贴板（基于 Windows 原生 `Windows.Media.Ocr`，零第三方依赖）。
- [ ] **浏览器插件：Jelly Markdown Copy（`extension/`，尚未上线）**：选中网页内容（如 AI 对话回复）一键提取为原始 Markdown（保留 LaTeX 公式、GFM 表格、代码块与图片），当前目录仅保留早期实验原型，暂未正式上线。

---

## License

[MIT](LICENSE)
