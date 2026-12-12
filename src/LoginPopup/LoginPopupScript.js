(() => {
  if (window.__dshLoginPopupInstalled) return;
  window.__dshLoginPopupInstalled = true;
  const originalOpen = window.open;
  const popups = new Map();
  let activePopup;
  const send = (action, id, extra = {}) => window.external.sendMessage(JSON.stringify({
    kind: "dsh-login-popup", action, id, ...extra
  }));
  function showOverlay(id, popup, url) {
    if (activePopup === popup) return;
    activePopup?.close();
    activePopup = popup;
    const layer = document.createElement("div");
    layer.id = "dsh-login-overlay";
    document.documentElement.append(layer);
    const shadow = layer.attachShadow({ mode: "closed" });
    shadow.innerHTML = `
      <style>
        :host { position: fixed; inset: 32px 0 0; z-index: 2147483646;
          font: 13px "Segoe UI", "Microsoft YaHei UI", sans-serif; }
        * { box-sizing: border-box; }
        .backdrop { position: absolute; inset: 0; display: grid; place-items: center;
          background: #0009; padding: 16px; }
        .panel { width: min(920px, 100%); height: min(760px, 100%);
          min-height: 0; display: flex; flex-direction: column; overflow: hidden;
          border: 1px solid #444; border-radius: 9px; background: #141416;
          box-shadow: 0 16px 48px #0006; color: #eee; }
        header { height: 40px; flex: none; display: flex; align-items: center;
          gap: 12px; padding-left: 16px; background: #232326; }
        .title { flex: none; font-weight: 600; }
        .address { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis;
          white-space: nowrap; color: #b6b6bd; }
        button { flex: none; width: 44px; height: 40px; border: 0; background: transparent;
          color: inherit; font: 22px "Segoe UI", sans-serif; cursor: pointer; }
        button:hover { background: #e81123; color: white; }
        button:focus-visible { outline: 2px solid #6c98f5; outline-offset: -3px; }
        .viewport { flex: 1; min-height: 0; background: #141416; }
      </style>
      <div class="backdrop">
        <section class="panel" role="dialog" aria-modal="true" aria-label="DeepSeek 账号登录">
          <header><span class="title">DeepSeek 账号登录</span>
            <span class="address"></span><button aria-label="关闭登录" title="关闭">×</button></header>
          <div class="viewport"></div>
        </section>
      </div>
    `;
    const viewport = shadow.querySelector(".viewport");
    const address = shadow.querySelector(".address");
    address.textContent = new URL(url).origin;
    shadow.querySelector("button").addEventListener("click", event => {
      if (event.isTrusted) popup.close();
    });
    const bounds = () => {
      const rect = viewport.getBoundingClientRect();
      return { x: rect.x, y: rect.y, width: rect.width, height: rect.height,
        viewportWidth: window.innerWidth, viewportHeight: window.innerHeight };
    };
    const observer = new ResizeObserver(() => {
      if (!popup.closed) send("bounds", id, { bounds: bounds() });
    });
    observer.observe(viewport);
    const resized = () => { if (!popup.closed) send("bounds", id, { bounds: bounds() }); };
    window.addEventListener("resize", resized);
    popup.cleanup = () => {
      observer.disconnect();
      window.removeEventListener("resize", resized);
      layer.remove();
      if (activePopup === popup) activePopup = undefined;
    };
    popup.setAddress = value => { address.textContent = value; };
    send("open", id, { url, bounds: bounds() });
  }
  window.__dshLoginPopupClosed = id => {
    const popup = popups.get(id);
    if (popup) {
      popup.closed = true;
      popup.cleanup?.();
      popups.delete(id);
    }
  };
  window.__dshLoginPopupAddress = (id, address) => popups.get(id)?.setAddress?.(address);
  window.open = function (url, target, features) {
    if (url !== "about:blank" || target !== "_blank" || features)
      return originalOpen.apply(this, arguments);
    const id = crypto.randomUUID();
    const popup = {
      closed: false,
      opener: null,
      location: {
        replace(destination) {
          if (popup.closed) return;
          let parsed;
          try { parsed = new URL(destination); } catch { popup.closed = true; popups.delete(id); return; }
          if (parsed.protocol !== "https:" || parsed.hostname !== "platform.deepseek.com" ||
              parsed.port || parsed.username || parsed.password || parsed.pathname !== "/dsh/authorize") {
            popup.closed = true;
            popups.delete(id);
            return;
          }
          showOverlay(id, popup, parsed.href);
        }
      },
      close() {
        if (popup.closed) return;
        popup.closed = true;
        popup.cleanup?.();
        popups.delete(id);
        send("close", id);
      }
    };
    popups.set(id, popup);
    return popup;
  };
})();
