# FlowRecorder · GitHub 发布指南

[公开仓库](https://github.com/HaiMing0314/FlowRecorder) · [最新版本](https://github.com/HaiMing0314/FlowRecorder/releases/latest)

## 自动构建与发布

1. 将项目推送到 GitHub，确认 Actions 中的 Windows build and release 成功。普通推送、PR 和手动运行只产生构建产物。
2. 核对 `src/Program.cs` 版本号，检查发行包，在 `.github/releases/vX.Y.Z.md` 写好对应版本的更新说明并提交。在准备发布的提交上创建形如 `v1.0.0` 的标签并推送。推送版本标签会公开发布 Release。
3. 工作流在 Windows 上测试、生成 EXE、ZIP 和 SHA256SUMS.txt，然后下载同一份产物校验哈希。只有推送版本标签的发布作业申请仓库内容写权限。组织策略如限制 Actions 写权限，需由仓库管理员处理。
4. 发布后在 Releases 中检查三个附件，并确认独立 EXE 能启动。构建未配置代码签名。不要上传本地任务、运行日志或实际截图。

在 Windows PowerShell 5.1 中，从仓库根目录运行以下命令可重建品牌图和带示例数据的界面演示。演示脚本会创建临时面板，不会启动游戏。请在 100% 缩放下生成以保持尺寸一致。

```powershell
.\tools\Artwork.ps1
.\build.ps1
.\tools\Tour.ps1
```

## 发布前手动检查

- 新用户打开程序看到空配置，已有配置可以读取。选程序、录制、保存、回放各一次。
- 检查高 DPI、受限窗口、非管理员和管理员模式。尝试操作过程中切走并确认停止。
- 检查真实游戏是否支持按键、取色和截图，使用另一台电脑验证任务包适配。
- 发布包只含程序和配套说明。代码仓库未指定开源许可证。
