const assert = require("node:assert/strict");
const test = require("node:test");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

function setup() {
  function element() {
    const classes = new Set(["determinate"]);
    return {
      textContent: "", attributes: {},
      classList: { add: name => classes.add(name), remove: name => classes.delete(name), contains: name => classes.has(name) },
      setAttribute(name, value) { this.attributes[name] = value; },
      removeAttribute(name) { delete this.attributes[name]; },
      toggleAttribute(name, enabled) { if (enabled) this.attributes[name] = ""; else delete this.attributes[name]; },
      style: { setProperty(name, value) { this[name] = value; } }
    };
  }
  const elements = Object.fromEntries(["status", "progress", "download-details", "stages", "stage-details", "installation-progress", "startup-progress"].map(id => [id, element()]));
  elements["installation-progress"].hidden = true;
  elements["startup-progress"].hidden = false;
  elements.stages.children = Array.from({ length: 4 }, element);
  const window = {};
  const script = fs.readFileSync(path.join(__dirname, "..", "src", "InstallerProgress.js"), "utf8");
  vm.runInNewContext(script, { window, document: { getElementById: id => elements[id] } });
  return { elements, update: window.__dshUpdateProgress };
}

test("Node.js download shows exact downloaded, total, percentage and remaining amounts", () => {
  const { elements, update } = setup();
  update({ message: "下载中", stage: 1, downloadedBytes: 1024 * 1024, totalBytes: 4 * 1024 * 1024 });
  assert.equal(elements["download-details"].textContent, "1.0 MB / 4.0 MB · 25.0% · 剩余 3.0 MB");
  assert.equal(elements.progress.style["--progress"], "25%");
  assert.equal(elements.stages.attributes["aria-valuenow"], 0);
});

test("completed Node.js download remains visible during later stages", () => {
  const { elements, update } = setup();
  update({ message: "下载完成", stage: 2, downloadedBytes: 1024, totalBytes: 1024 });
  for (const stage of [2, 3, 4, 5]) {
    update({ message: "继续安装", stage });
    assert.equal(elements.progress.style["--progress"], "100%");
    assert.equal(elements["download-details"].textContent, "1.0 KB / 1.0 KB · 100.0% · 剩余 0 B");
    assert.equal(elements.stages.attributes["aria-valuenow"], stage - 1);
    assert.equal(elements.stages.children.filter(item => "data-complete" in item.attributes).length, stage - 1);
  }
  assert.equal(elements["stage-details"].textContent, "已完成 · 已完成 4/4 阶段");
});

test("unknown download length does not fabricate a percentage", () => {
  const { elements, update } = setup();
  update({ message: "下载中", stage: 1, downloadedBytes: 1024, totalBytes: null });
  assert.equal(elements["download-details"].textContent, "已下载 1.0 KB · 总大小和剩余大小未知");
  assert.equal(elements.progress.classList.contains("determinate"), false);
  assert.equal(elements.progress.attributes["aria-valuenow"], undefined);
});

test("reusing an existing runtime never shows the installer", () => {
  const { elements, update } = setup();
  for (const stage of [4, 5]) {
    update({ message: "启动中", stage });
    assert.equal(elements["installation-progress"].hidden, true);
    assert.equal(elements["startup-progress"].hidden, false);
    assert.equal(elements.status.textContent, "启动中");
  }
});

test("first installation shows progress through service startup", () => {
  const { elements, update } = setup();
  for (const stage of [0, 1, 2, 3, 4, 5]) {
    update({ message: "首次安装", stage });
    assert.equal(elements["installation-progress"].hidden, false);
    assert.equal(elements["startup-progress"].hidden, true);
  }
});

test("download information buffered before the page is ready still reveals installation", () => {
  const { elements, update } = setup();
  update({ message: "启动中", stage: 4, downloadedBytes: 1024, totalBytes: 1024 });
  assert.equal(elements["installation-progress"].hidden, false);
  assert.equal(elements.progress.style["--progress"], "100%");
});
