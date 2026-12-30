# Jelly 果冻助手 · 产品方案

- 版本：v0.1（初稿）
- 日期：2026-10-21
- 状态：技术栈已定，待开发 MVP

## 1. 定位

联想电脑管家悬浮球的**轻量平替**。砍掉 90% 用不到的功能（杀毒、清理、驱动、开机加速——Windows 自带，也是联想球"重"的根源），只保留高频、两步内完成的操作。

设计原则：

- **单一入口**：悬浮球是唯一入口，所有操作 ≤ 2 步
- **不打扰**：空闲时半透明收缩，贴边自动隐藏
- **本地化**：核心功能全部本地完成，不依赖后台服务
- **轻**：常驻内存目标 < 80MB，单一 exe 免安装

## 2. 形象设计

极简扁平风格：黄色圆角方块（squircle）+ 两条竖眼睛，参考用户选定的风格方向，原创绘制（无版权问题）。设计稿与预览：

| 状态 | 文件 | 用途 |
|---|---|---|
| 常态（竖眼） | `assets/jelly.svg` / `jelly.png` | 待机、托盘图标 |
| 开心（眯眯眼 ^ ^） | `assets/jelly-happy.svg` / `jelly-happy.png` | 悬停、收到文件等积极反馈 |
| 压扁 | `assets/jelly-squish.svg` / `jelly-squish.png` | 吸入文件、点击挤压反馈 |

设计说明：

- 配色：黄色对角渐变（`#FFE483` → `#FFC93C` → `#F5A623`），眼睛深棕 `#3D2E12`
- 圆角半径约为边长的 29%（384px 边长 / 112px 圆角）
- SVG 为矢量源文件，可导出任意尺寸；当前 PNG 预览为 512×512
- 程序内的呼吸/挤压动效用 WPF 缩放变换实时模拟，不需要逐帧美术资源

## 3. 形态与交互

### 悬浮球

| 操作 | 行为 |
|---|---|
| 单击 | 展开侧边栏（功能面板） |
| 双击 | 执行主功能（默认截图，可配置） |
| 右键 | 快捷菜单（设置 / 开机自启 / 退出） |
| 拖文件到球上 | 文件被"吸入"，移动到收件箱目录 |
| 按住拖动 | 移动位置，松手自动吸附最近的屏幕边缘 |
| 空闲 3 秒 | 透明度降至 40%，鼠标靠近恢复 |

### 侧边栏

从球的位置滑出，宽约 280px：

- 顶部：应用启动器搜索框（输入即搜，回车启动）
- 中部：功能入口列表（截图、收件箱、设置……）
- 底部：常用目录/文件直达（可自定义钉住）

## 4. 功能规划

### MVP（第一版）

1. **截图**：区域框选 → 自动复制到剪贴板，可选同时存图到固定目录；双击悬浮球直接触发
2. **文件收集器**：拖文件到球上 → 移动到收件箱目录（默认 `Documents\JellyInbox`，可配置），吸入动效 + 气泡提示
3. **应用启动器**：侧边栏搜索框，扫描开始菜单 `.lnk`，模糊搜索，回车启动
4. **侧边栏面板**：功能入口 + 设置
5. **全局快捷键**：`Alt+J` 呼出侧边栏，`Alt+A` 截图（可改）
6. **基础项**：开机自启、边缘吸附、始终置顶、托盘图标

### V1.5（MVP 之后，性价比高的）

7. **贴图**：截图"钉"在桌面参考（类 Snipaste）——✅ 已完成（2026-10-21，提前到本次：QQ 式截图工具栏 + PinWindow 贴图，拖动/滚轮缩放/右键复制，多张并存）
8. **剪贴板历史**：`Win+V` 增强版，支持图片
9. **快速便签**：侧边栏随手记，自动保存
10. 截图后简单标注（箭头 / 文字 / 马赛克）——✅ 部分完成（2026-10-22：文字/方框/箭头 + 撤销，马赛克未做）

### 追加功能

- **固定应用**：侧边栏搜索框为空时显示固定应用列表，列表项右键固定/取消固定，文件被删自动清理，配置持久化 —— ✅ 已完成（2026-10-21）

