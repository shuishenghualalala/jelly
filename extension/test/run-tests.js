/*
 * Jelly Markdown Copy — Node 测试（jsdom）
 * 运行：node run-tests.js
 */
'use strict';

const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

// —— 把 vendor 库加载为全局（模拟 content script 顺序加载） ——
function loadVendorGlobal(file, names) {
  let code = fs.readFileSync(path.join(__dirname, '..', 'vendor', file), 'utf8');
  code += '\n' + names.map((n) => `globalThis.${n} = ${n};`).join('\n');
  (0, eval)(code);
}
loadVendorGlobal('turndown.js', ['TurndownService']);
loadVendorGlobal('turndown-plugin-gfm.js', ['turndownPluginGfm']);

const JellyMarkdown = require('../markdown.js');

// —— 测试框架 ——
let passed = 0;
let failed = 0;
function test(name, fn) {
  return Promise.resolve()
    .then(fn)
    .then(() => {
      passed++;
      console.log(`PASS  ${name}`);
    })
    .catch((err) => {
      failed++;
      console.log(`FAIL  ${name}`);
      console.log(`      ${String(err && err.message || err).split('\n').join('\n      ')}`);
    });
}
function assert(cond, msg) {
  if (!cond) throw new Error(msg || '断言失败');
}
function assertIncludes(haystack, needle, label) {
  assert(
    haystack.includes(needle),
    `${label || '输出'}应包含 ${JSON.stringify(needle)}\n实际输出：\n${haystack}`
  );
}
function assertMatch(haystack, re, label) {
  assert(
    re.test(haystack),
    `${label || '输出'}应匹配 ${re}\n实际输出：\n${haystack}`
  );
}

// —— DOM 工具 ——
function nodeFromHtml(html) {
  const dom = new JSDOM(`<!DOCTYPE html><html><body>${html}</body></html>`);
  return dom.window.document.body.firstElementChild ||
         dom.window.document.body; // 多根节点时取 body
}
function containerFromHtml(html) {
  const dom = new JSDOM(`<!DOCTYPE html><html><body></body></html>`);
  const div = dom.window.document.createElement('div');
  div.innerHTML = html;
  dom.window.document.body.appendChild(div);
  return div;
}

const katexInline = `
<span class="katex">
  <span class="katex-mathml"><math xmlns="http://www.w3.org/1998/Math/MathML"><semantics>
    <mrow><mi>x</mi><mo>+</mo><mn>1</mn></mrow>
    <annotation encoding="application/x-tex">x+1</annotation>
  </semantics></math></span>
  <span class="katex-html" aria-hidden="true"><span class="base"><span class="mord">x+1</span></span></span>
</span>`;

const katexDisplay = `
<span class="katex-display"><span class="katex">
  <span class="katex-mathml"><math xmlns="http://www.w3.org/1998/Math/MathML" display="block"><semantics>
    <mrow><mfrac><mi>a</mi><mi>b</mi></mfrac></mrow>
    <annotation encoding="application/x-tex">\\frac{a}{b}</annotation>
  </semantics></math></span>
  <span class="katex-html" aria-hidden="true"><span class="base"><span class="mord">ab</span></span></span>
</span></span>`;

