# 窗口还原助手 · WindowFix

一个绿色的 Windows 小工具：分辨率 / 显示比例被切换之后（例如被「向日葵 / GameViewer」等远程或全屏软件临时改了分辨率），
一键把所有窗口摆回该在的位置，并把「差点满屏、但还差一点」的窗口精确铺满工作区。

![界面](gui-preview.png)

[English](README.md) · **简体中文**

> 默认界面语言是**英文**（方便公开分享）；想要中文界面，在程序里把 **Language** 改成「中文」，确认重启即可。

---

## 下载

Windows 10 / 11（64 位）：到 [Releases](../../releases) 下载 `WindowFix-v1.1.0-win64.zip`，解压后双击 `WindowFix.exe` 即可（绿色单文件，无需安装 .NET）。

想自己编译：下载源码后运行 `build.ps1`（见文末）。

---

## 为什么切换分辨率后窗口会变形

Windows 给每个窗口记的是**绝对像素**的位置和大小（不是百分比），而且这些数据散落在很多地方：

* Windows / 资源管理器：`HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags`（每个文件夹窗口的尺寸、位置、视图）
* `HKCU\Software\Microsoft\Windows\Shell\Bags` / `BagMRU`
* 各个软件自己的配置（Chrome、VS Code、Office、聊天软件……）

所以会出现：

* 2560×1600 下铺满的窗口，切到 1920×1080 后只占屏幕一部分；
* 1920×1080 下铺满的窗口，切回 2560×1600 后「差一点」才铺满，边缘容易点错；
* **没有当场打开的软件**，下次启动时会照着自己记下的旧坐标摆放 —— 这就是「从没打开过的窗口也会变形」。

本工具不去改这些记录，而是**在窗口出现后按当前屏幕立刻修正它**，所以已经开着的、后来才打开的窗口都能覆盖到。

---

## 快速上手（3 步）

1. 双击 `WindowFix.exe`（或桌面上的快捷方式），程序在托盘常驻。
2. 在窗口都摆得顺手的时候，点 **1) Save current layout**（只需一次）。
3. 以后每次分辨率切换完：按 **Ctrl + Alt + R**（或点 **2)** / 托盘菜单）一键还原。

> 只想把「差一点满屏」的窗口铺满：按 **Ctrl + Alt + F**（或点 **3)**）。

---

## 三个按钮

| 按钮 | 作用 |
| --- | --- |
| 1) Save current layout | 记录所有可见窗口的进程、标题、位置、大小（按当时屏幕工作区的比例保存），并记下哪些窗口算「满屏」 |
| 2) Restore layout | 按保存时的相对位置 / 比例还原，换了分辨率也能对上；接近满屏的窗口直接铺满 |
| 3) Fit to screen | 把跑到屏幕外、比屏幕还大、以及「差一点满屏」的窗口修正到当前工作区 |

---

## 自动模式（程序在后台时生效）

* **分辨率变化后自动贴合**：检测到显示器 / 分辨率变化（包括远程软件切换虚拟显示器）后约 1.6 秒自动贴合一次，5 秒后再巡检一次，照顾恢复得比较慢的软件。
* **分辨率变化后自动还原布局**：改为自动还原（优先于自动贴合），适合每次都想要同一个布局。
* **新窗口出现时自动矫正**：任何新出现（或从没打开过）的窗口都会被检查；窗口出现后 15 秒内持续复查，避免软件晚一步才把窗口摆好。
* 正在拖动 / 缩放中的窗口不会被打断（检测到窗口在变化就跳过这一次）。

关闭主窗口 = 缩到托盘继续工作；右键托盘图标 → 退出。

---

## 选项

