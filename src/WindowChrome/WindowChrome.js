(token => {
  if (document.getElementById("dsh-window-chrome")) return;
  const send = command => window.external.sendMessage(`dsh-window:${token}:${command}`);
  const style = document.createElement("style");
  style.textContent = `
    html:has(> body > #root), body:has(> #root) { overflow: hidden; }
    #root { box-sizing: border-box; height: 100% !important;
      margin-top: 0 !important; padding-top: 32px !important; }
    html { --dsh-frame-overlay-top: 52px; }
  `;
  document.head.append(style);

  const host = document.createElement("div");
  host.id = "dsh-window-chrome";
  document.body.append(host);
  const shadow = host.attachShadow({ mode: "closed" });
  shadow.innerHTML = `
    <style>
      :host { position: fixed; inset: 0; z-index: 2147483647; pointer-events: none;
        font: 12px "Segoe UI", "Microsoft YaHei UI", sans-serif; }
      * { box-sizing: border-box; }
      header { position: absolute; inset: 0 0 auto; height: 32px; display: flex;
        align-items: center; background: var(--dsw-specific-sidebar-fill, #f7f7f8);
        color: var(--dsw-alias-label-secondary, #4d5159); pointer-events: auto; user-select: none; }
      button { appearance: none; border: 0; margin: 0; padding: 0; height: 32px;
        background: transparent; color: inherit; display: grid; place-items: center; }
      button:hover { background: #80808020; }
      button:focus-visible { outline: 2px solid #4d83ea; outline-offset: -2px; }
      .sidebar { width: 40px; flex: none; }
      .sidebar[hidden] { display: none; }
      .sidebar svg { width: 15px; height: 15px; }
      .drag { flex: 1; height: 100%; display: flex; align-items: center; padding-left: 4px; }
      .controls { display: flex; height: 100%; }
      .controls button { width: 46px; }
      .controls svg { width: 10px; height: 10px; fill: none; stroke: currentColor; stroke-width: 1; }
      .close:hover { background: #e81123; color: #fff; }
      .resize { position: absolute; pointer-events: auto; }
      .top,.bottom { left: 8px; right: 8px; height: 4px; cursor: ns-resize; }
      .top { top: 0; } .bottom { bottom: 0; }
      .left,.right { top: 8px; bottom: 8px; width: 4px; cursor: ew-resize; }
      .left { left: 0; } .right { right: 0; }
      .top-left,.top-right,.bottom-left,.bottom-right { width: 8px; height: 8px; }
      .top-left { top: 0; left: 0; cursor: nwse-resize; }
      .top-right { top: 0; right: 0; cursor: nesw-resize; }
      .bottom-left { bottom: 0; left: 0; cursor: nesw-resize; }
      .bottom-right { bottom: 0; right: 0; cursor: nwse-resize; }
      :host([maximized]) .resize { display: none; }
    </style>
    <header>
      <button class="sidebar" aria-label="切换侧边栏" title="切换侧边栏">
        <svg viewBox="0 0 16 16" fill="none" stroke="currentColor"><rect x="2" y="2" width="12" height="12" rx="1"/><path d="M6 2v12"/></svg>
      </button>
      <div class="drag">DeepSeek Harness</div>
      <div class="controls">
        <button data-command="minimize" aria-label="最小化" title="最小化"><svg viewBox="0 0 10 10"><path d="M0 5h10"/></svg></button>
        <button data-command="maximize" aria-label="最大化" title="最大化"><svg viewBox="0 0 10 10"><path class="maximize-icon" d="M.5.5h9v9h-9z"/></svg></button>
        <button class="close" data-command="close" aria-label="关闭" title="关闭"><svg viewBox="0 0 10 10"><path d="M.5.5l9 9m0-9l-9 9"/></svg></button>
      </div>
    </header>
    <div class="resize top" data-edge="top"></div><div class="resize bottom" data-edge="bottom"></div>
    <div class="resize left" data-edge="left"></div><div class="resize right" data-edge="right"></div>
    <div class="resize top-left" data-edge="top-left"></div><div class="resize top-right" data-edge="top-right"></div>
    <div class="resize bottom-left" data-edge="bottom-left"></div><div class="resize bottom-right" data-edge="bottom-right"></div>
  `;
  const title = shadow.querySelector(".drag");
  const maximize = shadow.querySelector('[data-command="maximize"]');
  const sidebarButton = shadow.querySelector(".sidebar");
  const updateSidebarButton = () => {
    sidebarButton.hidden = !document.querySelector("[data-sidebar-toggle], [data-sidebar-opener]");
  };
  updateSidebarButton();
  if (typeof MutationObserver !== "undefined" && document.documentElement)
    new MutationObserver(updateSidebarButton).observe(document.documentElement, { childList: true, subtree: true });
  sidebarButton.addEventListener("click", event => {
    if (event.isTrusted)
      (document.querySelector("[data-sidebar-toggle]") || document.querySelector("[data-sidebar-opener]"))?.click();
  });
  shadow.querySelectorAll("[data-command]").forEach(button => button.addEventListener("click", event => {
    if (event.isTrusted) send(button.dataset.command);
  }));
  let pending = null;
  const begin = (event, command) => {
    if (event.isTrusted && event.button === 0)
      pending = { x: event.screenX, y: event.screenY, command };
  };
  title.addEventListener("mousedown", event => begin(event, "drag"));
  shadow.querySelectorAll("[data-edge]").forEach(edge =>
    edge.addEventListener("mousedown", event => begin(event, `resize-${edge.dataset.edge}`)));
  window.addEventListener("mousemove", event => {
    if (!pending) return;
    if (!event.isTrusted || !(event.buttons & 1)) { pending = null; return; }
    if (Math.abs(event.screenX - pending.x) + Math.abs(event.screenY - pending.y) < 3) return;
    const command = pending.command;
    pending = null;
    send(command);
  });
  window.addEventListener("mouseup", () => { pending = null; });
  window.addEventListener("blur", () => { pending = null; });
  title.addEventListener("dblclick", event => { if (event.isTrusted) send("maximize"); });
  title.addEventListener("contextmenu", event => {
    if (!event.isTrusted) return;
    event.preventDefault();
    send("system-menu");
  });
  window.__dshWindowChromeState = maximized => {
    host.toggleAttribute("maximized", maximized);
    maximize.title = maximized ? "还原" : "最大化";
    maximize.setAttribute("aria-label", maximize.title);
    shadow.querySelector(".maximize-icon").setAttribute("d", maximized
      ? "M2.5.5h7v7h-2M.5 2.5h7v7h-7z" : "M.5.5h9v9h-9z");
  };
})
