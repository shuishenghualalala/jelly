/*
 * Jelly Markdown Copy — content script
 * 选区监听 + 浮动按钮 + 调提取 + 写剪贴板
 */
(function () {
  'use strict';

  var BTN_ID = 'jelly-md-copy-btn';
  var host = null; // 浮动按钮的 shadow host
  var btn = null;
  var hideTimer = null;

  function getSelection() {
    var sel = window.getSelection();
    if (!sel || sel.isCollapsed || sel.rangeCount === 0) return null;
    if (!String(sel).trim()) return null;
    return sel;
  }

  function selectionRect(sel) {
    var rect = sel.getRangeAt(0).getBoundingClientRect();
    // 某些情况下 range rect 全为 0（如 display:contents 容器），退化用第一个 clientRect
    if (!rect || (rect.width === 0 && rect.height === 0)) {
      var rects = sel.getRangeAt(0).getClientRects();
      if (rects.length) rect = rects[rects.length - 1];
    }
    return rect;
  }

  function ensureButton() {
    if (host) return;
    host = document.createElement('div');
    host.id = BTN_ID;
    host.style.cssText = 'position:fixed;z-index:2147483647;display:none;';
    var shadow = host.attachShadow({ mode: 'open' });
    var style = document.createElement('style');
    style.textContent =
      'button{' +
      'font:500 13px/1 -apple-system,"Segoe UI","Microsoft YaHei",sans-serif;' +
      'background:#FFC93C;color:#3D2E12;border:none;border-radius:999px;' +
      'padding:7px 13px;cursor:pointer;white-space:nowrap;' +
      'box-shadow:0 2px 8px rgba(61,46,18,.25);' +
      'transition:transform .12s ease,background .12s ease;' +
      '}' +
      'button:hover{transform:scale(1.05);background:#FFD45E;}' +
      'button:active{transform:scale(.95);}' +
      'button.done{background:#4CAF50;color:#fff;}';
    btn = document.createElement('button');
    btn.textContent = '📋 Markdown';
    // 按钮自身不能抢选区：阻止 mousedown 默认行为（避免清空选区/丢焦点）
    btn.addEventListener('mousedown', function (e) { e.preventDefault(); });
    btn.addEventListener('click', function () { doCopy(); });
    shadow.appendChild(style);
    shadow.appendChild(btn);
    document.documentElement.appendChild(host);
  }

  function showButton() {
    var sel = getSelection();
    if (!sel) { hideButton(); return; }
    var rect = selectionRect(sel);
    if (!rect) { hideButton(); return; }
    ensureButton();
    var x = Math.min(Math.max(rect.right - 40, 4), window.innerWidth - 120);
    var y = rect.bottom + 8;
    if (y + 40 > window.innerHeight) y = rect.top - 40; // 空间不够放上方
    host.style.left = Math.max(4, x) + 'px';
    host.style.top = Math.max(4, y) + 'px';
    host.style.display = 'block';
  }

  function hideButton() {
    if (host) host.style.display = 'none';
    if (btn) {
      btn.textContent = '📋 Markdown';
      btn.classList.remove('done');
    }
  }

  function feedback(text, done) {
    if (!btn) return;
    btn.textContent = text;
    btn.classList.toggle('done', !!done);
    clearTimeout(hideTimer);
    hideTimer = setTimeout(hideButton, 1500);
  }

  function fetchImageAsDataUri(url) {
    return new Promise(function (resolve) {
      try {
        chrome.runtime.sendMessage({ type: 'jelly-fetch-image', url: url }, function (resp) {
          if (chrome.runtime.lastError || !resp || !resp.ok) {
            resolve(null);
          } else {
            resolve(resp.dataUri);
          }
        });
      } catch (e) {
        resolve(null);
      }
    });
  }

  function writeClipboard(md, html) {
    var rich = null;
    try {
      if (typeof ClipboardItem !== 'undefined') {
        var item = new ClipboardItem({
          'text/plain': new Blob([md], { type: 'text/plain' }),
          'text/html': new Blob([html], { type: 'text/html' })
        });
        rich = navigator.clipboard.write([item]);
      }
    } catch (e) {
      rich = null;
    }
    var fallback = function () {
      return navigator.clipboard.writeText(md);
    };
    if (!rich) return fallback();
    return rich.catch(function () { return fallback(); });
  }

  function doCopy() {
    var sel = getSelection();
    if (!sel) { hideButton(); return; }
    var range = sel.getRangeAt(0);
    var fragment = range.cloneContents();
    var base = document.baseURI || location.href;
    window.JellyMarkdown.extractMarkdown(fragment, {
      resolveImage: function (src) {
        var abs;
        try {
          abs = new URL(src, base).href;
        } catch (e) {
          abs = src;
        }
        return fetchImageAsDataUri(abs);
      }
    }).then(function (result) {
      return writeClipboard(result.markdown, result.html);
    }).then(function () {
      feedback('✓ 已复制', true);
    }).catch(function (err) {
      feedback('✗ 复制失败', false);
      console.error('[Jelly MD Copy]', err);
    });
  }

  // —— 事件监听 ——

  // 选完（mouseup）后才出现按钮
  document.addEventListener('mouseup', function (e) {
    if (host && host.contains(e.target)) return;
    // 等 selection 稳定
    setTimeout(function () {
      if (getSelection()) showButton();
    }, 10);
  }, true);

  // mousedown 到别处时消失
  document.addEventListener('mousedown', function (e) {
    if (host && host.contains(e.target)) return;
    hideButton();
  }, true);

  // 选区清空（如 Esc、点击输入框后程序性清选区）时同步隐藏
  document.addEventListener('selectionchange', function () {
    if (!getSelection()) hideButton();
  });

  // Alt+M 复制当前选区
  document.addEventListener('keydown', function (e) {
    if (e.altKey && !e.ctrlKey && !e.shiftKey &&
        (e.key === 'm' || e.key === 'M' || e.code === 'KeyM')) {
      if (getSelection()) {
        e.preventDefault();
        showButton();
        doCopy();
      }
    }
  }, true);

  // 滚动/缩放时按钮位置失效，直接隐藏（选区仍在，下次 mouseup 或 Alt+M 可再用）
  window.addEventListener('scroll', hideButton, true);
  window.addEventListener('resize', hideButton);
})();
