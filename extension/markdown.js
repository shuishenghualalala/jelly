/*
 * Jelly Markdown Copy — 提取/转换核心
 *
 * 浏览器 content script 与 Node 测试双环境可加载：
 *   - 浏览器：manifest 按顺序加载 vendor/turndown.js、vendor/turndown-plugin-gfm.js、
 *     本文件，暴露全局 window.JellyMarkdown
 *   - Node：require('./markdown.js')，调用方需先把 TurndownService /
 *     turndownPluginGfm 挂到 globalThis（测试里用 eval 加载 vendor 文件）
 */
(function (root, factory) {
  var api = factory();
  if (typeof module !== 'undefined' && module.exports) {
    module.exports = api;
  }
  root.JellyMarkdown = api;
})(typeof self !== 'undefined' ? self : globalThis, function () {
  'use strict';

  function globals() {
    var g = typeof self !== 'undefined' ? self : globalThis;
    return {
      TurndownService: g.TurndownService,
      gfm: g.turndownPluginGfm
    };
  }

  function createTurndown() {
    var libs = globals();
    if (!libs.TurndownService) {
      throw new Error('TurndownService 未加载');
    }
    var td = new libs.TurndownService({
      headingStyle: 'atx',
      hr: '---',
      bulletListMarker: '-',
      codeBlockStyle: 'fenced',
      emDelimiter: '*'
    });
    if (libs.gfm) {
      td.use(libs.gfm.tables);
      td.use(libs.gfm.strikethrough);
      td.use(libs.gfm.taskListItems);
    }

    // KaTeX：从 <annotation encoding="application/x-tex"> 取原始 LaTeX。
    // 父节点是 .katex-display 视为块级公式。
    td.addRule('katex', {
      filter: function (node) {
        return node.nodeType === 1 && node.classList &&
          node.classList.contains('katex');
      },
      replacement: function (content, node) {
        var annotation = node.querySelector('annotation[encoding="application/x-tex"]');
        var tex = annotation ? annotation.textContent.trim() : '';
        if (!tex) {
          // 降级：取数学语义部分的可见文本，避免 katex-html 重复字符
          var mathml = node.querySelector('.katex-mathml');
          tex = (mathml || node).textContent.trim();
        }
        if (!tex) return '';
        var parent = node.parentNode;
        var isDisplay = parent && parent.nodeType === 1 && parent.classList &&
          parent.classList.contains('katex-display');
        if (isDisplay) return '\n\n$$\n' + tex + '\n$$\n\n';
        return '$' + tex + '$';
      }
    });

    // MathJax / 通用：<script type="math/tex"> 直接藏 LaTeX 源
    td.addRule('mathTexScript', {
      filter: function (node) {
        return node.nodeName === 'SCRIPT' &&
          (node.getAttribute('type') || '').indexOf('math/tex') === 0;
      },
      replacement: function (content, node) {
        var tex = (node.textContent || '').trim();
        if (!tex) return '';
        var mode = node.getAttribute('type') || '';
        if (mode.indexOf('mode=display') !== -1) {
          return '\n\n$$\n' + tex + '\n$$\n\n';
        }
        return '$' + tex + '$';
      }
    });

    return td;
  }

  function isPromiseLike(v) {
    return v && typeof v.then === 'function';
  }

  /*
   * 从 DOM 节点 / DocumentFragment 提取 Markdown。
   * options.resolveImage(src) => Promise<dataURI|null>（null 表示失败，保留原 URL）
   * 返回 Promise<{ markdown, html, failedImages }>
   */
  function extractMarkdown(sourceNode, options) {
    options = options || {};
    var doc = sourceNode.ownerDocument ||
      (sourceNode.nodeType === 9 ? sourceNode : null);
    if (!doc && sourceNode.documentElement) doc = sourceNode; // document 本身
    var container = doc.createElement('div');
    container.appendChild(sourceNode.cloneNode(true));

    var imgs = Array.prototype.slice.call(container.querySelectorAll('img'));
    var failedImages = [];

    var chain = Promise.resolve();
    imgs.forEach(function (img) {
      var src = img.getAttribute('src');
      if (!src || src.indexOf('data:') === 0) return;
      if (typeof options.resolveImage !== 'function') return;
      chain = chain.then(function () {
        var result;
        try {
          result = options.resolveImage(src);
        } catch (e) {
          failedImages.push(src);
          return;
        }
        return Promise.resolve(result).then(function (dataUri) {
          if (dataUri && dataUri.indexOf('data:') === 0) {
            img.setAttribute('src', dataUri);
          } else {
            failedImages.push(src);
          }
        }, function () {
          failedImages.push(src);
        });
      });
    });

    return chain.then(function () {
      var td = createTurndown();
      var md = td.turndown(container);
      if (failedImages.length) {
        md += '\n\n---\n\n以下图片拉取失败，保留原始链接：\n\n' +
          failedImages.map(function (u) { return '- ' + u; }).join('\n');
      }
      return {
        markdown: md,
        html: container.innerHTML,
        failedImages: failedImages
      };
    });
  }

  return {
    createTurndown: createTurndown,
    extractMarkdown: extractMarkdown
  };
});