async function run() {
  await test('KaTeX 行内公式 → $...$', async () => {
    const node = containerFromHtml(`<p>爱因斯坦说 ${katexInline} 是错的</p>`);
    const { markdown } = await JellyMarkdown.extractMarkdown(node);
    assertIncludes(markdown, '$x+1$', 'Markdown');
    assert(!markdown.includes('annotation'), '不应泄漏 annotation 标签');
  });

  await test('KaTeX display 公式 → $$...$$', async () => {
    const node = containerFromHtml(`<p>公式如下：</p>${katexDisplay}<p>以上。</p>`);
    const { markdown } = await JellyMarkdown.extractMarkdown(node);
    assertIncludes(markdown, '$$\n\\frac{a}{b}\n$$', 'Markdown');
  });

  await test('KaTeX 无 annotation 时降级可见文本', async () => {
    const html = `<p><span class="katex">
      <span class="katex-mathml"><math><semantics><mrow><mi>y</mi><mo>=</mo><mn>2</mn></mrow></semantics></math></span>
      <span class="katex-html" aria-hidden="true"><span class="base">y=2</span></span>
    </span></p>`;
    const node = containerFromHtml(html);
    const { markdown } = await JellyMarkdown.extractMarkdown(node);
    assertIncludes(markdown, '$y=2$', 'Markdown');
  });

  await test('MathJax script[type="math/tex"] → $...$', async () => {
    const node = containerFromHtml(
      `<p>质能方程 <script type="math/tex">E=mc^2</script> 很有名</p>`
    );
    const { markdown } = await JellyMarkdown.extractMarkdown(node);
    assertIncludes(markdown, '$E=mc^2$', 'Markdown');
  });

  await test('MathJax display 模式 → $$...$$', async () => {
    const node = containerFromHtml(
      `<p><script type="math/tex; mode=display">\\int_0^1 x\\,dx</script></p>`
    );
    const { markdown } = await JellyMarkdown.extractMarkdown(node);
    assertIncludes(markdown, '$$\n\\int_0^1 x\\,dx\n$$', 'Markdown');
  });

  await test('GFM 表格', async () => {
    const node = containerFromHtml(`
      <table>
        <thead><tr><th>名称</th><th>价格</th></tr></thead>
        <tbody>
          <tr><td>苹果</td><td>3</td></tr>
          <tr><td>香蕉</td><td>2</td></tr>
        </tbody>
      </table>`);
    const { markdown } = await JellyMarkdown.extractMarkdown(node);
    assertIncludes(markdown, '| 名称 | 价格 |', 'Markdown');
    assertMatch(markdown, /\|\s*-{3,}/, '分隔行');
    assertIncludes(markdown, '| 苹果 | 3 |', 'Markdown');
  });

  await test('代码块带语言标记 → ```lang', async () => {
    const node = containerFromHtml(
      `<pre><code class="language-python">def hello():\n    print("hi")</code></pre>`
    );
    const { markdown } = await JellyMarkdown.extractMarkdown(node);
    assertIncludes(markdown, '```python', 'Markdown');
    assertIncludes(markdown, 'def hello():', 'Markdown');
    assertMatch(markdown, /```\s*$|```\n/m, '围栏闭合');
  });

  await test('图片 → base64 data URI', async () => {
    const node = containerFromHtml(
      `<p><img src="https://example.com/cat.png" alt="小猫"></p>`
    );
    const { markdown, html, failedImages } = await JellyMarkdown.extractMarkdown(node, {
      resolveImage: async (src) => 'data:image/png;base64,iVBORw0KGgo='
    });
    assertIncludes(markdown, '![小猫](data:image/png;base64,iVBORw0KGgo=)', 'Markdown');
    assertIncludes(html, 'data:image/png;base64,iVBORw0KGgo=', 'HTML');
    assert(failedImages.length === 0, '不应有失败图片');
  });

  await test('图片 fetch 失败 → 保留 URL 且文末列出', async () => {
    const node = containerFromHtml(
      `<p><img src="https://chatgpt.com/authed-img.png" alt="生成图"></p>`
    );
    const { markdown, failedImages } = await JellyMarkdown.extractMarkdown(node, {
      resolveImage: async () => null
    });
    assertIncludes(markdown, '![生成图](https://chatgpt.com/authed-img.png)', 'Markdown');
    assertIncludes(markdown, '图片拉取失败', 'Markdown');
    assertIncludes(markdown, '- https://chatgpt.com/authed-img.png', 'Markdown');
    assert(failedImages.length === 1, 'failedImages 应记录 1 条');
  });

  await test('嵌套列表', async () => {
    const node = containerFromHtml(
      `<ul><li>甲<ul><li>乙</li><li>丙</li></ul></li><li>丁</li></ul>`
    );
    const { markdown } = await JellyMarkdown.extractMarkdown(node);
    assertMatch(markdown, /^-\s+甲/m, '一级列表');
    assertMatch(markdown, /^\s{2,}-\s+乙/m, '二级列表应缩进');
    assertMatch(markdown, /^-\s+丁/m, '一级列表第二项');
  });

  await test('加粗 + 链接混合', async () => {
    const node = containerFromHtml(
      `<p>这是<strong>重点</strong>，详见<a href="https://example.com/doc">文档</a>。</p>`
    );
    const { markdown } = await JellyMarkdown.extractMarkdown(node);
    assertIncludes(markdown, '**重点**', 'Markdown');
    assertIncludes(markdown, '[文档](https://example.com/doc)', 'Markdown');
  });

  await test('标题 / 引用 / 行内代码', async () => {
    const node = containerFromHtml(
      `<h2>小节</h2><blockquote><p>引用一句话</p></blockquote><p>用 <code>npm run</code> 启动</p>`
    );
    const { markdown } = await JellyMarkdown.extractMarkdown(node);
    assertIncludes(markdown, '## 小节', 'Markdown');
    assertMatch(markdown, /^>\s*引用一句话/m, '引用');
    assertIncludes(markdown, '`npm run`', 'Markdown');
  });

  await test('整段 AI 回复组合场景', async () => {
    const node = containerFromHtml(`
      <h3>解答</h3>
      <p>先看公式 ${katexInline}：</p>
      ${katexDisplay}
      <table><thead><tr><th>a</th><th>b</th></tr></thead>
      <tbody><tr><td>1</td><td>2</td></tr></tbody></table>
      <pre><code class="language-js">console.log(1)</code></pre>
      <ul><li>要点一</li><li>要点二</li></ul>`);
    const { markdown } = await JellyMarkdown.extractMarkdown(node);
    assertIncludes(markdown, '### 解答', 'Markdown');
    assertIncludes(markdown, '$x+1$', 'Markdown');
    assertIncludes(markdown, '$$\n\\frac{a}{b}\n$$', 'Markdown');
    assertIncludes(markdown, '| a | b |', 'Markdown');
    assertIncludes(markdown, '```js', 'Markdown');
    assertMatch(markdown, /^-\s+要点一/m, '列表');
  });

  console.log(`\n${passed} passed, ${failed} failed`);
  process.exit(failed ? 1 : 0);
}

run();
