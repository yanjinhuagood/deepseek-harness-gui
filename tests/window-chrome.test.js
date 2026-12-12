const assert = require("node:assert/strict");
const test = require("node:test");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

function setup() {
  const messages = [];
  function element(dataset = {}) {
    return {
      dataset, events: {}, attributes: {}, title: "",
      addEventListener(name, callback) { this.events[name] = callback; },
      setAttribute(name, value) { this.attributes[name] = value; },
      toggleAttribute(name, value) { this.attributes[name] = value; }
    };
  }
  const title = element(), sidebar = element(), icon = element();
  const minimize = element({ command: "minimize" });
  const maximize = element({ command: "maximize" });
  const close = element({ command: "close" });
  const edge = element({ edge: "bottom-right" });
  const shadow = {
    querySelector(selector) {
      return { ".drag": title, ".sidebar": sidebar, ".maximize-icon": icon,
        '[data-command="maximize"]': maximize }[selector];
    },
    querySelectorAll(selector) { return selector === "[data-command]" ? [minimize, maximize, close] : [edge]; }
  };
  const host = element();
  host.attachShadow = () => shadow;
  const window = element();
  window.external = { sendMessage: message => messages.push(message) };
  const bodyChildren = [];
  let sidebarTarget = null;
  class MutationObserver {
    constructor(callback) { window.mutationObserver = callback; }
    observe() {}
  }
  const document = {
    documentElement: {},
    head: { append() {} }, body: { append(child) { bodyChildren.push(child); } },
    getElementById() { return null; },
    createElement(tag) { return tag === "div" ? host : element(); },
    querySelector() { return sidebarTarget; }
  };
  const script = fs.readFileSync(path.join(__dirname, "..", "src", "WindowChrome", "WindowChrome.js"), "utf8");
  vm.runInNewContext(`(${script})("test-token")`, { window, document, MutationObserver });
  return {
    window, host, title, sidebar, edge, maximize, minimize, icon, messages, bodyChildren,
    showSidebar() { sidebarTarget = {}; window.mutationObserver(); }
  };
}

test("titlebar inherits the application's body theme", () => {
  const { host, bodyChildren } = setup();
  assert.equal(bodyChildren[0], host);
});

test("window buttons reject synthetic events and send namespaced user actions", () => {
  const { minimize, messages } = setup();
  minimize.events.click({ isTrusted: false });
  assert.deepEqual(messages, []);
  minimize.events.click({ isTrusted: true });
  assert.deepEqual(messages, ["dsh-window:test-token:minimize"]);
});

test("sidebar button stays hidden until the main interface exposes a toggle", () => {
  const { sidebar, showSidebar } = setup();
  assert.equal(sidebar.hidden, true);
  showSidebar();
  assert.equal(sidebar.hidden, false);
});

test("drag and resize wait for a real pointer movement", () => {
  const { title, edge, window, messages } = setup();
  title.events.mousedown({ isTrusted: true, button: 0, screenX: 10, screenY: 10 });
  window.events.mousemove({ isTrusted: true, buttons: 1, screenX: 11, screenY: 10 });
  assert.deepEqual(messages, []);
  window.events.mousemove({ isTrusted: true, buttons: 1, screenX: 14, screenY: 10 });
  edge.events.mousedown({ isTrusted: true, button: 0, screenX: 10, screenY: 10 });
  window.events.mousemove({ isTrusted: true, buttons: 1, screenX: 14, screenY: 10 });
  assert.deepEqual(messages, ["dsh-window:test-token:drag", "dsh-window:test-token:resize-bottom-right"]);
});

test("maximize state updates the accessible button and resize affordances", () => {
  const { window, host, maximize, icon } = setup();
  window.__dshWindowChromeState(true);
  assert.equal(host.attributes.maximized, true);
  assert.equal(maximize.attributes["aria-label"], "还原");
  assert.equal(icon.attributes.d, "M2.5.5h7v7h-2M.5 2.5h7v7h-7z");
  window.__dshWindowChromeState(false);
  assert.equal(host.attributes.maximized, false);
  assert.equal(maximize.attributes["aria-label"], "最大化");
});
