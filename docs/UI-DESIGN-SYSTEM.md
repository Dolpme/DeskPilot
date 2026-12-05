# DeskPilot UI 设计系统

## R2-UI 正式依据

依据 `docs/DeskPilot-R2-UI-Development-Spec.md`、参考指南和四张正式参考图。参考目录中 `floating-desktop.jpg` 实为深色整合图，`unified-dark.jpg` 实为自由桌面图；按图像内容对照，保留原始文件。本轮正式规格替代旧钢琴键侧栏、日历置顶、紧缩Dock布局。

## 统一资源

`Design/Tokens.axaml` 管理颜色、字体、字号、圆角、阴影、间距、图标和动效。`Design/Theme.axaml` 管理共享控件样式。主要结构使用 `Views/*.axaml`、`Widgets/FileWidget.axaml`、`Controls/*.axaml`。两种模式共用业务组件与服务。ViewModel负责展示状态，Application负责业务，Windows负责原生窗口。

| Token | Dark | Light |
|---|---|---|
| CanvasBrush | #ED301D18 | #F5F7EFE6 |
| PanelBrush | #B8462D24 | #D9FFF9F1 |
| GroupBrush | #99533A30 | #B3FFFAF3 |
| RaisedBrush | #B85F4033 | #E6EFDFCF |
| StrokeBrush | #32E4BFA2 | #264C301C |
| TextBrush | #FFF3E6 | #34271F |
| MutedBrush | #D6BFAE | #756252 |
| AccentBrush | #F5AE76 | #A45B30 |
| AccentTextBrush | #392316 | #FFFAF2 |
| InputBrush | #6639231D | #66F4E8DA |
| DialogBrush | #35241F | #F8F0E7 |
| HeaderBrush | #38EEB083 | #24A45B30 |

8位颜色采用#AARRGGBB和DynamicResource。深色暖咖啡/琥珀，浅色象牙白/暖米色/棕橙。嵌套选中文本跟随AccentTextBrush。系统字体Segoe UI Variable Text / Microsoft YaHei UI；正文14、辅助12、标题17/SemiBold；文件名称13，两行省略。

## 窗口和整合布局

整合圆角22、浮窗16；按钮热区至少32 DIP。整合窗口优先AcrylicBlur，Transparent兼容降级；Avalonia绘制和RectangleGeometry裁切，不用二值Win32 region。浮窗同样优先AcrylicBlur以避免桌面文字透出，Transparent为兼容降级；圆角由透明窗口背景与几何裁切共同控制。原生磨砂、嵌入与鼠标事件按系统能力实测。设置使用不透明DialogBrush。

顶部品牌、时间日期、工作空间与窗口操作。左侧任务→便签→日历纵列，右侧聚合文件区，底部横向Dock。深浅共用架构。内容最大1600 DIP；辅助列30%，限制320–440 DIP。任务/便签/日历最小230/190/380 DIP。正文可用高度达到520 DIP时，日历固定在辅助列底部，上方任务与便签独立滚动；更短窗口回退整列滚动，六周日历保持完整内容，不缩小日期字体和32 DIP日期热区。隐藏卡片回收高度而不重建编辑器。标题窄窗两行，Dock全内容宽且内部横向滚动。

## 文件工作区

默认分组视图，同时支持标签视图。顶部全部可见分类含空分类均可选择、接收拖入；单行StackPanel独立横向滚动，左右浏览按钮占独立列，隐藏会遮挡标签的横向滚动条。分类名称与计数使用自然宽度并留10 DIP间隔。分组按可用宽1–3列，组内真实Shell图标、名称和元数据纵向排列，文件卡片最大160 DIP，宽组按空间增加列数；空组仅显示分类标题和数量，保留整卡拖入热区；不重复显示空内容占位。空组仍保存展开意图，收到文件后恢复正文并遵循原有折叠状态。搜索、类型、标签、排序、映射目录共用数据。工具渐进展开，缩放不覆盖选择。快捷方式仅展示隐藏.lnk/.url后缀，原路径不变。缩放只排列现有卡片，保留图标与焦点。

## 自由桌面

默认一个聚合文件窗口及独立任务、日历、便签、Dock。按紧凑/标准/扩展尺寸调整，不缩小字体。标题46 DIP，四个常驻矢量按钮：锁定、折叠、更多、隐藏。整个标题非交互区域可拖动，移动6 DIP后启动；按钮和输入控件排除，锁定禁拖。隐藏、切换、退出等待保存。折叠保留编辑器和真实摘要。

DesktopEmbedded与普通悬浮严格区分，置底不等于嵌入。Explorer宿主不支持时报告降级原因。多显示器和混合DPI必须记录实际覆盖范围。

## 设置中心

左六项图标导航、中当前设置与规则列表、右真实分类计数预览和视图/层级选择。宽度不足1080 DIP时右栏移下方。底部取消/应用/保存保持可达。规则独立草稿，取消不写入；应用/保存通过Application事务提交。恢复内置规则保留自定义规则与手动归属。

## 验证

自动化证明布局边界、共享数据、持久化与模式生命周期；真实截图证明相应画面。Headless不能替代Explorer、多显示器、混合DPI实机验证。截图保留真实空状态，不填充假文件或假任务。具体覆盖及未验证项见artifacts/R2-UI。
