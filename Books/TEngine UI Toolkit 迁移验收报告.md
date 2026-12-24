# TEngine UI Toolkit 迁移验收报告

2026-12-24 · Unity 2022.3.62f2c1 · Windows x64 · [设计文档与验收项](TEngine%20UI%20Toolkit%20迁移设计文档.md)

**当前结论**　原工程已刷新编译。编辑器测试、YooAsset 实际打包、Windows IL2CPP 客户端与本地替换热更包均通过。未连接 Android 设备，尚未验证移动真机、远端下载或线上更新。测试没有改动原工程的构建后端、HybridCLR 安装状态或发布地址。

## 开发入口

- 在 `Project Settings → TEngine → UISettings` 配置资源和脚本根目录、命名空间、生成文件后缀、字段风格、自定义前缀、事件及方向。默认手动生成，固定竖屏 750 × 1334。自动适配与自动生成可分别开启。
- 在 `Assets/AssetRaw/UI` 下的 Project 右键菜单进入 `TEngine → UI Toolkit`，创建窗口或 Widget。选中 UXML 后可打开绑定配置、生成和检查。脚本在 `Assets/GameScripts/HotFix/GameLogic/UI`，编辑器配置在 `Assets/Editor/UIBindings`。业务逻辑写在普通分部类，生成器只在缺失时补回调，自动部分在 `.Generated.cs`。
- `m_item` 默认是隐藏模板。战斗窗口的角色和怪物信息条明确选择静态 Widget，打开即显示。需要数据时使用 `UIWidget<T>.SetData`。实例由所属窗口管理。
- `Tools → UI Toolkit` 可检查全部 UI、检测无效绑定、确认清理和重新生成。检测只读。清理仅删除失效的编辑器配置或其中的记录。若删除了手动选择的 Widget 脚本，需要重新绑定。
- 内置主题为 `Assets/Resources/UI/TEngineTheme.tss`。UI Builder 预览时选择该主题。基础字形和中文回退使用 Noto Sans SC 派生字体，[许可随资源提供](../UnityProject/Assets/Resources/UI/Fonts/OFL.txt)。Launcher 和 LogUI 使用 Resources，业务模板由已有资源模块加载。

## 验收记录

| 设计项 | 实测内容与结果 |
|---|---|
| G01–G04 | 创建窗口、选中已有 UXML 生成、自定义字段和后缀、前缀覆盖、事件开关、异步回调、字段类型冲突均已检查。默认手动保存不写脚本，自动模式修改绑定更新脚本，只改样式保持文件时间。首次生成、追加、保留手写方法和旧回调提示通过。 |
| G05–G08 | 同域重名阻止生成并给出路径和行号。跨组件同名查询、两个不同父节点复用一个类、结构冲突、模板首次提取与再次生成、独立文件保护、GUID 移动、孤立节点和已删资源清理通过。 |
| G09 | 在隔离副本中依次注入绑定过期、重名、缺模板、缺业务脚本、缺生成脚本、地址冲突。实际 YooAsset 构建入口均返回失败，恢复后检查和打包成功。 |
| W01–W04 | 通过主场景真实启动，检查单一 UIDocument、五层和自定义层、重开置顶、全屏遮挡恢复、重建元素树、窗口参数与查询、静态子项初始化、隐藏模板、默认与指定挂载点、强类型数据和刷新次数。 |
| W05–W08 | 测试 10 → 6 → 8 → 0、分帧扩容、连续调整、原生 ListView、父子显隐和逐帧调度。10 秒隐藏到期、零或负值立即关闭、重复打开只触发一次、销毁顺序、事件与布局注销、加载中提前销毁通过。 |
| W09–W10 | 可控加载器模拟缺失资源、缺节点和请求乱序。验证等待返回空值、失败后重新打开、关闭后迟到的窗口与图片结果、背景图替换和引用计数归零。独立客户端同时使用真实 YooAsset 加载。 |
| R01–R03 | 8 份 UXML 均可实例化。用该 Unity 版本的 UI Builder 文档接口加载战斗界面、应用共用主题、另存并重导入，两个子模板引用均保留。检查字体依赖、中文显示、双语言往返、固定和自动方向、模拟安全区、嵌套边距、布局回调。在 Windows 验证，未覆盖实体刘海屏。 |
| R04–R06 | Launcher 进度、提示和回调、登录界面、TestUI、LogUI 多条堆栈、调试输入阻挡均已检查。主场景和 3 个 Prefab 无丢失脚本。清理旧包、宏、适配器、预制体和源码生成器中的旧引用。5 份热更 UXML 与对应 USS 入包，内置面板及绑定资产未出现在热更资源清单。 |
| R07 | Windows IL2CPP 冷启动加载 HybridCLR，7 份 AOT 补充元数据返回 OK。泛型 Widget、反复打开与关闭、登录与战斗界面通过。保留同一 EXE 和 GameAssembly.dll，替换包含新 GameLogic.dll 和登录 UXML 的本地资源包，新代码断言按钮内容为 Login v2。未验证移动真机和远端下载。 |

客户端画面可查看[战斗界面](UIToolkit-Verification/battle-player.png)、[登录界面](UIToolkit-Verification/login-player.png)和[第二版测试包](UIToolkit-Verification/login-v2.png)。第二版仅用于验证热更新，项目中保留中文按钮。[测试结果摘录](UIToolkit-Verification/results.txt)保留分组断言、构建和客户端输出。

## 复跑

从仓库根目录执行以下 PowerShell 命令。脚本会把 Assets、Packages 和 ProjectSettings 复制到独立的新目录，保留日志和构建产物。故障注入、临时资源、退出客户端的测试探针仅用于副本。UI Builder 往返测试调用 2022.3 的编辑器内部接口，升级编辑器后需复核测试工具。

~~~powershell
./Tools/UIToolkitTests/Run.ps1 -Editor 'D:/software/Unity/2022.3.62f2/Editor/Unity.exe'
~~~

加上 `-Player` 会在副本中准备 HybridCLR、编译 Windows IL2CPP、打包并启动带断言的客户端。需要本地 Windows IL2CPP 与 C++ 构建工具及可获取的 HybridCLR 源。第二版资源包替换是额外的集成检查，不包含在默认运行中。

## 已知边界

- 测试采用原项目的 Windows 编辑器目标。没有 Android 设备，未做移动端签名包安装、设备旋转与远端断点续传测试。
- 打包时 YooAsset 的四个虚拟加载操作和本地化模块中仍有未使用字段警告 CS0414。编辑器最终刷新无编译错误。负向用例的预期失败不计作通过后的运行错误。
- 登录表单和摇杆沿用示例界面的职责。此次没有增加账号服务、战斗操作、动画或额外输入拦截功能。