### V2（锦上添花）

11. **AI 入口**：接入 Kimi API——选中文本快捷键提问、截图问答（与果冻形象呼应）
12. **AI 回复 Markdown 提取（浏览器插件）**：选中 AI 回复一键复制为原始 Markdown（LaTeX 公式 / 表格 / 代码块 / 图片）—— 📋 TODO（尚未正式上线；当前仅作 TODO 保留，`extension/` 为早期原型）
13. **截图文字识别（OCR）**：框选后一键提取截图中的文字并复制（调 `Windows.Media.Ocr` 系统接口，零第三方依赖）—— 📋 TODO
14. 系统状态：悬浮球呼吸灯变色提示 CPU/内存高负载
15. 自定义快捷动作（如"一键打开某项目目录并启动编辑器"）

### 明确不做

杀毒、垃圾清理、驱动管理、开机加速、弹窗拦截。

## 5. 技术方案（已定）

**C# + WPF，.NET 8，单文件自包含发布。**

理由：本需求 80% 是 Windows 系统交互（全局热键、剪贴板、拖拽、透明窗口、边缘吸附），WPF 全是成熟原生 API；内存可控制在 50MB 左右；单文件 exe 免安装。Electron 太重，Tauri 在透明窗/拖拽/热键上坑多，Python 打包体积劝退——均排除。

### 关键技术点

| 模块 | 实现 |
|---|---|
| 悬浮球窗口 | 无边框透明窗（`AllowsTransparency`）+ 置顶，不抢焦点（`WS_EX_NOACTIVATE`） |
| 动效 | `RenderTransform` 缩放模拟呼吸/挤压/吸入 |
| 区域截图 | 全屏半透明覆盖窗框选 + `CopyFromScreen` |
| 剪贴板 | `Clipboard.SetImage` |
| 文件拖拽 | `DragDrop` 事件 + `File.Move` |
| 应用启动器 | 扫描开始菜单/桌面 `.lnk`，内存索引 + 模糊匹配 |
| 全局热键 | Win32 `RegisterHotKey` |
| 开机自启 | 注册表 `HKCU\Run` |
| 配置 | `%AppData%\Jelly\config.json` |

## 6. 难度与工时评估（MVP）

| 功能 | 难度 | 预估工时 |
|---|---|---|
| 无边框透明悬浮窗 + 置顶 | ★☆☆ | 0.5 天 |
| 拖动 + 边缘吸附 + 呼吸动画 | ★☆☆ | 1 天 |
| 区域截图（含写剪贴板） | ★★☆ | 1~2 天 |
| 文件拖拽接收 | ★☆☆ | 0.5 天 |
| 侧边栏滑出 | ★☆☆ | 1 天 |
| 应用启动器 | ★★☆ | 1~2 天 |
| 全局热键 | ★☆☆ | 0.5 天 |
| 自启 + 设置页 + 配置 | ★☆☆ | 1 天 |
| 打包发布 | ★☆☆ | 0.5 天 |

**MVP 总计约 1~1.5 周（业余时间）**。无技术难点，全是成熟方案。

### 已知风险

- **多显示器 + 非 100% DPI 缩放的截图坐标换算**：最大坑点，需在混合 DPI 环境下充分测试
- 透明窗口在个别显卡驱动下渲染异常：备选方案为 `WindowChrome` 分层窗
- PNG 图标透明底：当前预览 PNG 由浏览器截图生成（白底），正式构建时用 resvg/Inkscape 导出透明底，或 WPF 直接用矢量重绘

V1.5/V2 难度：贴图 ★★☆、剪贴板历史 ★★☆、标注 ★★☆、OCR ★★☆、AI 对话 ★★☆。

## 7. 里程碑

