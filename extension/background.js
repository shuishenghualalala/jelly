/*
 * Jelly Markdown Copy — background service worker
 * 替 content script 抓图片转 base64 data URI（content script 直接 fetch 会遇 CORS）
 */
chrome.runtime.onMessage.addListener(function (msg, sender, sendResponse) {
  if (!msg || msg.type !== 'jelly-fetch-image') return false;

  fetch(msg.url, { credentials: 'include' })
    .then(function (resp) {
      if (!resp.ok) throw new Error('HTTP ' + resp.status);
      return resp.blob();
    })
    .then(function (blob) {
      return new Promise(function (resolve, reject) {
        var reader = new FileReader();
        reader.onloadend = function () { resolve(reader.result); };
        reader.onerror = reject;
        reader.readAsDataURL(blob);
      });
    })
    .then(function (dataUri) {
      sendResponse({ ok: true, dataUri: dataUri });
    })
    .catch(function (err) {
      sendResponse({ ok: false, error: String(err) });
    });

  return true; // 异步 sendResponse
});
