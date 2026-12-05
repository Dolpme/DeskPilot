# DeskPilot

Windows 个人桌面工作台 R2 / 1.2.0：全局文件分类、本地任务、日历、便签与快捷启动 Dock。整合工作台和自由桌面共用本地 SQLite 数据，核心功能无需账号或云服务。

[English](README.md) · [用户手册](docs/USER-GUIDE.md)

## 文件安全

分区保存原始路径引用。拖拽、分类、移除映射、删除分区均不移动、复制、重命名或删除原文件。文件夹映射直接读取原目录。

## 构建与测试

需要 Windows x64、PowerShell 7 和 `global.json` 选择的 .NET 10 SDK。首次恢复依赖需要访问 NuGet。正式 UI 使用 Avalonia 11.3.22，包含集中版本配置与依赖锁文件。

```powershell
pwsh -NoProfile -File scripts/verify-project.ps1
pwsh -NoProfile -File scripts/build-test.ps1
pwsh -NoProfile -File scripts/publish.ps1 -NoRestore
```

构建脚本恢复依赖、编译 Release 并运行四个测试项目，日志及测试结果输出至 `artifacts/`。发布生成自包含应用 `artifacts/staging/release/` 和安装包 `artifacts/staging/installer/DeskPilot-Setup.exe`。请使用发布脚本生成安装包，脚本会嵌入应用载荷与第三方声明。

```powershell
pwsh -NoProfile -File scripts/test-desktop.ps1
pwsh -NoProfile -File scripts/test-installer.ps1
```

集成脚本会启动真实 Windows 进程，使用隔离测试目录。安装测试关闭系统快捷方式注册，在隔离目录验证安装、升级与卸载。

## 使用

运行安装包或发布目录的 `DeskPilot.exe`，发布文件已包含 .NET 运行时。数据默认位于 `%LOCALAPPDATA%\DeskPilot`，卸载保留个人数据。

- 顶部切换工作空间、主题与模式。
- 自由组件拖动标题移动，右下角调整尺寸；菜单设置折叠、锁定、隐藏、透明度与层级。
- `Ctrl+Alt+Space` 唤出，`Ctrl+N` 新任务，`F5` 刷新；全局快捷键可在设置中修改。
- 关闭面板收起到托盘；选择退出保存并结束后台运行。
- `--data-dir <目录>` 隔离数据；`--background` 后台启动；`--exit` 请求同一数据目录的实例保存并退出。

## 工程结构

| 目录 | 职责 |
|---|---|
| `src/DeskPilot.Core` | 领域模型、分类、重复规则、显示器布局算法 |
| `src/DeskPilot.Application` | 业务用例、共享状态、任务、提醒、文件、便签、Dock 与配置 |
| `src/DeskPilot.Infrastructure` | SQLite、序列化、迁移、备份与恢复 |
| `src/DeskPilot.Windows` | Shell、图标、托盘、快捷键、登录启动与窗口层级 |
| `src/DeskPilot.Desktop` | Avalonia 组合根、共享组件、设计系统与窗口生命周期 |
| `src/DeskPilot.Installer` | 每用户安装、升级回滚、快捷方式与卸载 |
| `tests/` | 领域、持久化、Windows、Headless UI 与运行时测试 |
| `scripts/` | 工程检查、构建发布与进程集成测试 |
| `docs/` | 产品需求、架构、数据模型、设计系统与技术 ADR |

详见 [架构](docs/ARCHITECTURE.md)、[数据模型](docs/DATA-MODEL.md)、[设计系统](docs/UI-DESIGN-SYSTEM.md)、[技术选型](docs/adr/ADR-0004-ui-framework.md)。

## 保存与布局

分类、规则、文件标签和视觉归属全局共享，工作空间只保存可见分类、视图、布局与外观。首次启动创建十个默认分类和版本化规则，只读取用户/公共桌面与明确添加的映射目录。默认分组视图支持折叠，标签视图共享数据。自由模式默认一个聚合文件窗，高级独立分类窗可选，隐藏独立窗不隐藏聚合分类。

手动归属优先于用户规则、内置规则和未分类兜底。支持稳定身份的 Windows 文件系统中，唯一外部重命名可刷新软件引用与标签；歧义或访问失败保留原记录，不修改原文件。便签和文件视图隐藏或销毁前持续保存到最新编辑，窗口位置最终刷新等待已开始的写入。规则变化清除计算归属，保留手动归属。

选择分类与“自定义顺序”，将文件图块拖到另一图块前保存排列。模块通知避免便签或日历变化重建文件区。显示器和 Explorer 事件触发恢复，原生事件维护层级。运行日志在 1MiB 轮换，保留三份历史。见 [全局文件 ADR](docs/adr/ADR-0009-global-file-workspace.md) 和 [共享呈现 ADR](docs/adr/ADR-0011-shared-presentation.md)。

## 产品边界

普通悬浮支持普通、置顶和普通置底；可选桌面嵌入通过 SetParent/WS_CHILD 附着 Explorer 宿主，宿主不可用、DPI 不兼容或拒绝附着时恢复普通悬浮并显示原因。HWND_BOTTOM 不等于嵌入。原生父子窗测试不能替代真实 Shell、虚拟桌面、多屏与焦点验证。见 [窗口层 ADR](docs/adr/ADR-0010-desktop-layers.md)。

提醒要求应用运行，受 Windows 通知策略影响。重复任务保留锚点 UTC 偏移，跨夏令时墙钟语义存在局限。物理多显示器与混合 DPI 需要硬件验证，算法测试不能替代。安装包未签名，自举卸载可能残留临时副本。实际 R2 证据及未验证项保存在 artifacts/R2，不以原型或生成图片代替运行截图。

## 许可证

DeskPilot 的原创源码和文档采用 [MIT 许可证](LICENSE)。`references/R2-UI/` 中的界面参考图与第三方组件各自适用其权利和许可条款。发布脚本根据还原的依赖生成第三方许可声明。