| 阶段 | 内容 | 验收标准 | 状态 |
|---|---|---|---|
| M1 | 悬浮球（拖动/吸附/呼吸/半透明） | 桌面上稳定常驻，不抢焦点 | ✅ 已完成（2026-10-21，枚举窗口 + 截图裁剪验证） |
| M2 | 截图 + 剪贴板 | 双击球框选截图，Ctrl+V 可直接粘贴 | ✅ 已完成（含多显示器 PerMonitorV2 修复） |
| M3 | 文件收集器 | 拖文件到球上，文件进入收件箱并有反馈 | ✅ 已完成（代码实现，拖放交互待人工过一遍） |
| M4 | 侧边栏 + 应用启动器 | 单击出侧边栏，搜索并启动应用 | ✅ 已完成（Alt+J 呼出已自动化验证） |
| M5 | 设置 + 热键 + 自启 + 打包 | 单文件 exe，重启后自动运行 | ✅ 已完成（设置含悬浮球大小 36/44/56，实时生效） |

## 7.1 实施记录（2026-10-21）

**实际产出**

- 技术栈：C# 12 / WPF / net8.0-windows10.0.19041.0，WinExe，零第三方 NuGet（托盘用 WinForms NotifyIcon）
- 发布（体积优化后）：**框架依赖单文件 ~25MB**（dist 默认；RollForward=Major 跑在 .NET 10 桌面运行时上）；自包含压缩单文件 ~74MB（免运行时便携版）；未压缩自包含 ~162MB 已弃用
- 实测常驻内存（20 秒稳定后）：框架依赖 **177MB 工作集 / 104MB 私有**；自包含+压缩 327MB/180MB（压缩包 DLL 全解压进私有内存所致）。仍高于 80MB 目标 → 进一步优化方向：去掉 WinForms 依赖（托盘改纯 Win32）、裁剪 WinRT 投影
- 悬浮球默认 44 逻辑像素（原 64 用户反馈过大），设置页可选 36/44/56，保存后实时生效并重新吸附边缘
- 本机开发环境无 dotnet SDK，per-user 安装到 `%LOCALAPPDATA%\Microsoft\dotnet`（dotnet-install.ps1 的 Invoke-WebRequest 在该机器上卡死，实际用 curl 直接下载 SDK zip 解压）

**踩坑记录**

1. **CreateIconFromResourceEx 只吃裸 PNG 资源数据**：最初把完整 .ico 文件（ICONDIR 头+PNG）传进去导致返回 NULL，`Icon.FromHandle(0)` 抛异常，且异常发生在托盘初始化、早于悬浮球创建 → 进程活着但零窗口。修复：PNG 字节直传 + GetHicon 回退；并调整启动顺序为"先建球，再热键，再托盘"，单组件失败互不影响。
2. **WFAC010 警告的坑**：编译器建议用 `ApplicationHighDpiMode` 项目属性替代 manifest，但**该属性只对纯 WinForms 项目生效，WPF 项目会被静默忽略**（exe 里没有 DPI 设置）。正确做法：app.manifest 写 PerMonitorV2 + `NoWarn WFAC010`。
3. **GetSystemMetrics 的虚拟屏尺寸在 PerMonitorV2 下不可信**：返回的是按系统 DPI 缩放的值（本机 3072x3360 物理被报成 1920x2100），导致截图覆盖层尺寸错误。修复：改用 EnumDisplayMonitors 求物理并集。
4. **验证脚本的 DPI 虚拟化陷阱**：非 PerMonitorV2 的验证进程（PowerShell）拿到的 GetWindowRect/VirtualScreen 是虚拟化坐标，200% 主屏下球"明明在却找不到/截不到"。验证脚本必须先 `SetProcessDpiAwarenessContext(PerMonitorV2)`。
5. **PowerShell 脚本必须带 UTF-8 BOM**：无 BOM 时 PS 5.1 按 GBK 解析，中文字符里的字节对会吞掉后续代码行（表现为变量莫名是 $null），无任何报错。
6. **PS 原生回调里 Write-Output 静默丢失**：EnumWindows 的 scriptblock 委托在回调线程执行，输出无管道可写，必须先收集到列表、枚举完统一输出。
7. **自动化输入注入怕真实用户输入**：SendInput 注入的鼠标事件和用户真实鼠标在事件流里交错，双击会退化成拖拽/两次单击。e2e 脚本用 GetLastInputInfo 等待用户空闲后才执行。

**已知限制 / 待人工验证**

