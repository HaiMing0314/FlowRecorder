# FlowRecorder · Windows desktop automation and macro recorder

[中文](README.md) · [Task sharing guide (Chinese)](分享指南.md)

![FlowRecorder](assets/banner.png)

Record repetitive mouse actions and common control keys in a Windows desktop app. Replay the full sequence, loop selected steps or share the script offline. No account, server or AI model is required. **The application UI is in Chinese.**

Use it to review items in a list, switch views or repeat a UI test in one foreground window. **Mobile games with Windows PC clients** are a featured use case. Queue daily tasks or wait for a stable color on the results screen before continuing. The walkthrough below shows a game example.

![Illustrative task editor and playback walkthrough using sample data](docs/tour.gif)

## Install

[Windows executable](https://github.com/HaiMing0314/FlowRecorder/releases/latest/download/FlowRecorder.exe) · [ZIP with guides](https://github.com/HaiMing0314/FlowRecorder/releases/latest/download/FlowRecorder-Windows.zip) · [Release notes and checksums](https://github.com/HaiMing0314/FlowRecorder/releases/latest)

Runs on Windows 10/11 with .NET Framework 4.8. The standalone executable needs no PowerShell scripts. It is unsigned. Compare its SHA-256 hash against `SHA256SUMS.txt` from the same release.

## First run

1. Choose **选择窗口程序** to pick the application EXE and **启动程序** to launch it. Alternatively, click **拾取目标窗口**, switch to the running app and press **Ctrl+Shift+F8**. Each executable path has a separate task list. A launcher is optional.
2. Click **录制新任务** and press **Ctrl+Shift+F8** in the target window. Record left or right clicks, left drags and vertical scrolling. Enable **录制控制键** first to capture single presses of arrows, Space, Enter, Esc, Tab and F1–F4. Text, combinations and held keys are unsupported.
3. Press **Ctrl+Shift+F9** to finish and save. In **编辑任务**, use the tabs below the step list to configure task settings, loops and branches, or screen checks.
4. Check the task, click **回放选中任务**, return to its starting screen and press **Ctrl+Shift+F8**. Use **Ctrl+Shift+F7** to pause/resume, **Ctrl+Shift+F9** to stop. Keep the target visible and focused. Use matching privileges for elevated targets.

## Debug and share

- **只验画面** samples colors without clicking. **测试此步** executes one action. **从此步回放** runs from the selected step once without the initial screen check or loops.
- New recordings replay by position and timing without color checks. When switching tasks, confirm with **Ctrl+Shift+F8** unless the next task has a start check. Disable **拟人操作** in **设置** for precise coordinates and delays. For a variable-length wait, manually sample a stable color before the next action. Avoid animated areas and player avatars. Set an alternate sample for a second outcome. Branches can jump forward or end the round with `0`. Optional steps can skip an absent popup on timeout.
- **设置** includes local preferences for humanized input and two opt-in screenshot options. Click the thumbnail in the **截图** column to view a step in either list. The cyan ring marks the recorded point. Set a rectangle or ellipse under **点击浮动范围** to see the outline in gold. Screenshots and color checks use visible screen pixels. Checks sample the live window independently of the saved crop. A failed check or input can save the client area if it is still in focus. Only the newest 30 failure images are retained. Some hardware-rendered apps may produce blank images.
- **导出任务** exports a `.flow.json` file for one program. **导入任务** appends disabled tasks. Screenshots, logs and installation paths stay local. Check manually entered notes and names before sharing.
- Prefer the recorded client size and DPI. Proportional conversion is available for aspect ratios within 0.5%. Verify layout and screen checks before enabling an imported task. Review scripts from others and follow the target app’s rules.

## Build and test

From a Windows PowerShell 5.1 prompt in the repository root, run the following commands. The package and SHA-256 checksums are written under `dist/`.

```powershell
.\build.ps1 -Package
.\tests\Playback.ps1
.\tests\TaskSharing.ps1
.\tests\Captures.ps1
```

The application stores local data under `%LOCALAPPDATA%\FlowRecorder`. The GIF is a walkthrough with sample data, not footage of a live game.
