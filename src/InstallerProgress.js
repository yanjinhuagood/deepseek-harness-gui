(() => {
  const bar = document.getElementById("progress");
  const details = document.getElementById("download-details");
  const stages = document.getElementById("stages");
  const stageDetails = document.getElementById("stage-details");
  const installation = document.getElementById("installation-progress");
  const startup = document.getElementById("startup-progress");
  const stageNames = ["准备安装", "下载 Node.js", "校验并解压", "安装 Harness", "启动服务", "已完成"];
  let hasDownloadProgress = false;
  let installationStarted = false;

  const formatBytes = bytes => {
    const units = ["B", "KB", "MB", "GB"];
    let unit = 0, value = bytes;
    while (value >= 1024 && unit < units.length - 1) { value /= 1024; unit++; }
    return `${unit === 0 ? Math.round(value) : value.toFixed(1)} ${units[unit]}`;
  };

  window.__dshUpdateProgress = progress => {
    document.getElementById("status").textContent = progress.message;
    installationStarted = installationStarted || progress.stage < 4 || Number.isFinite(progress.downloadedBytes);
    installation.hidden = !installationStarted;
    startup.hidden = installationStarted;
    if (!installationStarted) return;
    const completed = Math.max(0, Math.min(progress.stage - 1, 4));
    stages.setAttribute("aria-valuenow", completed);
    Array.from(stages.children).forEach((item, index) => {
      item.toggleAttribute("data-complete", index < completed);
      item.toggleAttribute("data-current", progress.stage > 0 && index === completed && completed < 4);
    });
    stageDetails.textContent = `${stageNames[progress.stage]} · 已完成 ${completed}/4 阶段`;

    if (Number.isFinite(progress.downloadedBytes)) {
      hasDownloadProgress = true;
      const downloaded = progress.downloadedBytes;
      if (Number.isFinite(progress.totalBytes) && progress.totalBytes > 0) {
        const total = progress.totalBytes;
        const percentage = Math.min(downloaded / total * 100, 100);
        bar.classList.add("determinate");
        bar.style.setProperty("--progress", `${percentage}%`);
        bar.setAttribute("aria-valuenow", percentage);
        details.textContent = `${formatBytes(downloaded)} / ${formatBytes(total)} · ${percentage.toFixed(1)}% · 剩余 ${formatBytes(Math.max(total - downloaded, 0))}`;
      } else {
        bar.classList.remove("determinate");
        bar.removeAttribute("aria-valuenow");
        details.textContent = `已下载 ${formatBytes(downloaded)} · 总大小和剩余大小未知`;
      }
    } else if (!hasDownloadProgress && progress.stage >= 4) {
      bar.classList.add("determinate");
      bar.style.setProperty("--progress", "100%");
      bar.setAttribute("aria-valuenow", 100);
      details.textContent = "已就绪（使用现有运行环境）";
    } else if (!hasDownloadProgress && progress.stage === 1) {
      bar.classList.remove("determinate");
      bar.removeAttribute("aria-valuenow");
      details.textContent = "正在获取下载信息";
    }
  };
})();
