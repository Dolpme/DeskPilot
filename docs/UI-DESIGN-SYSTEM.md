# DeskPilot UI 设计系统

## 方向与实现

暖色玻璃面板、柔和边界、圆角与清晰层级，提供深浅主题和系统主题选择。实际样式位于 `src/DeskPilot.Desktop/Design/Theme.axaml`，辅助布局与动效位于 Ui.cs、Motion.cs 和共享 Widgets。

## 语义颜色

8 位颜色为 #AARRGGBB，使用 DynamicResource。

| Token | Dark | Light |
|---|---|---|
| CanvasBrush | #F02B211F | #F2F3ECE4 |
| PanelBrush | #99392D29 | #BFFAF5EF |
| RaisedBrush | #B34C3A33 | #E5E6D9CA |
| StrokeBrush | #336F5B51 | #44776758 |
| TextBrush | #F6EEE8 | #352A25 |
| MutedBrush | #C8B6AB | #6C594C |
| AccentBrush | #E5A07B | #945332 |
| AccentTextBrush | #2B211F | #FFF7EF |
| InputBrush | #77302723 | #CCF9F4EC |

透明/磨砂由窗口与平台能力共同决定，不能保证所有系统合成设置下的磨砂一致。

## 字体与形状

- Segoe UI Variable Text、Microsoft YaHei UI，依赖系统字体，不捆绑字体。
- 默认字号 13、辅助 11、标题 17/SemiBold。
- 面板圆角 18、内边距 16；行圆角 10、内边距 10×8。
- 控件圆角 9，按钮最小高度 32，主要布局间距 12–22。
- 主动作使用 Accent，次要操作使用 Raised 或透明背景。
- 文件与启动入口图标来自 Windows Shell 或用户配置；参考截图不是运行资源。

## 布局与交互

整合模式以文件区为主，任务、日历和便签为辅助，Dock 位于底部。窄窗口使用两行头部与纵向滚动。自由模式复用同一组件，保存各自几何和显示状态。

浮动组件通过标题移动、右下角手柄调整尺寸；支持折叠、隐藏、锁定、透明度、层级和显示器设置。屏幕移除后约束窗口到可见工作区；位置为物理像素，尺寸为 DIP。

文件拖拽只改变归属，分类先预览再应用；任务可重新打开；便签自动保存，切换与退出前刷新编辑；Dock 拖拽排序，用户显式启动目标。焦点保持可见，长内容使用滚动和工具提示。160ms 入场动画尊重减少动画设置。

自动化覆盖共享组件和模式生命周期，实际多显示器、混合 DPI、跨进程拖拽与磨砂需在对应 Windows 环境验证。
