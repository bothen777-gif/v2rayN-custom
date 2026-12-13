# 修改说明

本仓库基于 [2dust/v2rayN](https://github.com/2dust/v2rayN) 8.0.5 版本，遵循 GPL-3.0 许可证（见 LICENSE）。

相对上游的修改：
- 新增 `.github/workflows/build-installer.yml`：在 GitHub Actions 上为 Windows 11 x64 构建 exe 安装包（调用上游 `scripts/package-windows.ps1`，自动打包 Xray 和 sing-box 内核）。
- 上游的原有工作流移到 `.github/workflows-upstream/`，不再自动运行（它们依赖上游的签名密钥，并会消耗 Actions 额度）。
- 程序代码本身暂未改动。

## 如何获取安装包
- 每次推送到 master：在仓库 Actions 页面打开最近一次 “Build Win11 x64 installer” 运行，底部 Artifacts 里下载。
- 推送 `v8.0.5` 这样的标签：安装包会自动发布到 Releases。
