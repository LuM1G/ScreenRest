# ScreenRest

简体中文 | [English](README.en.md)

**一键假息屏** —— 按下热键，屏幕瞬间全黑、鼠标隐藏，看上去像显示器已经关了；系统却完全醒着：下载照跑、编译照转、挂机任务不停，不会自动息屏、睡眠或锁屏。再按一次回到桌面。

适合下班挂机跑任务，或者离开工位时不想让人看到屏幕。

## 功能

- 所有显示器变纯黑并隐藏光标，托盘只有一个低调的小图标
- 真·黑下去：黑屏同时把硬件背光降到 0（外接屏走 DDC/CI，笔记本走 WMI），恢复时写回原亮度
- 系统保持唤醒，黑屏期间不会自动息屏、睡眠或锁屏
- 热键秒切；多显示器一屏一个黑窗，插拔显示器自动跟上
- 防误触：遮罩接管焦点、吞掉 Alt+F4，不进 Alt+Tab 和任务栏
- 装了 [OpenRGB](https://openrgb.org) 时顺带灭掉 RGB 灯

喜欢就点个 **Star ⭐**，有问题欢迎提 [Issue](../../issues)。

## 快速开始

1. 下载 `ScreenRest.exe`（约 60 KB，免安装）：[GitHub Releases](../../releases) ｜ [Gitee Releases](https://gitee.com/LuM1G/ScreenRest/releases)
2. 双击运行，托盘出现小图标
3. 按 `Ctrl+Alt+M` 黑屏，再按一次恢复
4. 退出：右键托盘图标 → 退出

## 设置

右键托盘图标：

- **热键**：`Ctrl+Alt+M` / `Ctrl+Alt+B` / `Ctrl+Shift+M` / `Ctrl+Alt+F12` / `Win+Alt+M`，选中立即生效；被占用会提示并保留原热键
- **黑屏时降低背光**：把硬件亮度降到 0（默认开）
- **关闭 RGB 灯光**：装了 OpenRGB 时灭灯（默认开）
- **按任意键恢复**：黑屏时按任意键即恢复（默认关）

## 常见问题

**杀毒软件报毒？** 未签名 exe 偶有误报，加白名单即可。

**黑屏时按 Win 键？** 黑屏只是画面遮挡，系统按键仍会弹出系统界面，离开前请锁好敏感内容。

**忘了热键 / 程序异常？** 按 `Ctrl+Alt+Del` 打开任务管理器结束进程即可。若背光停在 0，重新运行 `ScreenRest.exe` 会自动还原。

**会不会改坏原亮度？** 不会。修改前先读取并保存原值，恢复、退出和下次启动都会写回；只有被强杀且不再启动时才会停在最低亮度。降到 0 仍有一点点微光属于面板物理限制；外接屏完全不变暗请检查 OSD 里是否开启了 DDC/CI。

**RGB 灯怎么开回来？** OpenRGB 命令行无法复原原灯效，建议在它界面里把常用灯效存成 profile，想亮灯时加载。

## 从源码构建

双击 `build.cmd`，使用 Windows 自带的 `csc.exe`，无需安装任何开发工具。产物是单个 `ScreenRest.exe`。

## 工作原理

- 每块屏一个无边框纯黑置顶窗口（`WS_EX_TOOLWINDOW`），并隐藏光标
- 用 DDC/CI 读取并保存亮度，取不到则 WMI 兜底，然后设为 0；原值存在 `%LOCALAPPDATA%\ScreenRest\brightness.state`，被强杀后下次启动自动还原
- 用进程级 `PowerCreateRequest` 阻止息屏、睡眠和锁屏（`powercfg /requests` 里可见）
- `RegisterHotKey` 注册全局热键（带 `MOD_NOREPEAT`，长按不会反复切换）；DPI 由 `app.manifest` 声明

## 许可证

[MIT](LICENSE)
