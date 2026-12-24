# TEngine UI Toolkit 迁移设计文档

**方案 C · 直接替换 UGUI**　|　基线 Unity 2022.3.62f2c1　|　设计整理于 2026-12-24

本文记录本轮讨论的最终决定，供后续开发、代码审查和验收使用。**当前项目仍运行 UGUI，本次只编写设计文档。** 文中“现状”来自仓库源码，“目标”描述迁移后应有的行为。代码片段用于说明调用方式，未实现的签名、文件名示例和测试用例均不代表已交付功能。

> **核心约定**
>
> 业务继续用 `GameModule.UI` 管理窗口，窗口和组件继续用纯 C# 对象管理生命周期。界面在 UI Builder 中编辑，UXML 描述结构，USS 描述样式，控件操作优先使用 UI Toolkit 原生 API。迁移完成后移除 UGUI、TextMeshPro 和相关扩展，不维护双显示实现。

## 默认行为速查

| 开发动作 | 默认结果 |
|---|---|
| 保存 UXML | 手动生成代码，可切换自动模式。生成器可更新绑定文件，只向业务文件补缺失的事件方法。 |
| 创建 Widget | 静态子组件先于父组件完成初始化。模板占位自动隐藏。强类型实例第一次收到 `SetData` 才自动刷新。 |
| 隐藏窗口 | 默认保留 10 秒，在此期间重开复用。主动关闭立即销毁，先子后父。 |
| 选择屏幕方向 | 开发者在项目设置中固定选择，可选横竖屏自动切换。 |
| 组织资源 | 主题和基础字体放在 `Resources/UI/`。启动与日志界面使用内置资源。业务界面、局部样式和动态图片走 YooAsset。 |
| 打包 | 自动只读检查。遇到错误阻止构建，开发者修复后重新检查。 |

## 阅读导航

