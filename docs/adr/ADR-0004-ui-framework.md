# ADR-0004：Avalonia 作为唯一生产 UI

- 状态：Accepted
- 日期：2026-11-01

## 背景

整合工作台与多个独立浮动组件需要共用业务状态和视觉组件。公共业务层使用 C#/.NET 10，框架选择不应改变其依赖方向。

## 决策

使用 Avalonia 11.3.22，保留 UI 无关的 Core/Application。生产解决方案不依赖其他 UI 框架。暖色半透明样式、独立 Window、几何和透明度 API 可复用于两种模式，无需 JS/Rust 桥。

## 对比依据及边界

WinUI 3 与 Avalonia 的同功能评估原型均完成 Release 构建和主窗口运行观察，包含文件列表、待办、日历、便签、主题与独立待办窗口。原型属于一次性评估工具，不是生产构建依赖。

在 Windows 10.0.28000、SDK 10.0.201 的一次短时采样中，WinUI 约 435ms/107MiB，Avalonia 约 1471ms/155MiB。这不是严格冷启动或长期性能基准。原型未完成两框架全部 Windows 行为的对等硬件测试；物理混合 DPI 不能由算法模拟替代。

| 维度 | 评估 |
|---|---|
| 视觉 | WinUI 有原生 Acrylic；Avalonia 便于定制画刷、圆角和共享面板 |
| 独立窗口 | WinUI 的 AppWindow/XAML 像素与 DIP 边界增加协调；Avalonia Window API 更统一 |
| Windows 层级与 Explorer | 两者都需要平台适配，不能依靠框架自动提供桌面嵌入 |
| 部署 | Avalonia 与现有 .NET 服务直接集成；WinUI 需额外管理 WindowsAppSDK 资源和部署 |
| 维护 | 选 Avalonia 减少跨语言边界，接受更高渲染和内存成本 |

WinUI 3 可运行且采样资源较低，但独立窗口、非打包资源初始化及部署维护点更多，因此未选。WebView2 可使用 CSS，但增加多进程、焦点、合成和消息桥验证成本；Tauri 2 增加 Rust、WebView2 和 .NET sidecar/IPC 边界。后两项仅做文档分析，未构建，不报告实测性能。WPF 未作为默认方案引入。

## 后果

仅维护一个生产 UI 栈。平台相关行为留在 Windows 模块，持续关注渲染成本。透明和磨砂受系统合成能力影响；桌面层级使用公开 API 降级，见 [ADR-0006](ADR-0006-windows-integration.md)。