| 选项 | 说明 |
| --- | --- |
| File Explorer windows only | 只对 `explorer.exe` 的窗口生效 |
| Snap almost-fullscreen windows | 窗口覆盖工作区 ≥ 阈值时，直接吸附成整屏 |
| Remember almost-fullscreen as full | 保存时把接近满屏的窗口记成「满屏」，以后还原就是精确整屏 |
| Auto-fit / Auto-restore after change | 见上一节 |
| Auto-correct new windows | 见上一节 |
| Start with Windows | 写 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`，启动时只显示托盘图标 |
| Snap threshold | 默认 88%；想更保守可调到 95%，想更激进可调到 80% |
| Excluded processes | 如 `game.exe;obs64.exe`，不处理这些程序的窗口 |
| Language | English（默认）/ 中文 / 跟随系统，切换后需重启程序 |

快捷键：**Ctrl + Alt + R** 还原布局，**Ctrl + Alt + F** 贴合屏幕（被其他软件占用时日志里会有提示）。

---

## 文件与日志

* `settings.ini` —— 设置，首次修改选项时生成
* `layouts\default.wfl` —— 保存的布局，纯文本，可用记事本查看
* `WindowFix.log` —— 每次保存 / 还原 / 贴合 / 自动矫正的日志（超过 4 MB 自动重建）
* 想彻底清掉布局：关掉程序，删掉 `layouts` 文件夹即可

---

## 常见问题

**Q：有的窗口按了没反应？**
A：那个程序以管理员身份运行时，本工具（普通权限）无法移动它的窗口，日志里会写「权限不足」。解决：退出本工具，右键 `WindowFix.exe` →「以管理员身份运行」（或给快捷方式勾选「以管理员身份运行」）。

**Q：资源管理器窗口老是记住旧的怪尺寸？**
A：这是 Windows 自己的记录（Bags）。可以先备份、再清掉：

```
reg export "HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell" shell-backup.reg
reg delete "HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags" /f
```

然后在任务管理器里「重新启动」Windows 资源管理器。注意：这会同时清掉文件夹视图 / 排序等记忆，做之前先备份。

**Q：首次运行出现「Windows 已保护你的电脑」？**
A：程序没有证书签名，属于正常提示。点「更多信息 → 仍要运行」。程序只做两件事：枚举窗口 + `SetWindowPos` 移动窗口；不联网、不注入、不改系统文件。

**Q：多显示器？**
A：按每个显示器自己的工作区分别处理；故意横跨两个屏幕的窗口只做「移回可点范围」，不会被硬塞进一个屏幕。

**Q：改分辨率的时候程序必须开着吗？**
A：一键热键和自动模式需要程序在运行（托盘）。只偶尔用的话，每次点开 exe 按一下按钮也可以。

---

## 重新编译 / 二次开发

```
powershell -ExecutionPolicy Bypass -File build.ps1
```

使用系统自带的 .NET Framework 4.x `csc.exe` 编译（无需安装 SDK），产物为 `WindowFix.exe`。

源码结构：

| 文件 | 内容 |
| --- | --- |
| `src\Native.cs` | Win32 P/Invoke |
| `src\WindowScanner.cs` | 显示器 / 窗口枚举与过滤 |
| `src\Ops.cs` | 贴合、还原、捕获布局的算法 |
| `src\LayoutStore.cs` | 布局文件读写 |
| `src\AppConfig.cs` | 设置读写 |
| `src\Localization.cs` | 中英文界面文案 |
| `src\MainForm.cs` | 界面、托盘、热键、自动逻辑 |
| `src\Program.cs` | 入口、命令行、自检 |

自检（只操作自己创建的测试窗口，不动其他程序）：

```
WindowFix.exe selftest
```

结果写入 `selftest.log`。

命令行：

```
WindowFix.exe [gui]                 图形界面
WindowFix.exe save [名称]           保存布局
WindowFix.exe restore [名称]        还原布局
WindowFix.exe fit [--dry-run]       贴合当前屏幕（--dry-run 只打印计划，不移动窗口）
WindowFix.exe list                  列出可处理的窗口
```

---

## 许可证

[MIT](LICENSE)
