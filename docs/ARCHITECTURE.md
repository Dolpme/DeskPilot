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

`WorkbenchState` 汇总全局任务、分类、视觉归属、规则及版本化 `WorkbenchDocument`。工作空间只保存主题覆盖、透明度、可见分类集合、文件视图和组件几何；文件归属、任务、便签与 Dock 内容共享。默认规则有稳定 ID 和独立版本，重启不覆盖用户对默认规则的修改、停用或删除。见 [数据模型](DATA-MODEL.md)。

ReferencedFiles 独立保存显式路径引用，分类删除不会丢失目录扫描范围之外的已引用文件。重复任务重新打开保留后继及关联，后续再次完成通过关联去重。

## 两种呈现模式

`WidgetFactory` 构造文件、任务、日历、便签与 Dock 共享组件。`WorkspacePresenter` 在切换前保存编辑和几何，再协调旧窗口关闭与新窗口创建。浮动窗口按组件标识管理。

呈现协调由异步门串行化，隐藏或销毁前等待内容保存屏障；便签与文件视图循环保存写入期间的新编辑。窗口位置保存使用独立异步门，最终刷新等待已开始的几何和显示器恢复写入。内容与几何分开保存，避免状态通知将旧几何覆盖到外部新设置。聚合文件区只检查全局分类状态与当前空间可见分类集合，高级独立分类窗的显示不影响聚合分类。

整合与自由模式复用同一 FileWidget、TaskWidget、CalendarWidget、NotesWidget 和 DockWidget；主要布局位于 `Views/*.axaml` 及 `Widgets/FileWidget.axaml`。`WorkspaceViewModel`、`FileWorkspaceViewModel` 提供展示状态和文件筛选/排序。控件适配输入，调用 Application，不执行 SQL。`Design/Tokens.axaml` 集中主题、字体、尺寸、圆角、阴影、图标与分组模板。透明顶层背景、内部几何裁切和 Windows 原生圆角区域共同处理外缘。

`ChangedDetailed` 按 Files、Tasks、Notes、Dock、Layout、Preferences 通知。文件区只响应文件数据/视图变化，普通组件几何与便签编辑不重建文件图块。FileWorkspaceService 的刷新状态在 finally 结束，界面通过 Dispatcher 更新。文件身份协调先于自动分类，保留手动优先级。

自由窗口通过ICollapsedSummarySource订阅现有组件的呈现摘要：复用真实筛选后的计数/日期/标题，不复制业务过滤或增加后台扫描。组件按已有模块事件刷新后发出SummaryChanged，窗口仅更新摘要文本，Closed退订；折叠只隐藏内容，不销毁编辑器。ShowWorkspace与SwitchMode不再自动弹控制窗，显式OpenDesktopManagerAsync由UiContext、更多菜单和Windows托盘组合。最小化状态不采集iconic坐标，恢复时重放上次正常几何再处理显示器约束。

位置保存为物理像素，尺寸保存为 DIP。Core 显示器布局算法将屏幕外组件约束到可见工作区。实际混合 DPI 行为仍需对应硬件验证。

## 持久化与恢复

默认数据目录为 `%LOCALAPPDATA%\DeskPilot`。关系表与 `app_settings` 中的 workbench JSON 在同一事务保存；连接禁用池以避免恢复期间句柄占用。

启动执行 `quick_check`，拒绝未来 schema。升级前保留快照。恢复先验证候选数据库与领域状态，生成独立快照，保留当前数据库及 WAL/SHM，再替换应用自己的数据。当前数据库损坏不触发静默重置。配置导入不替换任务与便签正文。

## Windows 与生命周期

`DesktopRuntime` 负责单实例、启动检查、托盘、提醒调度、设置和退出保存。单实例按数据目录隔离，支持请求唤出与干净退出。`TaskbarCreated` 触发托盘重建与层级重应用；业务状态不依赖 Explorer。

SystemPreferencesCoordinator 在 Desktop 组合 Windows 副作用与应用设置保存/恢复，串行协调并明确补偿失败。生产提醒通过 Application.DeliverRemindersAsync 串行请求通知，成功后确认原提醒时间，失败保留待提醒状态。`--isolated --data-dir <独立路径>` 禁止使用默认个人数据库并跳过全局热键/启动项注册；相应设置输入禁用。它用于隔离验证，仍可读取真实桌面元数据和请求测试通知，不是操作系统沙箱。

WindowsHost 监听 foreground、minimize-end 与 desktop-switch 事件，显示器变化与 Explorer 恢复也重应用层级；不再每500ms重设层级。500ms运行脉冲仍处理单实例请求，提醒每5秒、目录刷新每30秒。Infrastructure 的 RotatingFileLog 限制运行日志为1MiB加三份历史，单条最多32768字符。整合窗口与浮窗均由 DisplayLayout 约束到可见工作区。

新工作空间默认请求桌面附着并锁定组件，旧显式偏好保留。Application.SetWidgetPlacementAsync在单次保存中更新目标空间所有组件的层级和锁定，保留业务数据、几何与可见性。Desktop提供整体固定/调整入口，按实际WindowLayerResult统计成功数量；原生几何更新前解除附着，屏幕位置通过Windows适配器读取，附着事件不回写坐标。普通悬浮层仍可选择，使用公开 Win32 z-order。DesktopEmbeddedLayer 发现包含 SHELLDLL_DefView 的 Explorer 宿主，通过 SetParent 和 WS_CHILD 附着，校验 DPI 上下文与附着结果，失败恢复普通悬浮；不发送未公开 Progman 消息。Shell 宿主结构没有稳定兼容性承诺，原生父子窗口测试不等于真实 Explorer 验收。提醒交付受系统策略影响；应用退出期间不调度。见 [R2 窗口层 ADR](adr/ADR-0010-desktop-layers.md)，它扩展 [历史 Windows ADR](adr/ADR-0006-windows-integration.md)。

## 发布

发布脚本先生成自包含 win-x64 应用与第三方声明，再将载荷嵌入独立安装器。安装收据约束升级和卸载范围，卸载保留个人数据与未知文件。见 [构建说明](../README.zh-CN.md) 和 [部署 ADR](adr/ADR-0007-deployment.md)。

安装 Shell 注册通过 IInstallationIntegration 参与提交，快照自身修改字段并补偿快捷方式与注册值；安装收据最后发布，Shell 或收据失败均触发文件恢复，失败时保留原文件恢复证据。