| 我想了解 | 跳转 |
|---|---|
| 迁移哪些内容，哪些保持不变 | [1 迁移范围](#scope) · [2 运行架构](#architecture) |
| 设计一个窗口，如何放置文件、生成脚本 | [3 目录与资源地址](#paths) · [4 代码生成](#generation) |
| 如何复用同一个 Widget，如何从内嵌节点提取模板 | [5 组件边界与模板](#templates) · [6 数据与实例管理](#widgets) |
| 何时初始化、刷新、更新和销毁 | [7 生命周期](#lifecycle) · [8 窗口管理](#windows) |
| 公共样式、字体、多语言、适配和资源释放 | [9 主题与多语言](#theme) · [10 屏幕与布局](#layout) · [11 资源与失败处理](#resources) |
| 怎样检查、清理、打包和移除旧依赖 | [12 编辑器检查](#validation) · [13 实施与依赖清理](#migration) |
| 怎样验收，哪些想法已取消 | [14 验收清单](#acceptance) · [15 范围边界与待验证项](#boundaries) |

<a id="scope"></a>

## 1. 迁移范围

### 1.1 决策与兼容边界

| 类别 | 处理方式 |
|---|---|
| 原有框架 | 保留 `GameModule.UI`、`UIModule`、`UIBase`、`UIWindow`、`UIWidget`、`WindowAttribute`、`UILayer`、窗口栈、生命周期和 `GameEvent`。保留 YooAsset、HybridCLR、UniTask 及现有程序集划分。 |
| 显示实现 | 一个常驻 `UIDocument`，窗口和组件分别持有 `VisualElement Root`。移除窗口对 `Canvas`、`RectTransform`、`GraphicRaycaster` 和相机层的依赖。 |
| 控件层 | 采用 `Root.Q<T>()`、`VisualElement`、`style`、原生控件事件与原生 `ListView`。不模拟 `GameObject` 或 `Component` 接口。 |
| 编辑器 | 延续自定义前缀和脚本生成习惯，改用 UXML、分部类、Widget 模板、独立绑定配置和构建前检查。 |
| 保留边界 | 尽量保持窗口调用与原方法名。旧签名里直接使用 `Transform`、`GameObject`、`RectTransform`、UGUI 控件的部分改用对应 Toolkit 类型。旧 Prefab 需要重建和核对布局。 |
| 版本与依赖 | 使用当前 Unity 2022.3 项目，不以升级 Unity 为前提。只保留 Toolkit 一套运行时显示路径，不引入 `UIBackend`、双后端接口或兼容控件库。 |

### 1.2 现有界面与迁移去向

| 当前入口 / 资源 | 目标与验收重点 |
|---|---|
| [GameApp.cs](../UnityProject/Assets/GameScripts/HotFix/GameLogic/GameApp.cs) 与 [BattleMainUI.cs](../UnityProject/Assets/GameScripts/HotFix/GameLogic/UI/BattleMainUI/BattleMainUI.cs) | 首个验证窗口。保留 `GameModule.UI.ShowUIAsync<BattleMainUI>()`。重建血条、状态条、角色区、怪物区和触控区。验证两个区域重复出现的 `m_sliderHp`、`m_tmpHpValue` 不串绑。 |
| [LoginUI.cs](../UnityProject/Assets/GameScripts/HotFix/GameLogic/UI/LoginUI/LoginUI.cs) 与 LoginUI.prefab | 保留窗口类型，重建账号、密码输入与按钮，验证手写逻辑和自动事件分离。 |
| [TestUI.prefab](../UnityProject/Assets/AssetRaw/UI/TestUI.prefab) | 作为测试资源核对用途。仍需使用时迁至 UXML，清除旧 UI 引用，不凭空增加业务窗口。 |
| [LogUI.cs](../UnityProject/Assets/GameScripts/HotFix/GameLogic/Module/UIModule/ErrorLogger/LogUI.cs) | 保留异常捕获、堆栈、关闭交互及 Debugger 开关，仍走 `Resources`，使用默认最高层 `System`。 |
| [LauncherMgr.cs](../UnityProject/Assets/Launcher/Scripts/LauncherMgr.cs) 与 LoadUpdateUI、LoadTipsUI | 保留独立启动流程、`Resources` 加载及手写绑定。迁移更新进度、提示文字、确认、更新与取消操作。 |
| [UIRoot.prefab](../UnityProject/Assets/TEngine/Settings/Prefab/UIRoot.prefab) 与 [main.unity](../UnityProject/Assets/Scenes/main.unity) | 保留启动场景入口，替换 UI 根节点的显示组件，验证跨场景持有、启动交接和释放。 |

当前 [UI 模块说明](3-5-UI模块.md) 可用于查阅旧 API。本文明确改动的行为按本设计执行，旧说明中的 UGUI 示例不再作为目标控件接口。

<a id="architecture"></a>

## 2. 运行架构

### 2.1 启动、热更新与共享宿主

```text
main 场景
└── 常驻 UIRoot
    └── UIDocument + PanelSettings + TEngineTheme
        └── Root
            ├── BottomLayer    0
            ├── UILayer        1
            ├── TopLayer       2
            ├── TipsLayer      3
            └── SystemLayer    4

启动及资源更新    LauncherMgr → 手写绑定的 LoadUpdateUI / LoadTipsUI
业务运行          GameModule.UI → UIModule → UIWindow → UIWidget → 子 Widget
异常显示          ErrorLogger → LogUI → SystemLayer
```

- **主工程与 AOT** 持有 `UIDocument` 宿主、`PanelSettings`、内置主题和字体、Launcher、必要的底层工具。Launcher 在资源模块和热更新代码准备完成前就能展示进度和错误提示，不引用 `GameLogic`。
- **热更新域** 沿用 `GameLogic` 中的 `UIModule`、`UIBase`、`UIWindow`、`UIWidget`、业务脚本和生成代码。保留 [HybridCLR 现有配置](../UnityProject/ProjectSettings/HybridCLRSettings.asset)，不增加程序集，不改热更新流程。
- **共用宿主** 启动阶段先创建或取得唯一宿主，进入业务后继续使用同一文档和公共资源。两套管理入口只负责自己的界面，任一窗口关闭不能销毁共享宿主。原先查找 `UIRoot/UICanvas`、通过子 Canvas 获取根和摄像机的逻辑须一起替换。
- **职责分离** `UIBase` 持有 `Root`、`Parent`、子组件、事件、注入和生命周期。`UIWindow` 负责窗口属性、参数、层级、显隐和释放。`UIWidget` 负责局部显示与子组件，保留 `OwnerWindow` 归属关系。二者均持有元素，不继承 `VisualElement`，不要求每个窗口或组件挂 MonoBehaviour。
- **Launcher** 保留 `LauncherMgr.ShowUI<LoadUpdateUI>(...)`、`CloseUI`、`GetActiveUI` 等调用及启动侧自己的基类。普通业务窗口的自动生成、泛型数据和热更新依赖不强加给 Launcher。
- **LogUI** 继续由 [ErrorLogger](../UnityProject/Assets/GameScripts/HotFix/GameLogic/Module/UIModule/ErrorLogger/ErrorLogger.cs) 按现有异常策略触发，使用 `[Window(UILayer.System, fromResources: true)]`。无需等待 YooAsset 加载窗口资源。沿用调试配置与异常文本栈，不扩展日志系统。

### 2.2 开发者使用的控件接口

| 原先的用法 | 迁移后的用法 |
|---|---|
| `gameObject`、`transform`、`rectTransform` | `Root`、元素层级、`style`、布局完成后的 `layout` / `resolvedStyle` |
| `FindChild`、`FindChildComponent<T>`、组件索引绑定 | 在所属作用域内用 `Q<T>()` 等原生查询生成强类型字段。不新增 `FindElement<T>()`。 |
| `Text`、`TMP_Text`、`InputField`、`TMP_InputField` | `Label`、`TextField` 和 TextCore 字体 |
| `Button.onClick`、各类 `onValueChanged` | `Button.clicked`、`RegisterValueChangedCallback` 或原生事件注册，销毁时对称解绑 |
| `Image`、`RawImage` | Toolkit `Image` 或元素背景，按用途选择 |
| `ScrollRect`、网格、水平或垂直布局 | `ScrollView`、USS Flexbox。虚拟列表直接使用 `ListView`。 |
| `CanvasGroup`、`SetActive` | 普通元素分别控制显示、透明度、启用状态与拾取。Widget 通过 `Visible` 维护框架状态。 |

<a id="paths"></a>

## 3. 目录与资源地址

### 3.1 单个窗口的文件组织

以下用 `BagUI` 和 `BagItem` 说明约定，示例目录均相对 `UnityProject/Assets/`。资源根、脚本根、默认命名空间及生成文件后缀可配置，脚本子目录与资源子目录一一对应。

```text
AssetRaw/UI/BagUI/
├── BagUI.uxml
├── BagUI_Style.uss
└── Widget/
    ├── BagItem.uxml
    ├── BagItem_Style.uss
    ├── BagTab.uxml
    └── BagTab_Style.uss

GameScripts/HotFix/GameLogic/UI/BagUI/
├── BagUI.cs
├── BagUI.Generated.cs
└── Widget/
    ├── BagItem.cs
    ├── BagItem.Generated.cs
    ├── BagTab.cs
    └── BagTab.Generated.cs

Editor/UIBindings/BagUI/
├── BagUI_Binding.asset
└── Widget/
    ├── BagItem_Binding.asset
    └── BagTab_Binding.asset
```

1. 新建窗口时可一并生成 UXML、独立 USS、业务脚本和绑定脚本。也可以先用 UI Builder 设计，再选中 UXML 右键生成。生成器创建缺少的映射目录。
2. 每个窗口的局部模板放在该窗口的 `Widget/` 下，每个模板都有独立 UXML 和 USS。已存在的共享组件引用同一份资源和脚本，不为每个使用位置再复制一份。
3. 每个受生成器管理的 UXML 对应一个编辑器专用 ScriptableObject，以 UXML 的 GUID 关联。资源移动或改名后仍可找到配置。**能找到配置不代表目录、类型名和资源地址仍匹配**，不匹配时报告错误，由开发者修复。
4. 不自动搬迁或改名业务脚本，不增加路径同步工具。`.asset` 绑定配置不进入 `Resources`、YooAsset 收集区或运行时包。

### 3.2 资源命名

当前 [YooAsset 收集配置](../UnityProject/Assets/Editor/AssetBundleCollector/AssetBundleCollectorSetting.asset) 的默认包开启地址寻址，UI 目录采用 `AddressByFileName`、`PackSeparately`、`CollectAll`。[地址规则](../UnityProject/Packages/YooAsset/Editor/AssetBundleCollector/DefaultRules/DefaultAddressRule.cs) 取不带扩展名的文件名。

- 窗口或独立 Widget 使用 `BagUI.uxml`、`BagItem.uxml`，USS 分别命名为 `BagUI_Style.uss`、`BagItem_Style.uss`。不要把 `BagUI.uss` 与 `BagUI.uxml` 同时作为同包的可寻址资源。迁移时也要避免旧同名 Prefab 与新 UXML 同时被收集。
- 默认按类名寻址。`[Window(UILayer.UI)]` 的 `BagUI` 加载地址 `BagUI`。`[Window(UILayer.UI, location: "CustomBag")]` 显式改为 `CustomBag`，绑定检查按实际映射验证。
- UXML 引用本地 USS 和子模板。名称检查覆盖整个 UI 收集范围，并对照实际包内的其他地址。不同目录不能自动解决同名冲突。`Resources` 项按自身相对路径单独校验。
- `location` 只覆盖资源地址。它不免除脚本类型、目录规则、资源是否存在、地址唯一性等其他检查。

<a id="generation"></a>

## 4. 自动代码生成

### 4.1 编辑入口与触发方式

扩展 [现有生成器](../UnityProject/Assets/Editor/UIScriptGenerator/ScriptGenerator.cs) 的开发习惯。Project 中选中 UXML 可创建窗口、创建 Widget、生成或重新生成绑定、检查当前界面。工具侧提供全部重新生成、全部检查、规则设置及失效绑定清理。具体菜单排布可随现有编辑器工具统一。

| 模式 | 触发与写入 |
|---|---|
| **手动，默认** | 开发者主动生成。保存 UXML 不自动写 C#，构建前仍检查是否过期。 |
| 自动，可选 | 保存或导入 UXML 后，只有参与绑定的节点、字段名、类型、查询范围、事件或 Widget 映射变化时才更新对应代码。规则配置变化同样应能识别失效的绑定。 |
| 两种模式共同要求 | 调整颜色、尺寸、布局和普通 USS 样式不改写 C#。生成结果相同则不重写文件，防止反复导入或无意义编译。 |

### 4.2 自定义前缀、类型与事件

延续 [ScriptGeneratorSetting](../UnityProject/Assets/Editor/UIScriptGenerator/ScriptGeneratorSetting.cs) 和 [ScriptGenerateRuler](../UnityProject/Assets/Editor/UIScriptGenerator/ScriptGenerateRuler.cs) 的配置方式。开发者可新增、删除、修改前缀或匹配规则，配置字段命名风格、预期控件类型、Widget 识别、类名推导、模板标志、事件生成、方法命名和 UniTask 异步选项。支持 `_name` 和 `m_name` 等原有字段风格。

**前缀只表示开发意图。** UXML 实际元素类型决定强类型字段，并与规则核对。例如把 `m_btnLogin` 错建成 `Label` 时提示预期 `Button`、实际 `Label`，停止本界面生成。普通装饰节点默认不生成字段。`m_`、`btn_`、`m_txt` 等均为可配置示例，不硬编码。

| 节点示例 | 目标类型或用途 | 示例字段 / 回调 |
|---|---|---|
| `m_goPanel`、`m_rectContainer` | `VisualElement` | `_goPanel`、`_rectContainer` |
| `m_textName`、`m_tmpName` | `Label`，可保留旧前缀而不引用 TMP | `_textName`、`_tmpName` |
| `m_btnLogin` | `Button` | `_btnLogin`、`OnClickLoginBtn()` |
| `m_imgIcon` | `Image` | `_imgIcon` |
| `m_inputAccount` | `TextField` | `OnAccountInputChanged(string value)` |
| `m_toggleMusic` | `Toggle` | `OnMusicToggleChanged(bool value)` |
| `m_sliderVolume` | `Slider` | `OnVolumeSliderChanged(float value)` |
| `m_dropdownLevel` | `DropdownField` | `OnLevelDropdownChanged(string value)` |
| `m_scrollContent`、`m_listBag` | `ScrollView`、原生 `ListView` | `_scrollContent`、`_listBag` |
| `m_progressHP` | `ProgressBar` | `_progressHP` |
| `m_itemRoleInfo` | 按 Widget 规则推导或显式选择脚本 | 规则 `{Name}Widget` 可推导 `RoleInfoWidget` |

### 4.3 分部类和文件所有权

| 文件 | 首次生成 | 再次生成 |
|---|---|---|
| `BagUI.Generated.cs` | 生成字段、原生查询、静态组件绑定、模板引用、控件事件注册与解绑 | 验证通过后可重建。删除或重命名控件会同步移除旧绑定。 |
| `BagUI.cs` | 生成 `partial` 业务类、基类、窗口特性及已启用的空事件方法 | 只补充缺失的事件方法。不得覆盖已有实现、删除方法或推测改名后应迁移的业务逻辑。 |
| `Widget/BagItem.cs` 与 `BagItem.Generated.cs` | 缺少新组件类型时自动创建一对文件 | 对已有类型复用同一业务类，按同样规则更新。不因不同父节点名重复生成类。 |

两份文件共享命名空间、类名、访问级别和相容的声明。生成器不依赖运行时反射扫描字段。按钮默认自动绑定，前缀规则或单个节点可关闭，业务可自行注册。手动注册的控件事件由注册者负责清理，避免同一控件同时自动和手动绑定同一回调。

**示例**　下面仅展示绑定成功时的核心代码。生成器还必须输出 [运行时缺失检查](#resources)，并能在只绑定了部分控件时安全解绑。

```csharp
// LoginUI.Generated.cs
using UnityEngine.UIElements;

namespace GameLogic
{
    partial class LoginUI
    {
        private Button _btnLogin;

        protected override void ScriptGenerator()
        {
            _btnLogin = Root.Q<Button>("m_btnLogin");
            // 省略生成器在这里插入的必需节点检查
            _btnLogin.clicked += OnClickLoginBtn;
        }

        protected override void UnbindGeneratedEvents()
        {
            if (_btnLogin != null)
                _btnLogin.clicked -= OnClickLoginBtn;
        }
    }
}
```

```csharp
// LoginUI.cs
namespace GameLogic
{
    [Window(UILayer.UI)]
    partial class LoginUI : UIWindow
    {
        private void OnClickLoginBtn()
        {
            // 此处由开发者编写登录逻辑
        }
    }
}
```

- 值变更事件需把原生事件转换成约定参数，例如将新值交给 `OnVolumeSliderChanged(float value)`。异步回调生成适配委托，保存可解绑的同一委托或具名方法，不能用两个不同的匿名表达式分别注册和注销。
- 每个实例只自动注册一次。隐藏保留，重显不重复注册。框架在销毁时独立调用 `UnbindGeneratedEvents()`，不依赖开发者调用 `base.OnDestroy()`。`AddUIEvent` 注册的业务事件仍走原有事件管理器。
- 删除按钮后保留原业务方法并提示失去绑定。重命名后补齐新方法、提示核对旧逻辑，不自动改写原方法体。已存在但签名不兼容时报告差异，不覆盖代码。若无法可靠确定补入位置，应停止并报错。

<a id="templates"></a>

## 5. Widget 边界、复用与模板

### 5.1 可视化绑定配置

选中 UXML 后，绑定面板列出命中的节点。可从下拉框选择已有 Widget 脚本，覆盖模板标记、事件开关及特殊控件生成规则。按 **节点显式配置 → UXML Template 对应类型 → 前缀命名推导** 决定 Widget 类型。配置持久化到该 UXML 的绑定文件，重新生成时保留。

| 父界面节点 | 绑定脚本 | 是否为模板 | 初始化结果 |
|---|---|---|---|
| `m_itemPlayer` | `RoleInfoWidget` | 否 | 独立静态实例 |
| `m_itemEnemy` | `RoleInfoWidget` | 否 | 同一脚本，独立实例 |
| `m_itemBoss` | `RoleInfoWidget` | 否 | 同一脚本，独立实例 |
| `m_itemSkill` | `SkillWidget` | 是 | 只获取隐藏模板，等待业务创建 |

- 命中已启用的 Widget 规则并推导出新类型时，自动创建缺少的业务及绑定脚本，支持递归生成嵌套组件。若原来显式选择的脚本已被删除，按失效引用提示重新绑定，不静默创建同名替代脚本。
- 前缀规则可以默认将匹配 Widget 设为自动隐藏模板，对固定展示的节点可独立关闭。旧项目中 `m_itemTouch` 等名称可能仅指普通容器，迁移时要核对是否真的是 Widget，允许指定为普通 `VisualElement`。
- 同一脚本的多个实例只允许实例根名不同。参与绑定的内部子节点名称、控件类型、相对层级和嵌套边界须一致。颜色、位置、尺寸、样式可以不同。若不一致，指出两个资源及差异节点，停止生成，不让后生成的实例覆盖共享类的绑定。

### 5.2 同名检查与查询边界

父生成器遇到 Widget 根后，只负责该组件入口，内部控件交给子类。每个 Widget 仅在自己的 `Root` 范围内绑定。允许不同组件出现同名子节点，禁止同一绑定范围内重复的绑定名。非绑定装饰节点无需全局唯一，但不能导致查询命中错误对象。

```text
BattleMainUI
├── m_textName                     窗口字段
├── m_itemPlayer                   RoleInfoWidget 实例一
│   ├── m_textName                 实例一的字段
│   └── m_progressHP
└── m_itemEnemy                    RoleInfoWidget 实例二
    ├── m_textName                 实例二的字段
    └── m_progressHP
```

`Q<T>()` 会递归返回首个匹配元素。**只停止代码生成时的遍历，仍然不能保证运行时不串绑。** 生成器必须为上例父字段限定范围，例如先定位唯一容器，再用原生查询或按直接子级逐段定位，跳过嵌套 Widget 的内部树。不能仅靠当前兄弟顺序取第一个结果。生成器负责路径细节，开发者无需手写 UGUI 风格路径。无法唯一定位时阻止生成。

同一作用域内重名时，在 Console 输出警告、界面名和全部冲突路径，停止该界面生成。构建检查将未解决的重名视为阻断错误。映射到相同 C# 字段或事件名的不同节点也要提示，不能生成有歧义的成员。

### 5.3 两种模板来源，一份可编辑结构

**独立 UXML**　可预先创建 `Widget/BagItem.uxml` 和 `BagItem_Style.uss`，再在 UI Builder 中引用。跨窗口共享时使用同一份模板。

**父窗口内嵌设计**　第一次提取按以下顺序执行。

1. 在父 UXML 中完成排版，标记节点为模板并指定或推导 Widget 类型。保留原节点名、所在层级、可视化配置和关联样式。
2. 在所属窗口的 `Widget/` 下生成独立 UXML、USS，并在映射的脚本目录生成或复用组件脚本。把组件自身样式与父布局样式区分开，保留公共样式引用、嵌套模板和图片引用。
3. 校验提取结果后，**把父 UXML 中的原始子树替换成该 UXML 的 Template 引用和实例占位**，保留父窗口使用的实例名、排列位置及必要的实例样式。提取失败时保留可编辑原结构并报告错误。
4. 后续直接编辑独立 Widget 的 UXML 和 USS。父窗口预览引用同一份结构。再次生成时识别已提取的模板，不反向覆盖独立文件，不重复嵌套、不生成第二份模板。

**运行时约定**　Template 引用说明结构来源，绑定面板的“是否为模板”决定运行时行为。固定组件引用模板也可直接显示。标为模板的占位节点在初始化时设为 `DisplayStyle.None`，不占布局、不接收点击、不计入实例数、不创建业务 Widget、不参与更新。只隐藏占位节点，不把隐藏状态写到所有实例共享的根样式上。

创建实例时从同一 `VisualTreeAsset` 使用 `Instantiate()` 或 `CloneTree(...)` 生成新元素树。默认挂到模板占位的父容器，允许传入其他容器。每个实例独立绑定、持有数据并执行生命周期。模板始终隐藏，不依赖任意运行时节点深拷贝，也不把已展示的第一个实例当模板。

<a id="widgets"></a>

## 6. Widget 创建、数据与复用

### 6.1 保留的创建习惯

| 用途 | 目标调用或迁移方式 | 谁负责释放 |
|---|---|---|
| 静态绑定 | `CreateWidget<RoleInfoWidget>("m_itemPlayer")` 或向 `CreateWidget<T>` 传入已有元素 | 子组件解除自身绑定，父树持有原节点 |
| 模板创建 | `CreateWidget<BagItem>(_itemBag)`，可指定其他父容器。`_itemBag` 在此表示模板引用 | 创建方登记到所属窗口，销毁动态实例时移除其元素树 |
| 按地址动态加载 | `CreateWidgetByPath<T>`、`CreateWidgetByPathAsync<T>`，例如 `await CreateWidgetByPathAsync<BagItem>(container, "BagItem")` | 加载方持有引用并配对释放，父窗口最终兜底 |
| 按类型创建 | `CreateWidgetByType<T>`、`CreateWidgetByTypeAsync<T>`，默认用类型名寻址 | 与按地址加载相同 |
| 原 Prefab 创建能力 | 原 `CreateWidgetByPrefab<T>` 的使用点适配为模板实例化，替换旧参数类型。模板与静态节点的传参须能明确区分 | 不保留 `GameObject` 复制和销毁路径 |
| 原生虚拟列表 | 直接使用 `ListView.makeItem`、`bindItem`、`unbindItem`、`destroyItem` | 业务按原生列表复用和销毁规则管理，不由框架再包一层 |

模板引用的具体 C# 表示由实现阶段确定。字段必须能区分“已有节点”“创建实例的模板”和“已创建的 Widget 对象”。所有 Widget 都可继续嵌套子 Widget，传入其他挂载容器并不代表可以丢失逻辑父子关系。

### 6.2 数据只走一条路径

| 对象 | 数据约定 |
|---|---|
| `UIWindow` | 继续接受 `params object[] userDatas`，保留 `UserData` 取首项、`UserDatas` 取完整参数。 |
| `UIWidget` | 用于没有强类型数据需求的组件，不提供创建时的 `UserData` / `UserDatas`。 |
| `UIWidget<TData>` | 只使用 `Data`、可重写的 `SetData(TData data)` 与 `Refresh()`。需要多个值时组合为一个强类型对象。 |

现有 [UIBase.cs](../UnityProject/Assets/GameScripts/HotFix/GameLogic/Module/UIModule/UIBase.cs) 将参数属性放在公共基类中。迁移时应把窗口参数职责收回窗口侧，以免 Widget 仍通过继承暴露第二套入口。Launcher 的独立传参方式保持原样。

```csharp
// BagItem.cs，字段由生成器提供
partial class BagItem : UIWidget<ItemData>
{
    protected override void OnRefresh()
    {
        _textName.text = Data.Name;
        _textCount.text = Data.Count.ToString();
    }
}
```

```csharp
// 父窗口中的示意调用
var item = CreateWidget<BagItem>(_itemBag);
item.SetData(itemData);  // 更新 Data，自动触发 OnRefresh
item.Refresh();          // 数据未替换、需要重新显示时才调用
```

- `OnCreate()` 初始化组件。强类型 Widget 收到第一次 `SetData` 前不自动触发 `OnRefresh()`，避免空数据。普通无数据 Widget 延续原有刷新习惯。
- `SetData` 可重写。组件自行决定如何取消旧数据相关工作、移除订阅、清理选择态，再让新数据刷新。框架不增加 `OnBind()` 和 `OnUnbind()`。`Refresh()` 只刷新当前数据，不重新创建组件或重复注册事件。
- 拥有父窗口的 Widget 允许提前 `Destroy()`。同时解除父子关系、更新列表和自身资源引用，防止父窗口关闭时再次销毁。

### 6.3 批量数量调整

保留 [UIBase 的现有两个函数](../UnityProject/Assets/GameScripts/HotFix/GameLogic/Module/UIModule/UIBase.cs#L477) 的名称、数量驱动方式及参数职责。仅替换不再适用的 UGUI 类型。**不增加数据集合重载**，业务自行调用 `SetData`。

```csharp
AdjustIconNum(_items, dataList.Count, _container, _itemBag);
for (int i = 0; i < dataList.Count; i++)
{
    _items[i].SetData(dataList[i]);
}
```

- `AdjustIconNum<T>` 保留列表、目标数量、父容器、可选模板和资源地址参数。`AsyncAdjustIconNum<T>` 保留分帧处理、`maxNumPerFrame` 默认 5 和 `updateAction(item, index)`。异步版本在对应项就绪后处理数据。
- **窗口所有权已确定。** 窗口隐藏时保留实例，重复展示时复用。多余项若缓存，只能在所属窗口内隐藏和复用，不能跨窗口共享。关闭窗口时递归释放全部活动与缓存实例。模板本身不在业务列表内。
- **现状差异及实现建议。** 当前 `RemoveUnUseItem` 会从列表移除并销毁多余项。讨论中希望窗口内复用，同时保留原函数。建议让调用方列表仍对应目标数量，将缩减出的实例移入窗口内该组的隐藏缓存，扩容优先取回。例：10 → 6 → 8，外部数量依次为 10、6、8，第二次扩容可复用 2 项。该内部缓存策略属于实现建议，不能将它当成现有函数已经具备的行为。不得依靠新增集合重载或全局池来实现。
- 大量数据的虚拟化使用原生 `ListView`，由开发者直接配置原生回调、`itemsSource` 和刷新，不引入 `BindListView` 或 `UIListView<TWidget,TData>`。

<a id="lifecycle"></a>

## 7. 初始化、显隐、逐帧更新与销毁

### 7.1 首次创建

1. 加载模板、取得或创建元素树，确定 `Root`、`Parent`、`OwnerWindow` 和窗口打开参数，建立所有权。沿用 `UIBase.Injector` / `Inject()` 的注入时机。
2. 运行 `ScriptGenerator()`，查询本级控件并注册自动生成的控件事件。为所有静态 Widget 递归完成绑定和初始化。模板入口此时只准备模板、隐藏占位。
3. 各对象按 `BindMemberProperty()` → `RegisterEvent()` → `OnCreate()` 顺序初始化。静态子组件须在父级进入 `OnCreate()` 前就绪，因此父级能直接调用 `_itemRoleInfo.SetData(roleData)`。嵌套多层时同样先完成更深层组件。
4. 窗口调用 `OnRefresh()`，按堆栈排序并计算可见性。强类型子组件遵守首次数据规则。重复打开已有窗口刷新参数与内容，不重复执行创建流程。
5. `OnCreate()` 和首次 `OnRefresh()` 不等待布局，不因数据更新重新执行 `ScriptGenerator()`。尺寸相关行为见 [第 10 节](#layout)。

### 7.2 两种显隐操作

| 对象 | 推荐操作 | 行为 |
|---|---|---|
| 普通元素 | `element.style.display = DisplayStyle.None`，显示时用 `DisplayStyle.Flex` 或恢复原 USS 规则 | 只控制元素的布局与显示。清除局部覆盖时应尊重样式表。 |
| Widget | `widget.Visible = false` / `true` | 联动显示、更新资格与 `OnSetVisible(bool)`。不得只写根节点样式而绕开框架状态。 |
| 窗口 | `HideUI`、`ShowUI`、`CloseUI` 或窗口既有入口 | 同步处理堆栈、遮挡、缓存、延迟销毁与恢复。 |

区分“组件自己想显示”和“当前实际能显示”。实际可见要求本级、全部祖先和窗口都允许显示。父级隐藏不覆盖子级原有选择。例：背包隐藏前已有一项不可见，重新打开时它仍不可见。可见性变化才触发相应回调。`Visible` 与模板是否隐藏相互独立。普通元素和 Widget 均不新增 `SetActive()` 兼容方法。

### 7.3 统一更新

沿用 `UIModule` 的逐帧驱动和子组件更新列表。不为组件单独创建 Update 定时器。

- 未重写 `OnUpdate()` 的对象不执行空更新，仍需让有更新需求的后代得到调度。
- 未准备好、已销毁、窗口被隐藏或全屏遮挡、自己或任一祖先隐藏时停止相应更新。恢复可见后按原需求继续。
- 创建、销毁和调整层级时维护父子更新关系。执行更新过程中关闭窗口或销毁子组件，不得继续调度已失效实例。

### 7.4 销毁顺序

```text
停止更新，取消相关的延迟关闭与未完成工作
  → 先递归销毁子 Widget（含隐藏缓存）
  → 注销生成事件、布局回调、语言监听和框架管理的业务事件
  → 进入当前对象的 OnDestroy()
  → 移除由当前对象创建的元素，解除对借用节点的绑定
  → 配对释放所持资源引用，解除父子和栈记录
```

- 先子后父。父级 `OnDestroy()` 不能依赖子 Widget 继续工作。静态绑定节点由父树移除，不能因提前解绑而误删父界面的节点。
- 自动注册和注销均由框架完成，不要求业务重写销毁方法。业务自己直接注册的非托管事件、定时器及外部任务由业务自行清理。
- 主动销毁、正常关窗、加载失败、异步迟到、应用退出都可能触发清理。每份绑定和每个资源引用只清理一次，未完成创建的实例只能清理已建立的部分。

<a id="windows"></a>

## 8. 窗口 API、层级与缓存策略

### 8.1 保留的入口

以 [UIModule.cs](../UnityProject/Assets/GameScripts/HotFix/GameLogic/Module/UIModule/UIModule.cs)、[UIWindow.cs](../UnityProject/Assets/GameScripts/HotFix/GameLogic/Module/UIModule/UIWindow.cs) 和 [WindowAttribute.cs](../UnityProject/Assets/GameScripts/HotFix/GameLogic/Module/UIModule/WindowAttribute.cs) 为基线。保留现有泛型及 `Type` 入口，维持已有拼写和参数习惯。

| 场景 | 对外接口 |
|---|---|
| 同步打开 / 发起异步打开 / 等待打开 | `ShowUI<T>()`、`ShowUIAsync<T>()`、`await ShowUIAsyncAwait<T>()`。前两者保留现有 `Type` 形式。 |
| 传参 | `GameModule.UI.ShowUIAsync<LoginUI>(userData)`、`UserData`、`UserDatas` |
| 查询 | `HasWindow<T>()`、`HasWindow(Type)`、`GetTopWindow()`、`GetTopWindow(layer)`、`IsAnyLoading()` |
| 异步取得 | `GetUIAsync<T>(callback)`、`GetUIAsyncAwait<T>(cancellationToken)` |
| 隐藏 / 关闭 | `HideUI<T>()`、`CloseUI<T>()`、相应 `Type` 形式，以及窗口自己的 `Hide()`、`Close()` |
| 批量关闭 | `CloseAll()`、`CloseAllWithOut(window)`、`CloseAllWithOut<T>()` |
| 窗口属性 | `WindowName`、`WindowLayer`、`AssetName`、`FullScreen`、`FromResources`、`Depth`、`Visible`、`HideTimeToClose` 等逻辑属性 |

### 8.2 窗口栈和排序

- 保留 `[Window(UILayer.UI)]` 与现有 `int`、`UILayer` 配置方式，延续 `location`、`fullScreen`、`fromResources` 及 `hideTimeToClose`。无额外配置时默认 UI 层、按类型名寻址、非全屏、常规资源加载。
- 默认五层从下到上为 `Bottom = 0`、`UI = 1`、`Top = 2`、`Tips = 3`、`System = 4`。允许开发者增加自定义层，按层级值排序并建立独立容器。自定义层沿用同一套窗口管理。
- 同层后打开的窗口置顶。已有窗口重开时复用原对象，移至该层最前方，更新参数并刷新。`Depth` 保留逻辑排序含义，实际绘制顺序用元素的同级顺序实现，如 `BringToFront()`。异步返回顺序不能替代窗口栈顺序。保留 `OnSortDepth()` 及子组件通知。
- 按栈自上而下判断已准备且应显示的全屏窗口，遮住下方界面。关闭或隐藏后恢复仍应显示的下层窗口，不能顺带打开业务已经主动隐藏的窗口。
- 空根节点与纯分层容器不拦截点击，可使用 `PickingMode.Ignore` 并保留子控件交互。遮罩样式、弹窗外点击和是否关闭由业务界面自行决定。

### 8.3 Hide 与 Close

| 操作或取值 | 目标行为 |
|---|---|
| `HideUI` 且 `hideTimeToClose > 0` | 隐藏并保留窗口、Widget 和资源引用，启动延迟销毁。默认 10 秒。 |
| `hideTimeToClose <= 0` | 按原逻辑立即关闭，包括负数。没有 `-1` 常驻缓存语义。 |
| 计时到期前重新打开 | 取消延迟销毁，复用已有窗口，恢复显隐、层级和更新，调用 `OnRefresh()`。 |
| 计时到期或 `CloseUI` | 立即执行完整销毁，从堆栈移除，重新计算排序与下层可见性。 |

加载期间重复打开沿用现有逻辑，本次不扩展共享等待、参数覆盖等并发语义。**已明确失败的打开请求**按 [第 11 节](#resources) 收尾，不能因保留旧逻辑而遗留无效窗口或一直等待。

<a id="theme"></a>

## 9. 全局主题、字体与多语言

### 9.1 内置资源归属

公共主题、基础样式、字体和 PanelSettings 随安装包发布，由启动与业务 UI 共用，**不参与热更新**。示例组织如下。

```text
Assets/Resources/UI/
├── PanelSettings.asset
├── TEngineTheme.tss
├── Fonts/
│   ├── DefaultFont
│   ├── FallbackFont
│   └── PanelTextSettings.asset
└── Styles/
    ├── Variables_Style.uss
    ├── Global_Style.uss
    ├── Button_Style.uss
    ├── Font_Style.uss
    └── Color_Style.uss
```

- `TEngineTheme.tss` 统一引用变量和公共样式。UI Builder 选择同一主题预览，运行时由共享 `PanelSettings` 使用，窗口无需重复引用公共 USS。修改公共样式应反映在预览及运行时。
- 公共样式统一管理字体、颜色、按钮和通用布局。窗口与组件各自 UXML 引用自己的 `_Style.uss`。局部样式通过合适的选择器和作用域覆盖公共默认值，避免波及兄弟窗口。公共样式不以资源包依赖的形式重复打包。
- 变量文件提供默认值，可自由扩展，不强制所有界面使用。以下值只说明命名和引用方式，不锁定美术方案。

```css
/* Variables_Style.uss */
:root {
    --color-primary: #3498db;
    --color-danger: #e74c3c;
    --color-text: #ffffff;
    --font-size-small: 20px;
    --font-size-normal: 24px;
    --font-size-large: 32px;
    --spacing-normal: 10px;
    --radius-normal: 8px;
}

/* Button_Style.uss */
.btn-primary {
    background-color: var(--color-primary);
    border-radius: var(--radius-normal);
    font-size: var(--font-size-normal);
}
```

### 9.2 字体和语言

- 使用 TextCore 与 Panel Text Settings。设置默认字体和回退字体，验证中文、标点、数字和目标语言缺字回退。公共 USS 可提供 `font-default`、`font-title`、`font-number` 等样式类。标题或数字的样式选择不要求单独的语言字体切换系统。
- 保留现有多语言模块和手动取文本的调用路径。带 `localize` 类的文本节点，其原始 `text` 是语言 Key。例如 `Game_Start` 在中文显示“开始游戏”，切换英文显示“Start Game”。
- 绑定时保存**原始 Key**，不能用上一种语言的翻译结果作为下一次查询键。切换语言时刷新已绑定控件，注销时解除监听。未标记的文本不自动改写，业务手动赋值不与自动绑定争用同一字段。
- Launcher 保留已有启动文本来源与手写更新逻辑。语言资源尚未就绪时不依赖热更新程序集运行。

<a id="layout"></a>

## 10. 分辨率、安全区与布局时机

### 10.1 项目级适配

| 配置项 | 约定 |
|---|---|
| 方向选择 | **默认由开发者在项目配置中固定选择**。可改为按屏幕方向自动切换对应配置。这里控制 UI 的适配方案，不额外改变设备旋转权限。 |
| 缩放 | 由 `PanelSettings` 统一使用 `Scale With Screen Size` 和 `Match Width Or Height`，窗口与 Widget 共用。 |
| 当前基线 / 竖屏示例 | 参考分辨率 750 × 1334，匹配值 0，以宽度为准。对应原 UIRoot 的 CanvasScaler 配置。 |
| 横屏示例 | 参考分辨率 1920 × 1080，匹配值 1，以高度为准。横竖屏参数分别可调，不把示例尺寸硬编码到窗口。 |

### 10.2 安全区

支持全局默认、单个 UIWindow 覆盖、VisualElement 局部适配。全屏背景和特效可铺满屏幕，血条、返回按钮等交互内容留在安全区内。

| UI Builder 中的 USS Class | 适配范围 |
|---|---|
| `safe-area` | 四个方向 |
| `safe-area-top`、`safe-area-bottom` | 仅顶部或底部 |
| `safe-area-left`、`safe-area-right` | 仅左侧或右侧 |

将屏幕像素安全区转换至实际 Panel 的布局坐标，处理缩放和上下方向差异。父级已处理的边不能在子级叠加。重算以原始布局为基础，分辨率、屏幕方向或安全区改变时恢复再计算，避免重复累加。保留原安全区能力，替换 `CanvasScaler`、`RectTransform`、`SetUIFit` 等旧实现依赖。具体适配只作用于选择的节点。

### 10.3 布局依赖逻辑

`OnCreate()` 和首次 `OnRefresh()` 中可以设置文本、图片和事件，但此时读取宽高可能尚无有效值。后续刷新也可能读到上一轮布局。需要实际尺寸的界面按需使用 `RegisterLayoutChanged(element, callback)`，底层注册 `GeometryChangedEvent`，对象销毁时自动注销。

```csharp
protected override void OnCreate()
{
    RegisterLayoutChanged(_goPanel, OnLayoutChanged);
}

private void OnLayoutChanged(GeometryChangedEvent evt)
{
    var width = evt.newRect.width;
    var height = evt.newRect.height;
    // 只在尺寸或位置确实变化时处理依赖布局的逻辑
}
```

事件可能多次触发，监听者应避免反复写回相同尺寸造成循环。它不是每次刷新都会执行的回调。保持原有首次刷新时机，不增加 `OnLayoutReady()`，不统一等待一帧。

<a id="resources"></a>

## 11. 资源加载、持有与失败处理

### 11.1 加载路径

| 内容 | 来源 | 生命周期 |
|---|---|---|
| 主题、字体、PanelSettings | `Resources/UI/` | 宿主共用，随安装包发布，单个窗口无权释放全局资源 |
| LoadUpdateUI、LoadTipsUI | Launcher 既有 `Resources/UIWindow/` 寻址习惯 | Launcher 独立管理，更新开始前可用 |
| LogUI | `FromResources` 指定的内置资源路径 | 沿用系统窗口的生命周期和调试配置 |
| 常规窗口、独立 Widget、局部 USS 与图片 | YooAsset 业务资源，UXML 按地址取得 | 各加载者登记实际持有的资源引用，关闭或替换时配对释放 |

1. 适配原 [IUIResourceLoader](../UnityProject/Assets/GameScripts/HotFix/GameLogic/Module/UIModule/IUIResourceLoader.cs)。把 `LoadGameObject` 与 `Instantiate(GameObject)` 路径替换为取得 `VisualTreeAsset`、实例化元素树和挂载到目标容器。保留已有同步、异步、资源包名称及取消能力。
2. 复用 [IResourceModule](../UnityProject/Assets/TEngine/Runtime/Module/ResourceModule/IResourceModule.cs) 的 `LoadAsset<T>`、`LoadAssetAsync<T>`、`UnloadAsset` 及 [原资源模块](3-1-资源模块.md) 的缓存机制。预加载同样使用资源模块，不新增 `PreloadUIAsync`。
3. 原 UGUI 路径依赖 `AssetsReference` 随 GameObject 销毁释放。新元素树从层级移除不会替框架归还资源模块引用。窗口或 Widget 应记录自己实际取得的资源、异步任务和释放责任，避免泄漏、过早释放或重复释放。
4. 父模板间接引用的 USS、字体和子模板随所属依赖链管理。仅对另外单独加载的资源配对释放。共享同一模板的其他活跃实例仍需可用。`Resources` 和 YooAsset 取得的对象按各自来源管理。

### 11.2 动态图片

保留熟悉的扩展调用形式。`_imgIcon.SetSprite("Icon_Sword")` 设置 Toolkit `Image`，`_goBackground.SetBackground("BG_Main")` 设置元素背景。名称示例沿用讨论约定，底层适配 Toolkit 类型。

- 由 YooAsset 异步加载。业务不需要手动管理这两类扩展发起的图片加载与释放。
- 同一目标快速请求 A、B 两张图时，只允许有效的最新请求写入。A 晚到时归还它持有的引用，不覆盖 B。替换后释放旧引用。
- 目标 Widget 或窗口已销毁时，取消未完成工作或回收迟到结果，不再写入无效节点。窗口隐藏复用时按已有缓存生命周期处理。
- 组件复用且数据改变时，图片扩展负责其自身的请求时序。业务其他异步任务仍由具体组件负责，不添加统一的数据绑定生命周期。

### 11.3 失败时的可观察行为

**生成绑定失败。** 对必需节点检查查询结果和类型。出现错误时至少提供以下信息，避免业务代码首先收到无上下文的空引用异常。

```text
[UI绑定失败]
窗口 LoginUI
资源 LoginUI.uxml
节点 LoginUI/m_goLoginPanel/m_btnLogin
预期类型 UnityEngine.UIElements.Button
实际结果 未找到对应节点
```

编辑器环境在清理后抛出带上下文的异常，便于定位。正式运行环境记录错误并中止该界面初始化，不影响其他窗口。嵌套 Widget 报错时带上所属窗口和组件相对路径。异常日志界面自身失败时避免递归打开同一错误界面。

**资源或初始化失败。** UXML 缺失、实际类型不符、加载返回空、创建中断或必需绑定失败都要走失败收尾。

1. 记录窗口名、资源地址、失败原因，区分资源加载失败与控件绑定失败。
2. 停止继续初始化，处理已创建的子组件和已注册的回调，从视觉树中撤下残留节点。
3. 归还本次持有的资源，清理计时器、待更新记录、窗口栈中的失败项和加载状态。恢复下层可见性，允许稍后重新打开。
4. 已在等待本次失败打开的 `ShowUIAsyncAwait<T>()` 及时结束并返回 `null`。不能把“资源已到达”误当成“控件已成功绑定”。编辑器诊断和等待方收尾都要落实，异常不能跳过清理或让调用方悬挂。
5. 不自动重试，不增加专用错误弹窗。业务可根据返回结果决定下一步。原有调试 LogUI 仍遵循其自身开关。

当前实现的 `ShowUIAwaitImp` 在新窗口首次打开时轮询 `IsLoadDone`，已有窗口走另一条路径。迁移要让**失败**成为明确的结束状态，不能仅靠超时退出。该要求不扩展为重新设计所有并发打开请求。

<a id="validation"></a>

## 12. 编辑器检查、清理与构建阻断

### 12.1 工具职责

| 入口 | 行为 |
|---|---|
| Project 右键 UXML | 创建 UIWindow / UIWidget、生成代码、重新生成当前绑定、检查当前界面 |
| `Tools / UI Toolkit / 检查全部 UI` | 只读检查资源、关联、生成结果及脚本，输出可定位的诊断 |
| `Tools / UI Toolkit / 检测无效绑定` | 列出缺少源文件、绑定节点、脚本、重复记录及可能被其他界面共享的对象 |
| `Tools / UI Toolkit / 清理无效配置` | 显示待处理项目，可一键清理已确定失效的编辑器配置。只对绑定资产或其中的失效记录执行清理。 |
| 全部重新生成与生成器设置 | 由开发者主动执行写入，统一管理生成模式、路径、字段、前缀、事件和模板规则 |
| YooAsset 资源包构建前 | 自动执行全量只读检查。**任何错误都必须阻止构建**，不得只打印错误后继续出包。 |

### 12.2 判断与处理规则

| 情况 | 检测和生成行为 | 清理工具可做的事 |
|---|---|---|
| UXML 已删除 | 报出原资源、失效关联和仍在使用的脚本 | 清理该 UXML 对应的绑定 ScriptableObject，保留业务脚本及共享资源 |
| UXML 仍在，Widget 节点已删除 | 列出具体失效节点及绑定记录 | 只移除对应记录，保留其他节点和配置文件 |
| 已绑定 Widget 脚本被删除 | 提示缺少脚本和引用位置，要求重新绑定。跨窗口共享者全部可定位 | 不自动删除其他引用，不擅自选择替代类 |
| 重复记录 | 显示重复项。冲突配置不得任意覆盖 | 可移除明确冗余的记录，语义冲突需由开发者修复 |
| UXML 移动或重命名 | 通过 GUID 找回配置，检查目录映射、资源地址、类名与显式 `location`。不匹配直接报错 | 不搬迁、不改名、不自动同步脚本 |
| 同作用域重名、字段冲突、类型不符、查询存在歧义 | 列出路径和预期 / 实际类型，停止该界面生成。不同组件范围允许同名 | 交由开发者修正 |
| 多个节点复用同一 Widget，内部绑定结构不一致 | 指出不一致的名称、类型、层级或组件边界 | 不改写共享组件 |
| 资源地址冲突、缺失模板、必要绑定缺失、生成代码过期 | 输出所属窗口、资源及修复位置，构建检查判定为错误 | 不改动代码或业务资源 |
| 仅旧回调失去自动绑定 | 给出警告，提醒确认原逻辑去向。已无绑定且不影响编译的旧方法可以保留 | 不删除或重写业务方法 |

**检查与清理分离。** 每次生成都检查本界面无效绑定。检查、构建前验证和移动改名检测都不自动写文件。清理工具不删除 C#、UXML、USS、共享脚本或其他窗口的有效配置。仅样式变化不判定绑定代码过期。判定应针对当前绑定结构、类型和规则生成结果，而非单看文件时间。

**警告与错误分离。** 同域重名即使生成阶段以警告展示，也已经阻止本次生成，未修复时属于构建错误。未绑定的遗留方法等非阻断提醒只报告警告。构建入口应返回明确失败结果，覆盖编辑器及实际使用的命令行构建路径，避免绕过同一套检查。

<a id="migration"></a>

## 13. 实施顺序与旧依赖清理

以下是后续实施建议。各步骤属于同一次直接替换，不把双实现、长期兼容层或额外程序集列为交付物。

### 13.1 建议工作顺序

| 阶段 | 需要完成的工作 | 进入下一阶段前核对 |
|---|---|---|
| 1. 核对现状 | 记录启动、窗口栈、界面布局、前缀配置、资源地址及程序集依赖。区分迁移前已存在的工作区修改。 | 有可比较的界面、启动路径和 API 清单 |
| 2. 建立 Toolkit 根与驱动 | 准备内置 PanelSettings、主题、字体和共享宿主，替换 UI 根、创建、排序、适配与释放路径。 | 同一文档可供 Launcher 和业务使用，五层、扩展层及资源持有关系成立 |
| 3. 验证首个窗口 | 用 BattleMainUI 验证原启动调用、原生查询、局部同名、窗口栈、资源释放和布局。 | 在目标分辨率与安全区下可打开、隐藏、重显和关闭，无串绑 |
| 4. 建立生产工具 | 完成配置、生成器、模板提取、事件解绑、检查与失效记录清理。 | 首次生成、重复生成、删除、重命名和嵌套复用用例通过 |
| 5. 完成全部界面和适配 | 迁移 LoginUI、TestUI 用途、LogUI、更新进度和提示窗。完成动态图片、多语言、字体和输入组件替换。 | 未加载热更新代码时 Launcher 仍可运行，原业务调用可用 |
| 6. 移除 UGUI / TMP | 按下表清除依赖和残留资源。更新包解析结果，检查所有目标程序集。 | 无 UGUI 或 TMP 直接及有效间接依赖，无丢失脚本或引用 |
| 7. 端到端验证 | 运行全量检查，验证失败阻断、编辑器运行、资源包、IL2CPP 构建及 HybridCLR 真机热更。 | 以第 14 节为验收依据，记录实测结果和未覆盖平台 |

### 13.2 需要检查的仓库位置

| 位置 | 迁移时的处理 |
|---|---|
| [Packages/manifest.json](../UnityProject/Packages/manifest.json) 与 [packages-lock.json](../UnityProject/Packages/packages-lock.json) | 替换完成后移除 `com.unity.ugui@1.0.0`、`com.unity.textmeshpro@3.0.9` 直接依赖，核对重新解析的依赖树。保留 `com.unity.modules.uielements`。不能按名称误删 `com.unity.modules.ui` 等仍需的 Unity 内置模块。 |
| [TEngine.Runtime.asmdef](../UnityProject/Assets/TEngine/Runtime/TEngine.Runtime.asmdef)、[GameLogic.asmdef](../UnityProject/Assets/GameScripts/HotFix/GameLogic/GameLogic.asmdef)、[Launcher.asmdef](../UnityProject/Assets/Launcher/Launcher.asmdef) 和 Editor 程序集 | 同时核对名称引用、GUID 引用、条件引用和生成脚本，不仅搜索 `using`。检查 [ProjectSettings.asset](../UnityProject/ProjectSettings/ProjectSettings.asset) 各目标平台的 `TextMeshPro` 宏等过时开关。 |
| [UniTask.asmdef](../UnityProject/Packages/UniTask/Runtime/UniTask.asmdef) 与 [UniTask.TextMeshPro.asmdef](../UnityProject/Packages/UniTask/Runtime/External/TextMeshPro/UniTask.TextMeshPro.asmdef) | 保留 UniTask 核心。清理或停用旧 TMP 适配程序集以及依赖 UGUI 的扩展，检查 `UnityAsyncExtensions.uGUI.cs` 和 `UnityBindingExtensions.cs` 条件编译与版本定义，确保无旧组件强引用。 |
| [LocalizationModule](../UnityProject/Assets/TEngine/Runtime/Module/LocalizationModule) | 清理 UnityUI Text、Image、RawImage、TMP Label、TMP UGUI、LocalizeDropdown、SetLanguageDropdown 等旧目标或适配器。保留数据、语言切换和手动查询。 |
| [ResourceModule](../UnityProject/Assets/TEngine/Runtime/Module/ResourceModule) 与 [Runtime/Extension](../UnityProject/Assets/TEngine/Runtime/Extension) | 检查 SetSpriteExtensions、SetSpriteObject、ResourceExtComponent.SubSprite、AssetsSetHelper、材质与 Tween 辅助代码。仅处理依赖旧控件的部分，保留其他系统需要的通用资源能力。本次不开发 Toolkit 动画库。 |
| [UIModule](../UnityProject/Assets/GameScripts/HotFix/GameLogic/Module/UIModule)、[UIScriptGenerator](../UnityProject/Assets/Editor/UIScriptGenerator)、[Launcher](../UnityProject/Assets/Launcher) | 替换 GameObject 加载器、旧控件查找、`UIBindComponent` 组件索引、Canvas 排序、旧安全区辅助和 Launcher 的 Canvas 路径。生成器规则中去掉对 UGUI、TMP 类型的硬依赖。 |
| UI Prefab、主场景、字体、示例与序列化设置 | 迁移后移除旧 UI Prefab、UGUI Canvas、CanvasScaler、GraphicRaycaster 及不再使用的 UI 相机。检查其他用途后移除仅供旧 UI 使用的 EventSystem 和输入模块。保留现有非 UI 功能，排查 Missing Script、失效 GUID 和遗留资源地址。 |

**验证范围**　编辑器可运行不能证明真机构建可用。需要覆盖 IL2CPP 裁剪、AOT 泛型实例、`UIWidget<TData>`、按类型创建窗口、生成委托、需要的自定义控件注册或保留、UXML/USS/图片依赖和字体回退。验证内置启动界面在未取得远端资源前可用，热更新后能打开新业务窗口。仍被第三方包拉入的旧依赖要定位来源并解决，不把仅删除清单条目算作完成。

<a id="acceptance"></a>

## 14. 验收清单

所有项均为**待执行**。后续按编辑器、资源包、目标平台与真机记录实际结果。本次整理不把原 UGUI 界面的运行结果当作 Toolkit 的验证结果。

### 14.1 开发工具与生成器

- [ ] **G01**　新建窗口与从已有 UXML 生成两条入口都能工作。根目录、命名空间、字段风格和后缀可配，脚本相对路径与资源一致。
- [ ] **G02**　默认手动。切换自动后，只有影响绑定的内容发生变化才写 C#。只改颜色、尺寸或布局，生成文件无差异。
- [ ] **G03**　自定义 `btn_`、`m_txt` 和 Widget 规则生效。类型不符能定位实际节点。单控件可关闭事件，可配置回调名称及异步选项。
- [ ] **G04**　首次生成空回调，再次生成保留手写实现。新增仅补缺项。删除和重命名后自动绑定更新，原回调仍在并收到提示。
- [ ] **G05**　同范围重名报告全部冲突路径并停止生成。不同组件允许同名。交换兄弟顺序后，父字段与各子组件仍绑定到自身目标。
- [ ] **G06**　首次提取内嵌模板时在窗口 `Widget/` 下生成独立 UXML 与 USS，父级改为 Template 引用。重复生成不重复提取，独立文件中的修改保留。
- [ ] **G07**　多个不同根名复用同一脚本，字段、事件、数据互不干扰。改变一个实例的绑定子节点类型或结构后报错，只改样式可通过。
- [ ] **G08**　移动或重命名 UXML 后仍能找到 GUID 关联配置，映射错误由工具指出。检查不改文件。删除节点或源 UXML 后能分别清理记录或配置资产，不伤及共享组件和业务文件。
- [ ] **G09**　故意制造地址冲突、缺脚本、过期绑定、缺模板和同域重名，分别验证实际 YooAsset 构建入口返回失败。修复后全量检查及构建可继续。

### 14.2 生命周期与窗口行为

- [ ] **W01**　启动仅有一个 UIDocument。默认五层及一个新增层顺序正确，同层重开置顶，全屏窗口遮挡与关闭恢复符合堆栈，空容器不挡点击。
- [ ] **W02**　同步、异步、等待式打开，泛型与原有类型入口、窗口参数、查询、隐藏、关闭和批量关闭均可用。
- [ ] **W03**　静态子组件在父 `OnCreate()` 前就绪。模板占位始终隐藏、不占布局、不参与计数或更新。可挂载到默认父级或指定容器。
- [ ] **W04**　泛型 Widget 未给数据不自动刷新。`SetData` 更新后只触发预期刷新。`Refresh` 使用当前数据，Widget 不暴露窗口参数。
- [ ] **W05**　数量调整与分帧创建保留两个原入口，业务主动设置数据。核对缩减、再次扩容、清空、提前销毁和最终释放。原生 ListView 可独立工作。
- [ ] **W06**　仅需要更新的可见对象参与帧更新。隐藏祖先时后代停更，重显后原本隐藏的子组件保持隐藏。
- [ ] **W07**　10 秒默认隐藏期内重开不重复创建或注册。超时清理。设为 0 或负数立即关闭。`CloseUI` 直接销毁，主动销毁子项不会二次释放。
- [ ] **W08**　多次打开和隐藏后一次点击只触发一次事件。最终关闭按先子后父顺序清理，控件、业务事件、布局回调和语言监听无残留。
- [ ] **W09**　缺失资源或绑定时日志包含界面、资源、节点或失败原因。编辑器能定位异常，正式环境无残留，等待打开返回 `null`，再次打开可恢复。
- [ ] **W10**　动态图片 A、B 连续请求并让 A 后到，最终显示 B。加载中销毁窗口或 Widget 后不写入旧节点，资源引用能恢复到预期水平。

### 14.3 显示、资源与交付

- [ ] **R01**　UI Builder 预览和运行时共享 TSS、字体及变量。窗口局部样式不污染其他窗口，中文和缺字回退正常。
- [ ] **R02**　语言切换往返两次仍使用原 Key。未标记节点保持原值，手动查询仍可用。
- [ ] **R03**　测试开发者固定方向、自动切换、横竖屏、异形屏与普通屏。安全边距不累计，背景保持全屏。布局回调能取得有效尺寸。
- [ ] **R04**　Launcher 在资源系统初始化前展示更新与提示。业务接管后正常进入 BattleMainUI。验证 LoginUI、测试资源去向、LogUI 异常堆栈和调试开关。
- [ ] **R05**　依赖清理后检查包树、各目标平台宏、源码、程序集、预制体和场景。无遗留 UGUI / TMP 运行依赖、编译错误、缺失脚本或资源引用。
- [ ] **R06**　构建实际 YooAsset 包，确认内置资源未被重复收集，编辑器绑定配置未入包。验证独立模板、嵌套引用、图片和局部样式完整。
- [ ] **R07**　完成目标平台 IL2CPP 构建及 HybridCLR 真机热更新验证。包含冷启动、资源更新、泛型组件、窗口反复开关和资源释放。

<a id="boundaries"></a>

## 15. 范围边界与待验证项

### 15.1 已经排除或暂缓的功能

| 议题 | 最终决定 |
|---|---|
| 双实现与兼容包装 | 走方案 C。不保留 UGUI 后端、双实现切换、`FindChildComponent` 包装、`FindElement` 或 `SetActive` 扩展。 |
| Widget 参数和回调 | 不引入 Widget 的 `UserData`、`UserDatas`、`OnBind`、`OnUnbind`。用 `SetData`、`Refresh` 和现有生命周期。保留原事件驱动模式，本轮不引入 MVVM。 |
| 批量列表与对象池 | 不增加数据集合形式的 `AdjustIconNum` 重载，不封装原生 `ListView`，不引入全局 Widget 池。 |
| 窗口策略 | 不增加框架遮罩枚举、自动遮罩、点击遮罩关闭逻辑或 `-1` 永久缓存。不改造重复打开时的等待策略，不加自动重试和专用失败弹窗。 |
| 资源与主题 | 不增加 UI 专属预加载 API。公共主题、基础字体不热更新，不按语言切换整套字体，本轮不开发额外换肤系统。 |
| 布局 | 不增加 `OnLayoutReady`，不延后首次 `OnRefresh`，不强制等待一帧。 |
| 工具 | 不增加 UXML 与脚本的自动移动、重命名或手动同步工具。不自动删除业务方法，不让构建检查改写工程。 |
| 暂缓 | UI 动画、淡入缩放等扩展由开发者后续按需实现。场景输入冲突检测、全局 `IsPointerOverUI` 和多点拦截封装暂缓。基础 UI 交互与空容器不挡点击仍需验证。 |

### 15.2 实施时优先验证的细节

以下属于实现与集成验证，不改变已选方案。

1. **模板提取。** 在当前 Unity 版本中验证嵌套 Template、USS 选择器、相对路径、图片引用和实例覆盖能往返保存，UI Builder 可继续编辑。重点检查占位隐藏不会传给实际实例。
2. **绑定与生成。** 验证父子同名的范围查询、脚本追加的安全性、同一事件的订阅和解绑、UXML 重新导入时避免循环生成。任何无法确定的绑定应明确报错。
3. **批量缩减。** 按第 6.3 节复核原方法对列表长度、移除与销毁的依赖，验证内部复用建议不会让调用方遍历到隐藏实例，也不会跨窗口错用。
4. **生命周期与加载。** 验证失败路径能通知等待者、归还资源引用、关闭部分创建的组件。验证 `UIDocument` 重新建立元素树时不会留下过期 Root 或事件绑定。
5. **真实构建。** 确认收集规则能正确打包 UXML 的嵌套依赖，检查主题资源与热更新包分界、裁剪和真机行为。旧包只有在相关引用清理并完成验证之后才算移除成功。

---

**交付口径**　这份文档是设计和验收依据。下一阶段的实现、生成器执行、资源提取、依赖移除、打包及真机验证均不属于本次文档整理。