- 混合 DPI（本机 200% 主屏 + 125% 副屏）下跨屏框选的精度：选区映射用"逻辑坐标 × 位图/窗口比例"自校正，但未人工核对副屏上的实际效果
- Alt+A 截图热键在本机被其它程序占用（ERROR_HOTKEY_ALREADY_REGISTERED），占用期间双击悬浮球是可用替代手势；热键冲突提示 UI 未做
- 托盘图标实际观感、拖文件吸入动画、设置页改尺寸的实时吸附动画：需人工过一眼
- 常驻内存优化（见上）

**E2E 自动化验证（2026-10-21，`scripts/e2e-test.ps1`，7/7 PASS）**

SendInput 注入真实输入，全链路通过：启动存活 → 悬浮球窗口可见 → Alt+J 侧边栏 → UIA 点"截图"按钮 → 覆盖层弹出（每块显示器一个独立覆盖窗，PerMonitorV2 各自换算）→ 模拟拖拽框选 600×400 → 覆盖层关闭 → 剪贴板取到 600×400 图像 → PNG 落盘 `Pictures\Jelly\`。注：CopyFromScreen 不带 CAPTUREBLT 时截不到分层窗口，所以截图证据里看不到侧边栏/悬浮球本体，以窗口枚举为准。

**后续追加修改（同日）**

- 侧边栏按 Apple Design 规范重设计（skill: emilkowalski/skills@apple-design）：胶囊搜索框 + 放大镜图标、"应用"区块标题、列表项圆角高亮 + Apple 蓝选中态、极细滚动条、图标按钮均分底行、按下即缩放反馈、空结果提示
- 悬浮球反馈动画：悬停/点击由"变笑脸"改为"眼睛左右张望"（PlayLookAround 关键帧动画，用户反馈笑脸丑）；眯眯眼资源保留在 assets 但程序内不再使用
- 截图服务重构为 ScreenshotSession 多显示器模型（每屏一个覆盖窗，共享虚拟屏位图）

**实施记录（2026-10-21 晚：贴图 + 固定应用 + 侧边栏提速）**

- **截图工具栏（QQ 式）**：框选松开不再直接完成，选区保持并在右下角浮出深色半透明圆角工具栏（完成 / 钉在桌面 / 取消，白字带 hover）；`Enter`=完成、`Esc`=取消、双击选区=完成；工具栏只在发生框选的那个覆盖窗显示，确认/取消都走 session.CloseAll()
- **贴图 PinWindow**（`Views/PinWindow.xaml`）：无边框透明窗 + Topmost，初始位置大小=选区；左键 DragMove 移动；滚轮以窗口中心缩放 0.2x~4x（窗口尺寸同步变）；右键菜单 复制图像/关闭；`Esc` 关闭；1px 浅色描边 + DropShadowEffect；App 维护 `_pins` 列表，OnExit 全部关闭，多张贴图并存
- **固定应用**：`AppConfig.PinnedApps`（.lnk 完整路径）持久化；侧边栏空搜索=固定应用列表（取文件名做显示名，已删文件自动清理并回写配置），输入=全局搜索；区块标题随状态切"固定应用/搜索结果"；列表项右键 固定/取消固定（ItemContainerStyle EventSetter 挂 ContextMenuOpening 动态建菜单）；空态文案"输入以搜索应用，右键结果可固定"
- **侧边栏提速**：删掉 FloatBallWindow 的 `_clickTimer`（原来单击要等系统双击超时才响应，是"太慢"的主因），单击 MouseUp 立即 ToggleSidebar；双击（ClickCount==2）仍触发截图，覆盖层 Activate 后侧边栏 Deactivated 自动隐藏，链路确认无误（且 CopyFromScreen 不带 CAPTUREBLT 本就截不到分层窗）。滑出动画 220ms→160ms，淡入 180ms→120ms
- **e2e 适配**：框选松开后覆盖层保持（工具栏待确认），脚本补 `SendKey(VK_RETURN)` 完成截图；同时发现本机 Alt+J 被某程序的键盘钩子吞掉（验证：测试进程自己 RegisterHotKey 成功也收不到 WM_HOTKEY，机器级问题），e2e 改走 SendInput 单击球开侧边栏的路径，顺带覆盖了"单击立即展开"新行为。**7/7 PASS**（剪贴板精确 600×400、PNG 落盘、侧边栏复开均过）

**实施记录（2026-10-21 深夜：启动器支持 UWP + 手动固定应用）**

- **UWP/商店应用索引**：TFM 改为 `net8.0-windows10.0.19041.0`（引用 WinRT 的前提，publish 产物路径同步变为 `net8.0-windows10.0.19041.0\win-x64`，README 和 5 个脚本里的硬编码路径已全部更新）；`AppLauncherService.ScanUwp()` 用 `Windows.Management.Deployment.PackageManager.FindPackagesForUser` 枚举当前用户包 → `GetAppListEntries()` 取 DisplayName + AppUserModelId，跳过 Framework/Resource 包和无入口/空名的包；整段 try/catch，WinRT 不可用时降级为仅 .lnk。`AppEntry` 加 `Kind`（Lnk/Uwp/Exe），UWP 启动走 `explorer.exe shell:AppsFolder\<AUMID>`。同名 DisplayName 去重时 UWP 优先，前缀优先排序不变
- 实测索引规模：**UWP 47 条 + .lnk 134 条（164 个 .lnk 文件按名去重后）= 181 条**（机器上 Get-StartApps 共 177 条，PackageManager 口径去掉无入口/框架包后 47 条有有效入口）
- **设置页手动固定**：SettingsWindow 新增"固定应用"区块——ItemsControl 列出 PinnedApps（显示名 + 路径 tooltip），逐项"移除"；「添加应用…」OpenFileDialog（过滤器 `应用|*.exe;*.lnk`）选入即保存；与侧边栏右键固定共用 `ConfigService.Current.PinnedApps`，文件已删的固定项打开设置页时同样自动清理
- 侧边栏列表项补 `AutomationProperties.Name={Binding Name}`（原来 UIA 读到的是 record ToString，屏幕阅读器噪音；顺带让验证脚本断言更干净）
- 新增 `scripts/verify-launcher.ps1`（**5/5 PASS**）：单击球开侧边栏 → SendInput KEYEVENTF_UNICODE 输入"chat" → UIA 读列表项断言含 ChatGPT（Kind=Uwp）→ 清空输入"设置" → 列表仍有结果（命中系统"设置" UWP）。中文注入和检索均正常

**实施记录（2026-10-22：截图不再拍到 Jelly 自己）**

- **根因**：`App.StartScreenshot` 原来是同步流程——`CopyFromScreen` 抓屏时侧边栏还显示着（它要等覆盖层 Activate 触发 Deactivated 才开始 140ms 淡出动画），悬浮球/贴图/气泡更是全程不躲
- **修复**：`StartScreenshot` 改 async——先立即隐藏全部自有窗口（`SidebarWindow.HideImmediate()` 无动画隐藏并清 `_hiding`/动画状态；所有可见 PinWindow 记录到 `_hiddenPins` 后 Hide；悬浮球 Hide；`BallMenu` 若开着则关；遍历关掉所有 BubbleWindow）→ `await Task.Delay(150)` 等 DWM 合成一帧 → 再 `CaptureInteractive()`
- **恢复**：`ScreenshotSession` 加 `Closed` 事件（`CloseAll` 末尾触发，完成/Esc 取消/选区过小等所有路径都覆盖），经 `ScreenshotService.SessionClosed` 转发，App 订阅后恢复悬浮球和被隐藏的贴图（侧边栏不恢复，用户自己再开）；`CaptureInteractive` 返回 bool，没开成会话时立即恢复，不会卡死
- **防重入**：`_capturing` 标志，会话期间热键/托盘再触发截图直接忽略
- **验证** `scripts/verify-clean-shot.ps1`（**7/7 PASS**）：开侧边栏记位置 → 关侧边栏抓基线像素 → 钉一张贴图（UIA 点"钉在桌面"）→ 重开侧边栏 → 双击球截图框选覆盖侧边栏+球位置 → Enter → 对 PNG 做像素统计：侧边栏区域 avg/darkFrac 与基线**完全一致**（255.0/0.00 vs 255.0/0.00，若拍进 #F21E1E1E 侧边栏 darkFrac 应≈0.95）、球位置 yellowFrac=0.00；Enter 完成和 Esc 取消两条路径都验证球+贴图恢复可见。e2e-test.ps1 回归 **7/7 PASS**
- 脚本鲁棒性记录：注入拖拽期间若用户真实鼠标抢入，选区会被带偏（曾出现 612×97 的细条选区），PinRectOf 判定已放宽为尺寸范围匹配；机器持续有输入时脚本 90 秒超时自动放弃，需择空闲重跑

**实施记录（2026-10-22：修复副屏覆盖窗偏移——WPF 跨 DPI 换算问题）**

- **根因确认**：`ScreenshotOverlayWindow.OnLoaded` 用 `GetDpiForMonitor` 算逻辑坐标赋给 WPF `Left/Top/Width/Height`，但 WPF 在窗口尚未落到目标显示器时按**错误的 DPI** 把逻辑值折算成物理像素。副屏（125%）窗口 Left=266/1.25≈213、2048×1152 若被按 96 DPI 当物理值 → 出现在 (213,-1152) 只有 2048×1152，比副屏（266,-1440,2826,0，2560×1440）小且偏左偏上——与"影子框"现象完全吻合
- **修复（绕开 WPF 换算）**：`OnSourceInitialized` 里用 `SetWindowPos(HWND_TOPMOST, monitor物理矩形, SWP_NOACTIVATE|SWP_SHOWWINDOW)` 直接以物理像素定位（PerMonitorV2 应用的 user32 坐标即物理像素）；HwndSource hook 里对 `WM_DPICHANGED` 也重新 SetWindowPos，防 WPF 处理 DPI 变更后把窗口挪走
- **连带清理同款 bug**：SetWindowPos 后 WPF 的 Left/Width 属性与实际不符——覆盖窗 Dim 初始矩形改读 `ActualWidth/ActualHeight`（加 SizeChanged 兜底，修正：`OnSizeChanged` 在 WPF 不可重写，只有 `OnRenderSizeChanged`，用 SizeChanged 事件）；Flash 白闪改在 SourceInitialized 里物理 SetWindowPos（矩形即 `_monitor`）；PinWindow 构造改收物理矩形、SourceInitialized 物理定位、Loaded 时从 `ActualWidth/Height` 取逻辑基准尺寸供滚轮缩放（落点从 `VirtualBounds + px` 算，不再依赖覆盖窗 WPF 属性）；BubbleWindow.ShowNear 改物理定位（`GetDpiForWindow(锚点)` 换算气泡物理尺寸 + `GetWindowRect(锚点)` + WinForms Screen 并集判定上方越界翻转到下方），修掉球在副屏时气泡偏移
- **验证** `scripts/verify-overlay-cover.ps1`（**4/4 PASS**）：双击球截图 → 枚举进程内宽度>1000 的覆盖窗 → 断言其物理矩形集合与 EnumDisplayMonitors 显示器集合逐一相等（±2px）→ Esc 验证关闭与球恢复。实测两个覆盖窗 **(266,-1440,2826,0) 和 (0,0,3072,1920) 与显示器零误差**。e2e-test.ps1 / verify-clean-shot.ps1 双回归均 **7/7 PASS**（副屏框选、剪贴板 600×400 精确、PNG 落盘、贴图钉在 (600,500,1200,900)、干净截图像素判定全过）
- **修复过程中的一个坑**：第一版 SetWindowPos 后副屏覆盖窗整个消失——HwndSource hook 同步 SetWindowPos 会被随后的 WPF WM_DPICHANGED 处理覆盖（WPF 把窗口缩回默认小尺寸）；hook 里必须 `Dispatcher.BeginInvoke` 等 WPF 处理完再强制回物理矩形，同时保留 OnLoaded 的逻辑坐标赋值做双保险（窗口已在目标显示器上后，WPF 换算基准正确，自然收敛）

**实施记录（2026-10-22 下午：修复贴图滚轮缩放无效）**

- **根因**：PinWindow 物理定位的 SetWindowPos 带了 `SWP_NOACTIVATE`，叠加 WPF 的 MouseWheel 路由给焦点元素的机制，贴图永远拿不到焦点 → 滚轮处理器收不到事件。另有隐患：Loaded 早于 WM_SIZE 时 `_baseWidth` 可能取到无效 ActualWidth，缩放会被守卫条件永久拦截
- **修复**：① 去掉 `SWP_NOACTIVATE`（保留物理 SetWindowPos + SWP_SHOWWINDOW），点击/拖动即可激活窗口获得焦点，滚轮生效；② 评估了 MouseEnter→Activate 的"悬停即滚"方案——鼠标扫过贴图就抢焦点太激进（会打断用户正在输入的窗口），不采用，退而求其次：交互过一次滚轮即生效 + 右键菜单加「放大 / 缩小 / 重置 100%」兜底（菜单点击本身就会激活窗口）；③ 缩放重构为 `ZoomBy/ZoomReset` 共用入口，`EnsureBaseSize()` 兜底刷新基准尺寸。实测 Win10 下滚轮消息本就路由到悬停窗口，WPF 也能派发到窗口级处理器，悬停滚轮实际可用
- **缩放正确性**：Loaded 从 `ActualWidth/Height` 取逻辑基准（窗口已落定目标显示器，换算正确）；缩放改 Width/Height 逻辑值，以窗口中心为锚。自动化实测：600×400 滚轮放大后 (555,470,1245,930)，中心 (900,700) 纹丝不动，面积比 1.322≈1.15² 精确
- **验证** `scripts/verify-pin-zoom.ps1`（**6/6 PASS**）：钉图（精确 600×400）→ 悬停 MOUSEEVENTF_WHEEL +120 面积×1.322 → -120 精确回 1.0 → 右键菜单「放大」×1.322 → 「重置 100%」精确回 1.0。verify-overlay-cover / e2e-test / verify-clean-shot 回归全过

**实施记录（2026-10-22 傍晚：截图标注 文字/方框/箭头）**

- **工具栏扩展**：T/□/↗/↩ 四个按钮加在完成/钉在桌面/取消左边；工具按钮切换态（选中换 ToolBtnActive 样式 #660A84FF 蓝底，再点回指针态），全部 Focusable=False 保持快捷键落覆盖窗；撤销无标注时置灰（IsEnabled=False → Opacity 0.35）
- **标注层**：覆盖窗加一个全窗 Canvas（IsHitTestVisible=False，鼠标事件仍由窗口级处理器接管，靠 OriginalSource 判是否落在工具栏上防误绘）；标注只允许画在选区内（坐标 Clamp 到 _selection）。方框/箭头：MouseDown 记起点 → Move 半透明（Opacity 0.5）预览 → Up 定稿；箭头用 StreamGeometry 主线+头部两条 150° 短线（随角度旋转，圆头线帽）。文字：点击处放无边框透明 TextBox（字号 16、红色 #E81123、DropShadowEffect 黑影保证任何背景可读、红色光标），Enter/失焦/点别处提交为 TextBlock，Esc 放弃
- **数据模型**：标注存 `Ann` 记录列表（Kind/A/B/Text），视觉由记录生成（`CreateVisual`）——合成输出时按 (-选区原点) 偏移重建一份到离屏 Canvas，规避一个 UIElement 不能有两个父级的问题；撤销 = 删记录 + 删 Canvas 最后一个子元素，Ctrl+Z 同路径
- **合成输出**：`ComposeOutput`——无标注走 CroppedBitmap 原路径；有标注建离屏 Grid（选区逻辑尺寸：底层 Image + 上层平移裁剪的标注 Canvas），Measure/Arrange/UpdateLayout 后用 RenderTargetBitmap 按 `PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice` 渲染成物理像素，PngBitmapEncoder 落盘 + Clipboard.SetImage；钉在桌面同样用合成图，贴图尺寸取合成图像素宽
- **Esc 分层**：编辑文字中=放弃文字（TextBox.KeyDown 拦截），否则=取消整个截图；Ctrl+Z 在 TextBox 里原生撤销文本，不冲突
- **验证** `scripts/verify-annotate.ps1`（**3/3 PASS**）：双击球 → 框选 → UIA 点「箭头」（按钮带 AutomationProperties.Name）→ 拖箭头 → 点「完成」→ 断言 PNG 红像素占比（R>200,G<80,B<80，2px 步长采样）> 0.002（实测 0.0092）；再来一次画完 Ctrl+Z → 断言 < 0.0005（实测 0.0000）。e2e-test / verify-clean-shot 回归均 **7/7 PASS**（无标注合成路径、贴图钉图 (600,500,1200,900) 精确、干净截图像素判定全过）。注：机器白天用户持续活跃，三个脚本多次 90 秒空闲等待超时，最终在空闲窗口一次通过

**原型记录（TODO / 尚未正式上线：浏览器插件 Jelly Markdown Copy，`extension/`）**

- **功能**：选中网页内容（主打 ChatGPT / Kimi / DeepSeek 等 AI 回复）→ 选区旁浮出黄色果冻风按钮（`#FFC93C` 胶囊），点击或 `Alt+M` 把选区转为原始 Markdown 写剪贴板（`text/plain` + `text/html` 双格式，富文本粘贴也带图），按钮变「✓ 已复制」反馈
- **技术选型依据**：
  - **KaTeX 的 `<annotation encoding="application/x-tex">` 藏着原始 LaTeX 源**——AI 站点的公式都是 KaTeX 渲染，可见 DOM 只有排版碎片，annotation 才是无损来源；父节点 `.katex-display` 区分 `$$...$$` / `$...$`。这是本插件成立的核心理由
  - HTML→Markdown 用 **Turndown + turndown-plugin-gfm**（tables/strikethrough/taskListItems），自定义 rule 处理 KaTeX 和 MathJax `script[type="math/tex"]`；方案参考 chatgpt_markdown_copy_extension、MarkDownload 等开源项目，成熟稳定、零构建
  - **图片走 background service worker fetch 转 base64 data URI**：content script 直接 fetch 跨域图会被 CORS 拦，service worker + `host_permissions: <all_urls>` 不受限，`credentials: 'include'` 带 cookie 兼容鉴权图（如 ChatGPT 生成图）；失败降级保留原 URL 并在文末列出
  - MV3 纯 JS 无构建，vendor 库从 jsdelivr 下载固定版本；`markdown.js` 做成浏览器/Node 双环境模块，jsdom 测试直接 require 复用同一套逻辑
