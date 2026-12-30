# Jelly Markdown Copy（果冻 MD 提取）

> **状态：TODO（尚未正式上线）**  
> 本扩展目前仅作为规划中的 TODO 项保留（当前目录下为早期实验原型），尚未正式随 Jelly 上线发布。

浏览器扩展（MV3，Edge / Chrome）：选中网页内容——尤其是 ChatGPT / Kimi / DeepSeek 等 AI 的回复——一键复制为原始 Markdown，含 LaTeX 公式（`$...$` / `$$...$$`）、GFM 表格、带语言标记的代码块和图片（内嵌 base64）。

## 安装

1. 打开 `edge://extensions`（Chrome 为 `chrome://extensions`）
2. 打开右上角 **开发人员模式**
3. 点 **加载已解压的扩展程序**，选择本目录（`extension/`）
4. 出现黄色果冻图标即安装成功，无需重启浏览器

## 用法

1. 在任意网页用鼠标选中内容 → 选区附近浮出黄色胶囊按钮「📋 Markdown」
2. 点按钮（或按 `Alt+M`）→ 选区转为 Markdown 写入剪贴板，按钮短暂变为「✓ 已复制」
3. 粘贴目标是富文本编辑器（Word、飞书文档等）时，同时写入了 `text/html` 格式，图片以 base64 内嵌，粘过去也带图
4. 选区清空或在别处按下鼠标，按钮自动消失

## 提取规则

| 内容 | 规则 |
|---|---|
| KaTeX 公式 | 从 `<annotation encoding="application/x-tex">` 取原始 LaTeX；父节点是 `.katex-display` 用 `$$...$$`，行内用 `$...$`；取不到 annotation 降级为可见文本 |
| MathJax | `<script type="math/tex">` 直接取源，`mode=display` 用 `$$...$$` |
| 代码块 | `pre > code` → 围栏代码块，`class` 里的 `language-xxx` 作为语言标记 |
| 表格 | turndown-plugin-gfm 的 tables 规则 |
| 图片 | 由 background service worker fetch 成 base64 data URI 内嵌；失败则保留原始 URL 并在文末列出失败链接 |
| 标题 / 列表 / 引用 / 加粗 / 链接 | Turndown 默认规则 |

## 站点支持情况

- **ChatGPT / Kimi / DeepSeek**：公式均走 KaTeX，完整支持
- **Gemini**：数学内容可能不是 KaTeX 结构，公式可能降级为纯文本；其余正常
- 图片若需登录鉴权（如 ChatGPT 生成图），background 带 cookie 抓取；仍失败时保留原 URL

## 测试

```
cd test
npm install   # 装 jsdom
node run-tests.js
```

13 个用例覆盖 KaTeX 行内/块级公式、MathJax、GFM 表格、代码块语言标记、图片内嵌与失败降级、嵌套列表、加粗链接混合等。

## 结构

```
extension/
├── manifest.json        # MV3
├── content.js           # 选区监听 + 浮动按钮 + 剪贴板写入
├── markdown.js          # 提取/转换核心（浏览器/Node 双环境，测试直接 require）
├── background.js        # service worker：fetch 图片转 base64
├── vendor/              # turndown.js + turndown-plugin-gfm.js（jsdelivr 下载，无构建）
├── icons/               # 由 assets/jelly.png 缩放
└── test/run-tests.js    # jsdom 测试
```
