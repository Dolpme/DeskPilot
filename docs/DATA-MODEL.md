# DeskPilot 数据模型

## 持久化约定

- SQLite 为本地数据源，`PRAGMA user_version = 2`，`schema_migrations` 记录版本。
- 实体采用 GUID；时间使用 round-trip ISO-8601。业务时间使用 UTC/带偏移时间，重复任务另存原始偏移锚点。
- 保存绝对路径引用，Windows 路径身份不区分大小写；不保存被管理文件内容。
- `WorkbenchDocument.Version = 1` 与数据库 schema 版本分别管理。
- 工作台状态在同一事务提交，验证失败不发布内存更新。

## SQLite 表

| 表 | 内容 |
|---|---|
| tasks | 标题、备注、清单、优先级、截止/提醒/创建/完成时间、重复规则 JSON |
| desktop_zones | 分区标识、名称、排序、可见性、创建时间 |
| visual_memberships | 唯一原路径、分区外键、视觉坐标、来源、更新时间 |
| classification_rules | 名称、优先级、启用状态、目标分区、条件 JSON |
| workspace_layouts | 通用布局仓储：名称、模式、更新时间、布局 JSON |
| app_settings | 键值 JSON；生产工作台文档使用 workbench 键 |
| schema_migrations | schema 版本与应用时间 |

生产工作空间以文档中的 Profiles 为准；workspace_layouts 保留独立布局仓储兼容性。

## WorkbenchDocument

| 字段 | 内容 |
|---|---|
| ActiveProfileId / Profiles | 当前空间及命名空间配置 |
| Lists | 自定义任务清单 |
| TaskDetails | 标签、子任务、重复系列/下一任务、提醒去重时间、重复锚点 |
| History | 完成/重新打开事件快照 |
| Notes | 便签正文、颜色、更新时间、隐藏状态 |
| Launchers | 名称、本地路径或 HTTP(S) URL、可选图标路径及数组顺序 |
| ZoneOptions | 文件夹映射、分区标签、列数和排序 |
| FileLabels | 原路径的标签 |
| 运行设置 | 登录启动、提醒、时钟、减少动画、全局快捷键 |

WorkspaceProfile 保存模式、主题、透明度、组件、分区、自动分类开关和整合窗口几何。WidgetState 保存物理像素位置、DIP 尺寸、显示器标识、透明度、显示/锁定/折叠状态、层级及关联分区或便签。

## 文件与任务

NormalizedPath 统一路径身份；FileEntry 为只读元数据快照；VisualMembership 仅描述视觉归属。分类条件包括扩展名、名称包含、名称通配符和类型，单规则内为 AND，按优先级及稳定名称排序，手动归属优先。

规则新增、修改、停用或删除会清除 ClassificationRule 计算缓存；Manual 映射保留。启用自动分类时目录刷新重新计算，显式重算会移除本次已评估但不匹配的旧归属。现有 schema 未记录具体来源规则，因此规则集变化采用整体计算缓存失效。

自定义文件顺序使用 ZoneOptions.Sort = custom，Manual 映射的 X 保存槽位索引、Y 为0。未排列项随后按名称稳定展示，不代表任意像素坐标拖放。

TaskItem 保存基本生命周期和重复定义，TaskDetails 保存扩展信息。完成重复任务生成下一任务并记录历史。重复锚点保留原始偏移，跨夏令时墙钟变化尚未建模为时区规则。

## 迁移与恢复

启动检查完整性并拒绝未来 schema，升级前生成快照。恢复验证候选并保留当前数据库和侧文件，不静默重置。完整备份包含个人数据，未加密。配置导出只包含布局、分区、规则与启动入口，导入不替换任务和便签正文。见 [用户手册](USER-GUIDE.md)。
