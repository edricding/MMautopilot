/* MMRecorder 前端：只负责渲染状态 + 把按钮事件发给 C# */
(function () {
  'use strict';

  var wv = window.chrome && window.chrome.webview ? window.chrome.webview : null;

  function post(msg) {
    try { if (wv) wv.postMessage(msg); } catch (e) { }
  }

  function $(id) { return document.getElementById(id); }

  // ---------- 启动 loading：与 MMautopilot 同款 LOADING 乱码收敛 ----------
  var bootText = $('boot-text');
  var target = 'LOADING';
  var glyphs = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789#%&*+=<>/';
  var step = 0;
  var timer = setInterval(function () {
    step++;
    var reveal = Math.floor(step / 2);
    if (reveal > target.length) reveal = target.length;
    var s = '';
    for (var i = 0; i < target.length; i++) {
      s += i < reveal ? target[i] : glyphs[Math.floor(Math.random() * glyphs.length)];
    }
    if (bootText) bootText.textContent = s + ' █';
  }, 70);
  // 最多 1.2 秒收起（本地页面加载很快，只是给一个仪式感）
  setTimeout(function () {
    clearInterval(timer);
    var boot = $('boot');
    if (boot) boot.classList.add('is-off');
  }, 1100);

  // ---------- 交互 ----------
  document.querySelectorAll('[data-cmd]').forEach(function (b) {
    b.addEventListener('click', function () { post(b.dataset.cmd); });
  });

  var toggle = $('toggle');
  if (toggle) toggle.addEventListener('click', function () { post('toggle'); });

  var save = $('save');
  if (save) save.addEventListener('click', function () { post('save'); });

  var bar = $('titlebar');
  if (bar) bar.addEventListener('mousedown', function (e) {
    if (e.target.closest('button')) return;
    post('drag');
  });

  // 键盘：F9 / F10 也走同一条指令（防止全局热键被别的窗口抢走）
  document.addEventListener('keydown', function (e) {
    if (e.key === 'F9') { e.preventDefault(); post('toggle'); }
    if (e.key === 'F10') { e.preventDefault(); post('toggle'); }
  });

  // ---------- toast ----------
  var toastTimer = null;
  function showToast(text, kind) {
    var t = $('toast');
    if (!t) return;
    t.textContent = text || '';
    t.className = 'rdr-toast' + (kind === 'ok' ? ' is-ok' : (kind === 'err' ? ' is-err' : ''));
    t.hidden = !text;
    if (toastTimer) clearTimeout(toastTimer);
    if (text) toastTimer = setTimeout(function () { t.hidden = true; }, 4000);
  }

  // ---------- 状态渲染 ----------
  function render(st) {
    if (!st || st.t !== 'state') return;

    var status = document.querySelector('.rdr-status');
    if (status) status.classList.toggle('is-recording', !!st.recording);

    var tag = $('state-tag');
    if (tag) {
      tag.textContent = st.recording ? '录制中' : (st.count > 0 ? '已停止' : '待机');
      tag.className = 'tag' + (st.recording ? '' : (st.count > 0 ? ' is-done' : ''));
    }

    var t = $('timer');
    if (t) {
      var secs = Math.floor((st.ms || 0) / 1000);
      t.textContent = String(Math.floor(secs / 60)).padStart(2, '0') + ':' + String(secs % 60).padStart(2, '0');
    }

    var c = $('count');
    if (c) c.textContent = (st.count || 0) + ' 个事件' + (st.count > 0 && !st.recording ? '，可保存' : '');

    var h = $('hint');
    if (h) h.textContent = st.hint || '';

    var btn = $('toggle');
    if (btn) {
      btn.textContent = st.recording ? 'F10 停止录制' : 'F9 开始录制';
      btn.classList.toggle('is-recording', !!st.recording);
    }

    var lc = $('log-count');
    if (lc) lc.textContent = String(st.count || 0);

    if (st.toast) showToast(st.toast, st.toastKind);

    var lines = $('lines');
    if (lines && st.log) {
      lines.textContent = st.log.length ? st.log.join('\n') : '还没有记录';
    }
  }

  if (wv) wv.addEventListener('message', function (ev) { render(ev.data); });
  post('ready');
})();