- **交互细节**：浮动按钮挂 shadow DOM 隔离页面 CSS；`mouseup` 后才出现、别处 `mousedown` 消失，按钮自身 `mousedown` `preventDefault` 避免抢选区/丢焦点；`selectionchange` 同步隐藏；滚动/缩放直接隐藏
- **剪贴板**：主路径 `navigator.clipboard.write(ClipboardItem)`（clipboard.write 需页面焦点，NotAllowedError 自动降级 `writeText`）
- **测试**：`extension/test/run-tests.js`（jsdom，**13/13 PASS**）：KaTeX 行内/display/无 annotation 降级、MathJax 两种模式、GFM 表格、代码块语言标记、图片 base64 内嵌与失败降级、嵌套列表、加粗链接混合、标题引用行内代码、组合场景
- **已知限制**：Gemini 数学内容不一定是 KaTeX 结构，公式可能降级为纯文本；需登录的鉴权图仍可能 fetch 失败（已降级保留 URL）；`Alt+M` 可能被个别站点快捷键占用



## 8. 项目结构（规划）

```
jelly/
├── assets/            # 形象设计稿（SVG + PNG 预览）
├── docs/              # 产品方案（本文档）
├── extension/         # [TODO / 尚未上线] 浏览器插件 Jelly Markdown Copy 原型（MV3，无构建）
└── src/Jelly/         # WPF 工程（待创建）
    ├── Views/         # 悬浮球窗、侧边栏、截图覆盖窗、设置
    ├── Services/      # 截图、剪贴板、热键、启动器索引、配置
    └── Assets/        # 编译进 exe 的图标资源
```
