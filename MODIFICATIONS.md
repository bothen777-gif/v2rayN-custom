# 修改说明

本仓库基于 [2dust/v2rayN](https://github.com/2dust/v2rayN) 8.0.5 版本，遵循 GPL-3.0 许可证（见 LICENSE）。

## 相对上游的修改

### 1. 新增“退出检查”（设置 → 参数设置 → 退出检查）
- 可添加若干“受保护的应用”（浏览 exe，或从正在运行的进程中选择），按“安装文件夹”（默认，适合带启动器/自动更新的应用，如 Gemini）、“完整路径”或“仅进程名”匹配。添加第一个应用时自动打开开关；开关关闭时页面会提示。
- 从托盘图标右键“退出”时弹出检查窗口：只要有受保护应用（可选含子进程）仍在运行，就不允许退出；
  窗口每 2 秒自动重新检查，应用全部退出后才能退出（可选 3 秒倒计时自动退出）。
- 节点锁定（默认开启，可在同一页关闭）：受保护应用运行时，不允许切换到其他节点；订阅更新后重新匹配同一节点、当前节点被删除等自动情况不受影响。
- 未启用或列表为空时，退出行为与原版完全一致。Windows 关机/注销不受影响。
- 代码：`v2rayN.Windows/Views/ExitCheck*.xaml(.cs)`、`v2rayN.Windows/Common/ExitCheckProcessHelper.cs`、
  `ServiceLib/Models/Configs/ConfigItems.cs`（ExitCheckItem）。

### 2. 不在软件内更新 v2rayN 本身
- “检查更新”里 v2rayN 这一项显示为“定制版，不在此更新”，不会被官方原版覆盖。
- Xray / sing-box / mihomo 等核心和 Geo 规则文件照常更新。
- 代码：`ServiceLib/Common/CustomBuild.cs`、`Utils.IsSelfUpdateDisabled()`。

### 3. Tun 始终开启
- 状态栏“启用 Tun”开关始终为开启状态，不能关闭（`CustomBuild.AlwaysOnTun`）。
- 未以管理员身份运行时，启动后自动请求以管理员身份重启（Tun 需要管理员权限）。

### 4. 构建
- `.github/workflows/build-installer.yml`：在 GitHub Actions 上构建 Win11 x64 安装版 exe 和便携版 zip，并发布到 Releases。
- 上游原有工作流移到 `.github/workflows-upstream/`，不再自动运行。
