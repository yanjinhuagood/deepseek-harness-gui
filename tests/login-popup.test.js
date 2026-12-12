const assert = require("node:assert/strict");
const test = require("node:test");
const vm = require("node:vm");
const fs = require("node:fs");
const path = require("node:path");

function createWindow() {
  const messages = [];
  const originalCalls = [];
  const layers = [];
  const listeners = new Map();
  const observers = [];
  const rect = { x: 100, y: 120, width: 800, height: 600 };
  const document = {
    documentElement: { append(layer) { layers.push(layer); } },
    createElement() {
      const viewport = { getBoundingClientRect: () => rect };
      const address = {};
      const button = {
        addEventListener(_type, callback) { this.click = callback; }
      };
      const layer = {
        viewport, address, button, removed: false,
        attachShadow() {
          return {
            querySelector(selector) {
              return { ".viewport": viewport, ".address": address, "button": button }[selector];
            }
          };
        },
        remove() { this.removed = true; }
      };
      return layer;
    }
  };
  class ResizeObserver {
    constructor(callback) { this.callback = callback; observers.push(this); }
    observe() {}
    disconnect() { this.disconnected = true; }
  }
  const window = {
    open(...args) { originalCalls.push(args); return "original"; },
    external: { sendMessage(message) { messages.push(JSON.parse(message)); } },
    innerWidth: 1200, innerHeight: 900,
    addEventListener(type, callback) { listeners.set(type, callback); },
    removeEventListener(type, callback) { if (listeners.get(type) === callback) listeners.delete(type); }
  };
  const script = fs.readFileSync(path.join(__dirname, "..", "src", "LoginPopup", "LoginPopupScript.js"), "utf8");
  vm.runInNewContext(script, { window, document, ResizeObserver, crypto: require("node:crypto").webcrypto, URL });
  return { window, messages, originalCalls, layers, listeners, observers, rect };
}

test("login opens only the official authorization URL and closes by id", () => {
  const { window, messages } = createWindow();
  const popup = window.open("about:blank", "_blank");
  popup.location.replace("https://platform.deepseek.com/dsh/authorize?example=1");
  assert.equal(messages.length, 1);
  assert.equal(messages[0].action, "open");
  assert.equal(messages[0].url, "https://platform.deepseek.com/dsh/authorize?example=1");
  assert.deepEqual(messages[0].bounds, {
    x: 100, y: 120, width: 800, height: 600, viewportWidth: 1200, viewportHeight: 900
  });
  window.__dshLoginPopupClosed(messages[0].id);
  assert.equal(popup.closed, true);
  popup.close();
  assert.equal(messages.length, 1);
});

test("rejects foreign and non-HTTPS login destinations", () => {
  const { window, messages } = createWindow();
  for (const url of ["https://example.com/dsh/authorize", "http://platform.deepseek.com/dsh/authorize",
    "https://platform.deepseek.com:444/dsh/authorize", "https://platform.deepseek.com/other"]) {
    const popup = window.open("about:blank", "_blank");
    popup.location.replace(url);
    assert.equal(popup.closed, true);
  }
  assert.equal(messages.length, 0);
});

test("close targets the current popup and regular links keep their original handler", () => {
  const { window, messages, originalCalls } = createWindow();
  assert.equal(window.open("https://example.com", "_blank", "noopener"), "original");
  assert.equal(originalCalls.length, 1);
  const popup = window.open("about:blank", "_blank");
  popup.location.replace("https://platform.deepseek.com/dsh/authorize");
  popup.close();
  assert.equal(messages[1].action, "close");
  assert.equal(messages[1].id, messages[0].id);
});

test("overlay tracks its bounds and cleans up on trusted close", () => {
  const { window, messages, layers, observers, listeners, rect } = createWindow();
  const popup = window.open("about:blank", "_blank");
  popup.location.replace("https://platform.deepseek.com/dsh/authorize");
  window.__dshLoginPopupAddress(messages[0].id, "https://platform.deepseek.com");
  assert.equal(layers[0].address.textContent, "https://platform.deepseek.com");
  rect.width = 700;
  observers[0].callback();
  assert.equal(messages[1].action, "bounds");
  assert.equal(messages[1].bounds.width, 700);
  layers[0].button.click({ isTrusted: false });
  assert.equal(popup.closed, false);
  layers[0].button.click({ isTrusted: true });
  assert.equal(popup.closed, true);
  assert.equal(messages[2].action, "close");
  assert.equal(layers[0].removed, true);
  assert.equal(observers[0].disconnected, true);
  assert.equal(listeners.has("resize"), false);
});

test("opening another login closes and removes the previous overlay", () => {
  const { window, messages, layers } = createWindow();
  const first = window.open("about:blank", "_blank");
  first.location.replace("https://platform.deepseek.com/dsh/authorize");
  const second = window.open("about:blank", "_blank");
  second.location.replace("https://platform.deepseek.com/dsh/authorize");
  assert.equal(first.closed, true);
  assert.equal(layers[0].removed, true);
  assert.deepEqual(messages.map(message => message.action), ["open", "close", "open"]);
  window.__dshLoginPopupClosed(messages[2].id);
  assert.equal(second.closed, true);
  assert.equal(layers[1].removed, true);
});
