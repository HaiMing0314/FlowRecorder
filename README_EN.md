# FlowRecorder · Windows macro recorder

**Record a workflow once. Replay it all or loop just the steps you choose.** FlowRecorder turns clicks, drags, scrolling and common control keys into an editable script. It runs locally, with no coding, account or AI model required.

**[Download the Windows EXE](https://github.com/HaiMing0314/FlowRecorder/releases/latest/download/FlowRecorder.exe)** · [ZIP with guides](https://github.com/HaiMing0314/FlowRecorder/releases/latest/download/FlowRecorder-Windows.zip) · [Release notes and checksums](https://github.com/HaiMing0314/FlowRecorder/releases/latest) · [中文](README.md)

Windows 10/11 with .NET Framework 4.8. **The app interface is in Chinese.** The labels below match the buttons in the app. The standalone EXE needs no installation or PowerShell scripts. It is unsigned. Compare its SHA-256 hash with `SHA256SUMS.txt` from the same release.

## What can you automate?

Use FlowRecorder in **one visible, focused window** where controls stay in predictable positions.

- **Desktop apps** — Open an album, then advance to the next photo every five seconds.
- **UI testing** — Repeat a menu or view change. Restart from a specific step to check a fix.
- **Mobile games on PC** — Enter an event once, repeat a challenge five times, then return home. When match length varies, wait for a stable color on the results screen before clicking.

For that last example, record six steps. Steps 1–2 open the event, steps 3–5 start a challenge, collect the reward and return to the event, and step 6 goes home. In **编辑任务 → 循环与分支**, loop steps **3–5** five times, including the first pass. Each task supports one continuous loop range.

## Try it in one window

Start with two tabs that stay in place. Record a click on the second tab and a click back to the first.

1. **Pick the window.** Click **拾取目标窗口**, switch to the app and press `Ctrl+Shift+F8`. To start a closed app, select its EXE with **选择窗口程序** and click **启动程序**. Each executable path has its own task list. Use matching privileges for elevated apps.
2. **Record.** Click **录制新任务**, return to the starting view and press `Ctrl+Shift+F8`. Perform the actions, press `Ctrl+Shift+F9`, name the task and save it.
3. **Replay.** Check the task, click **回放选中任务**, return to the same starting view and press `Ctrl+Shift+F8`. Keep the window in the foreground.

**Pause or resume** with `Ctrl+Shift+F7`. **Stop** with `Ctrl+Shift+F9`.

## Example · two possible match results

![Sample task queue, editor, branching and playback order](docs/tour.gif)

This walkthrough uses sample data. It shows the recorder UI without connecting to a live game. At step 5, a win collects a reward and jumps to step 7. A loss skips step 5 and runs step 6. Both paths continue through steps 7–8. See the [branch settings](docs/editor.png) and [color checks](docs/check.png).

## Edit, test and share

- **Input** — Left and right clicks, left-button drags and vertical scrolling. Enable **录制控制键** to capture single presses of arrows, Space, Enter, Esc, Tab and F1–F4. Text entry, shortcuts, held keys, background playback and multi-window workflows are unsupported.
- **Playback** — New recordings use coordinates and delays. Color checks are off by default. Disable **设置 → 拟人操作** for fixed positions and delays. When switching tasks, confirm with `Ctrl+Shift+F8` unless the next task has a start check.
- **Testing** — **只验画面** samples colors without clicking. **测试此步** executes one action. **从此步回放** runs from the selected step once without the initial screen check or loops.
- **Waiting** — Sample a stable color before the next action. Avoid animations and avatars. A second color can trigger a different branch. Jump forward or enter `0` to end the round.
- **Screenshots** — Step and failure captures are opt-in under **设置**. Click a thumbnail to see the action point in cyan and its optional click region in gold. Checks sample the visible screen independently of stored images.
- **Sharing** — **导出任务** saves tasks for one application to a `.flow.json` file. **导入任务** adds them disabled. Prefer the original client size and DPI. Proportional conversion is available for aspect ratios within 0.5%. Verify the layout and actions before enabling a task. Follow the target application's rules.
- **Privacy** — Data lives in `%LOCALAPPDATA%\FlowRecorder`. Exports exclude screenshots, logs and installation paths. Review names and notes before sharing.

[User manual (Chinese)](功能说明.md) · [Offline sharing (Chinese)](分享指南.md) · [Report an issue or share a use case](https://github.com/HaiMing0314/FlowRecorder/issues/new)

## Build and test

Run these commands from the repository root in Windows PowerShell 5.1. The package and checksums appear in `dist/`.

```powershell
.\build.ps1 -Package
.\tests\Playback.ps1
.\tests\TaskSharing.ps1
.\tests\Captures.ps1
```
