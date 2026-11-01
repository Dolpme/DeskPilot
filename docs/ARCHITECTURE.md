# DeskPilot 架构

## 分层与依赖

生产采用 C#/.NET 10、Avalonia 外壳与本地 SQLite。Core 和 Application 不依赖 UI、SQLite 或 Win32。

| 项目 | 依赖与职责 |
|---|---|
| Core | 无项目依赖；领域实体、路径身份、分类、重复与显示器几何 |
| Application | 仅依赖 Core；业务用例、状态验证、仓储接口与调度 |
| Infrastructure | Application/Core；SQLite、序列化、迁移与恢复 |
| Windows | Application/Core；系统和 Shell 适配器 |
| Desktop | 组合以上模块；Avalonia 控件、窗口与生命周期 |
| Installer | 独立安装程序，嵌入发布载荷并管理每用户安装 |

UI 通过应用服务执行操作，不直接执行 SQL。SQLite 类型留在 Infrastructure，系统调用集中于 Windows。四个测试项目分别覆盖领域、持久化、平台与 UI。

## 共享业务状态

`WorkbenchService` 是两种模式共用的状态与用例入口。`SemaphoreSlim` 串行化更新与恢复；状态通过领域验证、SQLite 事务提交后才发布 `Changed`。文件服务只读取元数据和更新视觉映射，没有移动、复制、重命名或删除原文件的接口。

`WorkbenchState` 汇总任务、分区、映射、规则及版本化 `WorkbenchDocument`。工作空间保存主题、透明度、分区集合和组件几何；任务、便签与 Dock 内容共享。见 [数据模型](DATA-MODEL.md)。

## 两种呈现模式

`WidgetFactory` 构造文件、任务、日历、便签与 Dock 共享组件。`WorkspacePresenter` 在切换前保存编辑和几何，再协调旧窗口关闭与新窗口创建。浮动窗口按组件标识管理。

呈现协调由异步门串行化，隐藏或销毁前等待内容保存屏障；便签写入循环保存期间的新编辑。内容与几何分开保存，避免状态通知将旧几何覆盖到外部新设置。统一文件视图同时检查分区和关联组件可见性。

位置保存为物理像素，尺寸保存为 DIP。Core 显示器布局算法将屏幕外组件约束到可见工作区。实际混合 DPI 行为仍需对应硬件验证。

## 持久化与恢复

默认数据目录为 `%LOCALAPPDATA%\DeskPilot`。关系表与 `app_settings` 中的 workbench JSON 在同一事务保存；连接禁用池以避免恢复期间句柄占用。

启动执行 `quick_check`，拒绝未来 schema。升级前保留快照。恢复先验证候选数据库与领域状态，生成独立快照，保留当前数据库及 WAL/SHM，再替换应用自己的数据。当前数据库损坏不触发静默重置。配置导入不替换任务与便签正文。

## Windows 与生命周期

`DesktopRuntime` 负责单实例、启动检查、托盘、提醒调度、设置和退出保存。单实例按数据目录隔离，支持请求唤出与干净退出。`TaskbarCreated` 触发托盘重建与层级重应用；业务状态不依赖 Explorer。

WindowsHost 监听 foreground、minimize-end 与 desktop-switch 事件，显示器变化与 Explorer 恢复也重应用层级；不再每500ms重设层级。500ms运行脉冲仍处理单实例请求，提醒每5秒、目录刷新每30秒。Infrastructure 的 RotatingFileLog 限制运行日志为1MiB加三份历史，单条最多32768字符。整合窗口与浮窗均由 DisplayLayout 约束到可见工作区。

底层窗口使用公开 Win32 z-order，不嵌入壁纸与图标之间。提醒交付受系统策略影响；应用退出期间不调度。见 [Windows ADR](adr/ADR-0006-windows-integration.md)。

## 发布

发布脚本先生成自包含 win-x64 应用与第三方声明，再将载荷嵌入独立安装器。安装收据约束升级和卸载范围，卸载保留个人数据与未知文件。见 [构建说明](../README.zh-CN.md) 和 [部署 ADR](adr/ADR-0007-deployment.md)。
