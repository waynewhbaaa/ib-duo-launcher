# IB Duo Launcher

**Windows · C# · WinForms**　[快速开始](#start) · [修改界面](CONTRIBUTING.md) · [启动流程](docs/ARCHITECTURE.md) · [MIT](LICENSE)

Windows launcher UI and session management for a two-player desktop setup. The default build runs offline with simulated devices. No game, server or patches are included.

这个仓库同时维护玩家 P1 和主机 P2 的启动器。界面、按钮操作、状态更新、设置校验、窗口管理和事件日志都能在这里审阅。默认构建用虚构数据演示两端操作，方便开发者在自己的电脑上改界面、复现状态、提交 PR。

**运行范围**　公开版使用内存里的模拟机台。点击「临时放行」不会修改防火墙，点击「启动」不会运行游戏，「保存设置」只在本次预览中生效。实际联机需要独立的本机适配器和运行环境。本库不提供卡服、游戏、补丁、第三方 DLL、下载链接或真实机台配置。

<a id="start"></a>
## 快速开始

1. 在 Windows 10 或 11 x64 上安装 [.NET 10 SDK](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0)。只有 Runtime 时不能编译。
2. 克隆自己的 Fork，或从 GitHub 的 **Code → Download ZIP** 下载并完整解压。使用单独的开发目录。
3. 双击下面的脚本。首次运行会编译项目，无需 Python、游戏资源、VPN 或管理员权限。

| 入口 | 用途 |
| --- | --- |
| [Preview-P1.cmd](Preview-P1.cmd) | 玩家 P1。查看首次安装、手柄、窗口分辨率和启动流程 |
| [Preview-Host.cmd](Preview-Host.cmd) | 主机 P2。逐项模拟服务准备、朋友加入、机台启动和结算 |
| [Check.cmd](Check.cmd) | 编译两端并运行隐藏窗口测试。成功会显示 `PASS P1` 和 `PASS Host` |

切换到预览窗口后，可用这些按键直接查看不同状态。若有其他应用监听全局热键，请先退出它们。

| F5 | F6 | F7 | F8 | F9 |
| --- | --- | --- | --- | --- |
| 初次使用 | 对战中 | 心跳延迟 | 本轮结束 | 恢复待机 |

试试在主机端按 **F8**，点「事件日志 → 对战」，再切回「全部」。可以看到示例对战结果、P2 发起 FORCE END 和 P1 跟随结束的先后顺序。

## 改哪里

| 目标 | 主要文件 |
| --- | --- |
| 颜色、字形、按钮、圆角和焦点样式 | [UI/Style.cs](src/UI/Style.cs) |
| 导航、主页面、设置、帮助和控件布局 | [UI/Desktop.cs](src/UI/Desktop.cs) |
| 最近事件、日志过滤、翻页和昵称显示 | [UI/EventView.cs](src/UI/EventView.cs) |
| 按钮操作、进度、取消和结束顺序 | [Launcher/Actions.cs](src/Launcher/Actions.cs) |
| 角色接口和机台窗口跟踪 | [Backend.cs](src/Launcher/Backend.cs)、[Session.cs](src/Launcher/Session.cs) |
| 设置解析、保存校验、事件模型 | [Settings.cs](src/Launcher/Settings.cs)、[Journal.cs](src/Launcher/Journal.cs) |
| 演示场景和离线测试 | [Preview](src/Preview)、[Checks.cs](tests/Checks.cs) |

喜欢改配色的话，先调整 `Style.cs` 里的 `Blue` 或 `Green`，关闭预览后再次运行脚本看效果。改动前后可各留一张模拟界面截图。请勿在公开讨论中粘贴个人配置、真实日志或卡片信息。

本项目由社区独立维护。MIT 许可证仅适用于本仓库内的代码和相关文档，第三方产品及素材的权利归各自权利人。
