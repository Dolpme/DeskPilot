# DeskPilot 数据模型

## 持久化约定

- SQLite 为本地数据源，R2 使用 `PRAGMA user_version = 3`，`schema_migrations` 记录版本。
- 实体采用 GUID；时间使用 round-trip ISO-8601。业务时间使用 UTC/带偏移时间，重复任务另存原始偏移锚点。
- 保存绝对路径引用，Windows 路径身份不区分大小写；不保存被管理文件内容。
- `WorkbenchDocument.Version = 2` 与数据库 schema、`DefaultRulesVersion = 1` 分别管理。
- 工作台状态在同一事务提交，验证失败不发布内存更新。

## SQLite 表

| 表 | 内容 |
|---|---|
| tasks | 标题、备注、清单、优先级、截止/提醒/创建/完成时间、重复规则 JSON |
| desktop_zones | 分区标识、名称、排序、可见性、创建时间 |
| visual_memberships | 唯一原路径、分区外键、视觉坐标、来源、更新时间 |
| classification_rules | 名称、优先级、启用状态、目标分区、条件 JSON、is_builtin 来源标记 |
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
| ReferencedFiles | 独立于分类归属的显式文件引用，规范化绝对路径且唯一；旧文档缺省为空数组 |
| FileIdentities | 规范化路径与可选平台稳定身份；用于确认外部重命名，绝不执行原文件操作 |
| AutoClassify / DefaultRulesVersion | 全局自动分类开关、已应用的默认规则版本 |
| FileMigration | 迁移时间、旧分类到全局分类的映射、手动冲突选择记录 |
| 运行设置 | 登录启动、提醒、时钟、减少动画、全局快捷键 |

WorkspaceProfile 保存模式、主题覆盖、透明度、组件几何、可见分类 ID 集合、FileView 当前视图和整合窗口几何。它不拥有文件分类或视觉归属。旧 Profile.AutoClassify 字段仅为兼容历史序列化保留，生产使用 Document.AutoClassify。FileView 保存 grouped/tabs、所选分类、搜索、类型、标签和折叠分类；可选 UnassignedOnly 区分“全部”和“尚未归类”，旧JSON缺省false，不改变数据库schema或文件归属。WidgetState 保存物理像素位置、DIP 尺寸、显示器标识、透明度、显示/锁定/折叠状态、层级及可选高级分类窗或便签关联。

TaskView 保存任务视图名、清单 ID、搜索与标签；NoteView 保存通用便签的当前 ID 与显示隐藏项开关，均属于工作空间的可选视图状态，保存在现有 Profiles JSON 中。旧 JSON 缺省为空，恢复时使用收件箱与首张可见便签；无效清单/便签 ID 回退可用项。模式切换、空间切换和正常退出前由共享组件通过 Application 保存，固定单张便签不覆盖通用便签选择。不改变数据库 schema，不复制任务或便签正文。

## 文件与任务

NormalizedPath 统一路径身份；FileEntry 为只读元数据快照；VisualMembership 以原路径唯一，所有空间共用。分类顺序为手动归属 > 用户规则 > 内置默认规则 > 未分类；各规则族内按优先级和稳定名称求首个匹配，不会将同一文件分到多个分类。默认有文档、图像、压缩包、安装程序、视频音频、工程设计、代码资料、快捷方式、未分类、文件夹。

显式归类和自定义排列会登记 ReferencedFiles。删除分类前将其已有归属路径登记到该集合；默认清除归属后重新分类，关闭自动分类时显示“尚未归类”，也可明确指定另一分类并建立 Manual 归属。文件刷新读取桌面、用户映射目录、现有归属和独立引用的并集，不复制原文件。确认唯一身份重命名时同步更新独立引用。移除分区映射只清除归属，独立引用仍保留。

Windows 使用卷序号和 128 位文件 ID 生成可选 StableIdentity。只有旧路径确认不存在、来源和目标身份唯一且目标没有既有手动归属时才更新软件引用与标签。硬链接歧义、访问失败、无稳定 ID 的文件系统保留原映射。身份引用路径必须绝对且唯一，身份不得为空。

规则新增、修改、停用或删除会清除 ClassificationRule 计算缓存；Manual 映射保留。启用自动分类时目录刷新重新计算，显式重算会移除本次已评估但不匹配的旧归属。现有 schema 未记录具体来源规则，因此规则集变化采用整体计算缓存失效。

自定义文件顺序使用 ZoneOptions.Sort = custom，Manual 映射的 X 保存槽位索引、Y 为0。未排列项随后按名称稳定展示，不代表任意像素坐标拖放。

TaskItem 保存基本生命周期和重复定义，TaskDetails 保存扩展信息。完成重复任务生成下一任务并记录历史。重复锚点保留原始偏移，跨夏令时墙钟变化尚未建模为时区规则。

重新打开重复任务只修改当前发生项，保留已生成的后继及其备注、子任务和 NextTaskId。再次完成不重复生成后继；显式删除后继会解除该关联，后续完成可再生成。见 [ADR-0012](adr/ADR-0012-retention-and-system-preferences.md)。

生产提醒通过 DeliverRemindersAsync 串行请求通知，成功返回后才持久化 LastRemindedFor；请求异常则保留待提醒状态。写入确认前再次核对任务及原提醒时间，期间延后或编辑不会被旧通知确认。系统接受请求不代表用户看到通知；通知请求与数据库写入之间退出可能造成再次请求，采用至少一次请求语义。

## 迁移与恢复

schema 3 迁移前创建 `.pre-r2-<guid>.db`。事务中合并旧空间标准分类，自定义分类和映射目录独立保留；手动冲突按最新时间、相同时间按 GUID 选择并记录原候选，原数据库快照保留恢复能力；自动归属清除后依据全局规则重算。任务、便签、清单、历史不因迁移清空。迁移与 schema 版本提交为同一事务，失败可重试。

启动检查完整性并拒绝未来 schema。恢复验证候选并保留当前数据库和侧文件，不静默重置；失败时清理本次暂存，保留原候选和 live safeguard。完整备份含个人数据，未加密。配置导入只处理布局、分类、规则与启动入口，不替换任务和便签正文，清除计算归属但保留手动归属。见 [用户手册](USER-GUIDE.md)。

桌面组合层在完整恢复后应用文档中的快捷键和开机启动设置。系统应用失败时保留已恢复内容，分别尝试还原原系统设置与文档中的这两个字段，并报告补偿结果；其他恢复偏好保留。设置保存与恢复通过同一串行协调器执行。SQLite 与 Windows 注册表/热键无法跨资源原子提交，进程在两步之间退出仍属于恢复边界，启动会重新尝试应用持久化偏好。
