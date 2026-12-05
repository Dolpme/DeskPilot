# ADR-0010：桌面宿主附着与普通悬浮层分离

- 状态：Accepted with verification limits，R2
- 日期：2026-11-02
- 扩展：ADR-0006 的窗口层部分；其余 Windows 集成决策继续有效。

## 决策

FloatingWindowLayer 提供普通、置顶和普通置底；DesktopEmbeddedLayer 独立提供可选宿主附着。HWND_BOTTOM 只表示普通窗口顺序，不作为嵌入证据。

枚举现存 Progman/WorkerW 中包含 SHELLDLL_DefView 的宿主，检查 HWND 有效性与 DPI awareness context，相容时使用 SetParent 与 WS_CHILD，并验证实际父窗。保留原父窗和样式，屏幕坐标转换为宿主客户坐标；失败恢复原状态和普通悬浮，向用户显示原因。不向 Progman 发送未公开 0x052C 消息，不强制改变进程 DPI。

关闭/模式切换/最小化释放附着；恢复重新应用。Explorer 通知和原生事件使宿主失效后重新发现；若 Shell 销毁组件原生窗，协调器先保存内容再按同一组件标识重建容器。

实机发现跨进程子 HWND 被 Explorer 销毁时 Avalonia 可能不发出 Closed。收到 TaskbarCreated 后因此明确重建所有选择嵌入层的容器，不依赖 Closed 或失效 HWND 的重新附着。重建前排空待保存内容，保留组件标识与持久布局，普通浮窗保持原实例。协调器串行化重建与常规布局更新，避免窗口残留。恢复日志区分事件收到与重建完成。

## 依据与证据边界

DesktopLayerTests 使用实际 Win32 父子窗口验证附着、解除、坐标保持和无宿主降级；WindowVisualTests 验证原生圆角区域与最大化复位。它们不证明壁纸、原生图标鼠标输入、真实 Explorer 重启、Windows 虚拟桌面、物理多屏或全部系统版本兼容。

Shell 宿主类名结构不是 Microsoft 的稳定桌面嵌入合同。真实系统矩阵必须分别记录；没有对应原始记录的项为 NOT RUN，不能用单元测试代替。默认仍为普通悬浮，嵌入为显式选择。

API 参考：

- https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setparent
- https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getwindowdpiawarenesscontext
- https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos

## 2026-11-05 默认体验修订

用户明确要求自由桌面作为桌面的一部分。新建工作空间的组件默认请求 DesktopEmbedded 并锁定位置；旧数据库中显式普通/置顶偏好保持，不进行静默覆盖。控制面板提供整体“固定到桌面”和“调整布局”：前者真实附着并锁定，后者暂时普通悬浮并解锁，几何、显示状态与内容不变，均一次持久化。

此修订替代上文“默认仍为普通悬浮”的默认值，保留其历史与技术限制。整体固定不是把普通置底改名；运行状态统计只计实际父窗附着成功的组件，失败显示原因，日志记录requested与embedded。锁定不等于附着，二者分别记录。

更新已附着组件几何前先解除附着，使用屏幕坐标更新后再附着；读取位置通过Windows适配器GetWindowRect，避免把客户坐标写进持久布局。附着中的位置事件不触发几何回写。保留DPI上下文一致性检查，Microsoft文档指出跨进程SetParent可能强制重设子进程DPI，因此不以去掉保护提高表面成功率。

默认值、配置和模拟宿主回归不替代真实Shell验收。桌面图标、显示桌面、普通窗口覆盖、虚拟桌面/Explorer/混合DPI需分别记录实际结果。

## 取舍

保留可验证降级，接受某些 Shell/DPI 环境无法附着。避免未公开消息和把普通置底包装成嵌入。可用性与输入行为以实际 Windows 证据决定，API 调用成功本身不足以验收。
