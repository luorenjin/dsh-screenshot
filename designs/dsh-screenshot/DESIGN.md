# dsh-screenshot 原生标注编辑器体验重设计 v1.0

方向：**居中底栏（Bottom Command Dock）**  
审查基线：UX-1.3 十项验收条 + 83 条规则（WCAG 2.1 AA，桌面端原生 WinForms 范围；移动端不适用，记录为 N/A）  
触发来源：用户实机反馈——操作栏落在窗口左上角；点击确认后 DSH 主窗口留在后台。用户明确偏好操作栏位于“正下方”。

## 1. 问题与目标

改版前（已实现但体验不合格）：

| 规则/问题 | 严重度 | 原实现 | 影响 |
|---|---|---|---|
| 空间层级 | S1 | 全屏编辑器把两行工具栏 Dock 在 `Top`，从左边缘排起 | 操作栏远离被截内容，像普通窗口工具栏；长时间截屏/全屏时 DSH/目标内容被压到下方 |
| 任务反馈 | S1 | 确认时先关闭编辑器再做 PNG/剪贴板/恢复窗口 | 编辑器关闭后 Helper 失去前台激活权，DSH 被留在后台；用户看不到附件结果 |
| 主操作识别 | S2 | 撤销/清空/另存/取消/确认与样式控件同一视觉权重，行宽固定 | 下一步点哪里不清晰，窄窗口/高 DPI 被裁剪 |

改版目标：

1. 被截画面是绝对主角，工具不占据内容上方，不再出现左上角工具栏。
2. 操作栏总在水平居中位置：小图/常规矩形区域**直接居中在图像正下方**；全屏或长图没有下方空间时，**底部居中浮在画布上**。
3. 确认/取消在关闭顶层编辑器前先恢复 DSH / 原应用前台，避免前台锁导致 DSH 留在后台。
4. 一屏内能分清：画什么 → 怎么调样式 → 历史/保存 → 取消还是确认。

## 2. 设计令牌（原生映射）

```css
:root {
  --ss-backdrop: #1C1E22;       /* 编辑器全屏底色 */
  --ss-stage: #202226;          /* 画布舞台 */
  --ss-surface: #21252C;        /* 底部命令浮层 */
  --ss-surface-border: #424A58; /* 浮层 1px 边框 */
  --ss-control: #343840;        /* 默认控件 */
  --ss-control-hover: #3E4552;  /* 控件悬停 */
  --ss-control-border: #545A63; /* 控件边框 */
  --ss-separator: #404856;
  --ss-primary-500: #2B7CD3;    /* 唯一主操作：确认 */
  --ss-primary-600: #246BBB;    /* 选中工具、主按钮 hover */
  --ss-primary-300: #58A6E8;    /* 选中/主操作描边 */
  --ss-text-primary: #E8EBF0;
  --ss-text-secondary: #AEB6C4;
}
```

- 颜色纪律：主蓝只用于“确认”主按钮和当前选中工具/粗细；其余中性灰。语义色不用于装饰。
- 圆角：命令浮层 14px（缩放系数随 DPI）；WinForms 原生按钮保持 1px 描边矩形，避免自绘不一致。
- 阴影：不叠加多层阴影；仅用浮层边框 + 背景层级区分海拔。
- 间距栅格：4px 基准（外距 10/14px，行内 2–8px，组间 1px 分隔线 + 14px 外边距）。
- 字体：`Microsoft YaHei UI` / `Segoe UI Symbol`；12–13px 控件文字（像素单位按窗口 DPI 缩放 1×–3×），字重仅 Regular/Bold；数字/尺寸状态使用固定宽度标签，避免抖动。

## 3. 布局骨架

```
┌──────────────────────────────────────────────────────────────┐
│                                                              │
│            被截画面：默认 1:1 居中；长图可缩放/滚动/平移       │
│                                                              │
│                  ┌──────────────────────────────────────┐    │
│   常规小图时 →    │  [工具组] │ [颜色] │ [粗细] │ [字号]  │    │
│   浮层正下方居中  │  [历史/保存] │ [取消] [✓确认] │ [状态] │    │
│                  └──────────────────────────────────────┘    │
└──────────────────────────────────────────────────────────────┘
全屏/长图无下方空间 → 同一浮层回退到窗口底部居中（离底 ≥24px，避开水平滚动条）
```

- 主命令浮层 `RoundedPanel` 不是 Dock，而是覆盖在画布上的兄弟层：不压缩画面高度；全屏截图仍保持 1:1 完整画面。
- 定位规则：目标中心 X = 图像可见区域中心（宽于视口时取视口中心），并夹在窗口左右 10px 内；Y 优先 `image.Bottom + 10px`，若放不下则 `窗口高 - 浮层高 - 24px`。
- 两行结构：
  - 第一行（创作）：**选择**（文字标签，只选取/移动已有文字或序号，不画箭头）、文字、矩形、椭圆、↗箭头、画笔、马赛克、模糊、序号 ｜ 8 个预设色 + 自定义 ｜ 细/中/粗 ｜ 字号 14–72。
  - 第二行（提交）：撤销、重做、清空 ｜ 另存为 PNG ｜ 取消、确认（主操作） ｜ 长图缩放：适合宽度/100%/−/+ ｜ 尺寸/缩放状态。
- 两行由 `CenteredFlowPanel` 自动换行并逐行居中，窄窗口不裁剪；状态栏过长时截断并保留完整 tooltip。

## 4. 交互与状态

| 元素 | 默认 | 悬停 | 激活/选中 | 禁用 | 焦点 |
|---|---|---|---|---|---|
| 工具按钮 | 中性控件底 + 边框 | 浅一档控件底 | 主蓝底 + 亮蓝边框 | 不适用（工具始终可选） | 原生焦点 + 工具提示；Tab 可达 |
| 颜色预设 | 色块 + 边框 | 原生悬停提示 | 白色描边 | 不适用 | Tab 可达，aria 由 tooltip 提供 |
| 粗细档 | 中性底 | 浅一档 | 主蓝底 | 不适用 | Tab 可达 |
| 撤销/重做/清空 | 中性底 | 浅一档 | — | 灰化（通过旁置状态/可撤销历史理解） | Tab 可达；不显示禁用 tooltip |
| 确认 | 主蓝底 + 亮蓝描边 + 加粗 | 主蓝 600 | 主蓝 700（原生按下） | 仅导出中不可能 | 默认可用；Enter 仅在画布焦点时编辑文字，避免误确认 |
| 取消 | 中性底 | 浅一档 | — | 不适用 | Tab 可达；Esc 同样触发 |
| 长图状态卡 | 独立圆角 Surface 卡 + 阶段圆点；当前主操作使用主蓝 | 浅一档 | 暂停后“继续滚动”成为主按钮 | 尚未捕获新内容时“结束并预览”禁用 | 按钮可 Tab；Space/Esc 全局捕获 |

反馈与恢复：

- 确认时先 `beforeConfirm` 恢复 DSH 主窗口（窗口若最小化先 `SW_RESTORE`；必要时临时 TopMost→NotTopMost + 线程输入附着），再关闭编辑器；随后编码/写剪贴板/交给 Client。
- 取消时先 `beforeCancel` 恢复触发前窗口，再关闭编辑器；不切到 DSH、不改剪贴板。
- 长截屏到达上限的提示在状态区展示并随结果以 `LONG_LIMIT_REACHED` warning 送达通知层；剪贴板失败不再显示“已复制”的互相矛盾文案。
- 状态栏默认只显示 `宽×高 · 缩放%`；快捷键放 tooltip，减少噪音。

## 5. 组件树（原生映射）

```text
AnnotationEditorForm (full monitor, borderless, topmost, backdrop #1C1E22)
├─ EditorCanvas (Dock=Fill; stage #202226; image/text/annotations preview)
└─ RoundedPanel "commandDock" (floating sibling; surface #21252C; radius 14)
   ├─ CenteredFlowPanel row1
   │  ├─ 9 × tool Button (icon glyph + tooltip)
   │  ├─ Separator
   │  ├─ Label 颜色 + 8 × swatch + custom Button
   │  ├─ Separator
   │  ├─ Label 粗细 + 3 × width Button
   │  ├─ Separator
   │  └─ Label 字号 + NumericUpDown
   └─ CenteredFlowPanel row2
      ├─ Undo / Redo / Clear
      ├─ Separator / Save as PNG / Separator
      ├─ Cancel / Confirm (primary)
      ├─ [long only] Separator / Fit width / 100% / − / +
      └─ status Label (size · zoom; warning/notice override)
```

## 6. 权衡与反向约束

- **全屏/长图时浮层会遮挡画布底部一小部分**：这是为保持 1:1 全屏完整可见与“底部居中”偏好付出的代价；可通过滚动/平移看见，且工具栏不进入导出图片。
- 不做：渐变、玻璃拟态、emoji 当图标、无信息装饰、复杂入场动画、悬浮动效、侧边工具轨、顶部横条。
- 长截屏专用的自动滚动状态卡保持为独立浮层，不并入标注编辑器浮层；两处使用同一色板与圆角语言。

## 7. G4 自审与证据

- 自动化证据（`--layout-selftest`，已实测）：
  - 600×400 图 / 1200×800 窗口：`imageBottom=600`，`dock={X=60,Y=610,Width=1080,Height=98}` → 正下方居中。
  - 1200×800 全屏图 / 同尺寸窗口：`dock={X=60,Y=678,Width=1080,Height=98}` → 底部居中、离底 24px。
  - 700px 窄窗：`row1Height=72`、`dock={X=10,Y=540,Width=680,Height=162}` → 控件换行并保持居中不溢出。
  - 确认回调在编辑器关闭前调用：`beforeCalled=True visibleDuring=True confirmed=True`。
- 自动化证据（`--focus-selftest`，已实测）：编辑器为前台时恢复目标窗口成功；目标最小化且被第三窗口覆盖时，恢复并置前成功。
- 证据限制：CUA 访问 DSH 窗口仍未获授权，无法提供重设计后的真实截屏；颜色对比度与视觉观感需用户在当前桌面复核。99% 透明测试窗口不能替代真实 DSH 画面。
- 评分（源码/布局自动化轴）：层级 9/10、间距一致 9/10、主次明确 9/10、状态与恢复 9/10、可实施性 9/10；视觉轴待真机确认。

## 8. 全局通知规格（第三轮反馈补充）

- 定位：`fixed; top:56px; right:16px`（避开 Electron 原生标题栏控制按钮），宽 `min(400px, 100vw - 32px)`，不阻塞背景指针。
- 卡片：中性 `--dsw-alias-bg-overlay` 圆角 12px + `--dsw-alias-border-l1` 1px 边框；不使用红色左侧强调条。左侧 20px 语义图标（success/warning/error/info 只染图标色），中间标题（13px semibold）+ 可选说明（12px secondary），右侧 26px 可见关闭按钮（SVG ×，hover 有底色和边框，tooltip/aria-label 本地化）。
- 生命周期：success/info 自动消失（5s/7s）；warning/error 保持到用户关闭。
- 文案原则：只显示本地化的人话标题 + 可执行指引；不显示稳定错误码、内部英文消息或堆栈作为正文。例如“图片已复制到剪贴板” + “未找到可用的输入区，请打开一个对话在输入框按 Ctrl+V 粘贴，或重新截屏。”
- 无障碍：每个通知单一 `role=alert`（error）或 `role=status`（其它），移除重复 live-region；关闭按钮键盘可达且可见。

## 9. 长截屏体验重设计 v1.1（2026-12-18）

方向：**受控的滚动采集（Ready → Manual / Scrolling → Generating）**。审查触发：用户反馈长截屏 UI/UE 体验差；审查结论是自动化过程不可见、不可控、不可预期，而不是单纯配色问题。v1.2 新增用户明确要求的手动上下滚动补齐，与自动向下滚动并存。

### 9.1 交互状态机

| 阶段 | 标题 / 说明 | 主操作 | 次操作 | 退出 |
|---|---|---|---|---|
| 准备 Preparing | “选择滚动方式” + 选区宽×高 | 手动滚动（推荐；Enter/Space/点击，主蓝） | 自动向下滚动；第三按钮重新框选 | 取消（第四按钮/Esc，不丢结果） |
| 滚动 Scrolling | “正在向下滚动” + `已捕获 N 屏 · 约 X px` | 暂停（Space，主蓝） | 结束并预览（捕获过新内容后可用） | 取消（Esc；已有内容时二次确认） |
| 暂停 Paused | “已暂停 · 页面保持不动”，阶段点为警示黄 | 继续滚动（Space，主蓝） | 结束并预览 | 取消 |
| 手动 Manual | “手动滚动中 · 上下滚动鼠标补齐” + `已补齐 N 屏 · 约 X px` | 完成并预览（主蓝，始终可用） | — | 取消（如已补齐内容则二次确认） |
| 生成 Generating | “已到达页面底部，正在生成预览…” / “正在生成长图…” / “已达单次上限，正在生成预览…” + 共 N 屏、像素 | 无按钮，输入被吞掉，卡片收紧为 54px 高 | — | 仅 Host cancel |
| 异常 Error | 就地恢复卡：“未检测到页面滚动”/“长图生成失败” + 一句可执行指引 | 重新框选（Enter/点击，主蓝） | — | 取消（Esc） |
| 取消确认 ConfirmCancel | “放弃本次长截屏？” + 已捕获 N 屏说明 | 继续截取（Enter/Esc，主蓝，安全默认） | — | 放弃截屏（危险红） |

- 取消只在已经捕获新内容且未处于错误恢复时要求确认；准备阶段或错误卡直接取消。
- 确认取消前自动暂停 worker；选择继续时恢复进入确认前的状态（滚动中会恢复滚动，已暂停则保持暂停）。
- 重新框选复用同一个 captureId / Host 会话：关闭状态卡、等待桌面重绘、重新冻结屏幕并打开选区遮罩，不重复上报 captureStarted。
- 错误卡不再弹阻塞式 MessageBox，不展示内部错误码；原始错误只留在诊断/测试记录中。
- 手动模式不注入轮询输入、不移动光标；用户滚轮向上时把新顶部条带前置，向下时把新底部条带追加，回滚已捕获区域不重复。约 95ms 采样一次；方向改由滚轮方向校准+内容置信度硬门槛，无法确认的帧不追加并显示内联歧义提示继续监听（v1.4，见第 11 节）。手动模式约 5 分钟上限，Space 放行给目标窗口，只全局拦 Esc。
- 手动模式启动前若状态卡与选区相交且系统不支持 `WDA_EXCLUDEFROMCAPTURE`，直接显示“选区铺满屏幕，无法安全手动补齐”恢复卡，要求重选略小区域或返回改用自动模式；不采样带控制条的帧。

### 9.2 视觉与布局

- 卡片圆角 14px、`UiPalette.Surface` 底、`SurfaceBorder` 1px 描边，标题 14px 粗体、元信息 12.5px、按钮高 36px（均按 DPI 缩放），主按钮主蓝加粗，危险按钮仅用于“放弃截屏”。
- 宽度 720px（按 DPI），两行布局：第一行状态圆点 + 标题 + 右对齐进度；第二行按钮水平居中、宽度由文字测量、不换行。
- 位置按优先级尝试：选区下方 → 上方 → 右侧 → 左侧，全部居中/夹在显示器边界内。只有选区覆盖到显示器没有外部空间时才贴边放在显示器顶部居中；此时尝试 `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` 让卡片可见但不进入截图帧。旧系统不支持时才回退到隐藏/显示。
- 捕获帧不包含状态卡，不需要在正常选区下隐藏卡片；重叠检测只在无法排除时触发旧回退路径。
- 阶段圆点：准备/滚动主蓝，暂停警示黄，到底成功绿，生成中/上限按语义用蓝/黄。无复杂动画。

### 9.3 键盘、自动到底与进度

- 状态卡显示期间安装 `WH_KEYBOARD_LL` 钩子并在 Dispose 时卸载：Space 在滚动/暂停间切换（准备阶段为开始）；Esc 请求取消/在确认卡中等同继续截取；按下重复事件被吞掉，避免把空格发给目标应用。
- 自动到底从“连续 2 帧无变化”改为连续 3 次稳定无新内容：每次无变化后依次等待约 340ms、460ms、580ms 的渐进宽限，给懒加载与平滑滚动渲染时间；触发后进入可见的“已到达页面底部，正在生成预览…”状态。
- 点击“结束并预览”立即显示“正在生成长图…”，worker 在 compose 后至少让生成态可见约 450ms 再打开编辑器。
- 进度格式：`已捕获 N 屏 · 约 X px`（N = 初始首屏 + 成功拼接的 framesAdded）。安全上限只在真正触发时通过结果 warning 与客户端通知说明，不再长期显示在控制条上。

### 9.4 长图结果页（P1）

- 右侧 `LongNavigator` 缩略导航：宽 78px（DPI 缩放），按图片比例生成一次缩略图；蓝色阴影窗口表示当前视口，可点击/拖动映射到 `offsetY`；键盘支持 ↑/↓、PageUp/PageDown、Home/End；滚轮在导航上滚动画布。Tab 可达，AccessibleRole=Slider，获得焦点时主蓝描边。
- 底栏避让：长图模式下 `LayoutAndPositionDock` 将 `formH - dockTop + gap` 作为 canvas 底部保留区；`EditorCanvas.UpdateLayout` 用可用视口高度计算 `maxOffsetY`，滑到底时图像底边位于 dock 上方 10px，最后一段内容不再被命令栏盖住。vbar 的 LargeChange/最大值同步使用可用高度。
- 状态区：长图无警告时显示 `长图 W×H · zoom%`，tooltip 提示 Ctrl+滚轮缩放、Home/End、撤销与 Esc；存在 `LONG_LIMIT_REACHED` 或超长分片预告时用警示黄显示，warning 不再因首次标注而消失。tooltip 保留完整文案与保存目录。
- 超长预告：在打开编辑器前根据 `ImageLimits` 估算分片数（忽略字节压缩的尺寸下界，使用“约/预计”措辞）。普通超长显示“确认后保存完整原图，并分约 N 张添加”；不可分片或超过每消息上限时提示可能只能保存原图。保存目录放入 tooltip；实际分片仍由 `TryCreateSlices` 按最终编码字节决定。
- Ctrl+滚轮缩放以鼠标位置为锚点；按钮缩放保留原行为。`Home/End` 在画布焦点时跳到长图首尾。

### 9.5 自动化证据与边界

- `--layout-selftest` 新增：长图导航位于底栏上方、超长预告文本与目录 tooltip、滚到底时 imageBottom=640 < dockTop=650、滚动卡全部阶段（含选择手动/自动、手动完成）的标题/按钮/回调/键盘路径/全局钩子/确认与恢复、全屏选区回退贴边。
- `--selftest` 新增手动双向拼接：向上 prepend、向下 append、回滚不重复，以及 blank frame 与 lost-overlap 的区分（`FramesDiffer`）。

## 10. 长截屏实时预览 v1.3

触发：用户反馈“需要一边滚动一边实时预览，方便判断是否截取完整”。

目标：在采集期间持续显示**已经拼接出来的完整长图**，而不是只显示高度数字；不抢焦点、不打断滚轮/键盘操作、不污染截图结果。

### 10.1 浮层与视觉

- 独立顶层窗 `LongPreviewForm`，360×580px（DPI 缩放），圆角 14px、Surface 底、SurfaceBorder 描边，与状态卡和编辑器同一套色板；`ShowWithoutActivation=true` + `WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW`，不激活、不抢焦点。
- 顶部左侧标题“实时预览”，右侧小字“蓝框为当前视口”；内容区 Stage 底。预览图像保持比例 fit 到内容区（高或宽触界），居中显示；内容区为空时显示“等待拼接画面…”。
- 当前视口以半透明主蓝填充 + PrimaryBorder 描边覆盖在缩略图上；它映射真实累计视口位置，随滚动/自动推进移动。初帧时框覆盖整图，随着向上/向下补齐逐步缩小并移动。
- 预览缩略图上限 640×1040，只在小位图上绘制所有条带（按源 Y 边界一次映射，避免每帧 Compose 全尺寸位图）；每次新增条带/初始化后生成，更新时替换并释放旧位图。

### 10.2 位置与防污染

- 优先放在选区外：右侧→左侧（与选区顶对齐、夹在屏幕内）→选区下方→上方→角落；所有候选都必须避开状态卡且完全位于当前显示器。无外部空间时选择内部角落，由 `WDA_EXCLUDEFROMCAPTURE` 保证预览不进入截取画面。
- `LongPreviewForm.ExcludedFromCapture` 在 `OnHandleCreated` 立即检查；若预览与选区相交且系统不支持排除，则本次采集不显示预览（`PreviewUnavailable`），不让预览遮挡或进入截图帧。当前环境实测 `ExcludedFromCapture=true`。
- 预览生命周期仅在采集开始（手动/自动）后出现；准备选择方式时不出现，生成中保留；取消、错误、重新框选或 `FinishLongSuccess` 时立即关闭。取消/错误/成功后的迟到预览位图在 UI 入口检查 `session==s && State=="long" && !CancelRequested` 后 Dispose，不创建迟到窗口。
- 预览窗不拦截鼠标/键盘事件（非激活），滚动和按键仍交给目标应用。

### 10.3 自动化证据

- `--selftest`：`auto_preview_builder_bounded_and_viewport_tracked`（92×160，ViewportTop=TotalHeight−FrameHeight）、`manual_preview_builder_bounded_and_viewport_tracked`（90×200，ViewportTop=360）通过。
- `--layout-selftest`：`long_live_preview_placed_outside_and_renders` 通过：预览 `{X=1210,Y=180,Width=360,Height=580}` 位于选区右侧且避开状态卡，DrawToBitmap 成功；本机实测 `ExcludedFromCapture=true`。
- 实际截图预览窗体已用真实 876×3217 长图在 96 DPI 下渲染检查：全图缩略与蓝色视口框正常。

## 11. 手动反向滚动去重 v1.4

触发：用户实测长图手动模式，向上回滚时仍继续向下追加，要求“先判断是否已经出现过，已经出现的部分不要追加”。

### 11.1 根因事实

- `ManualLongAccumulator.AddFrame` 原逻辑先尝试 `EstimateShift(prev→cur)` 作为向下候选，只要正就优先采用。真实 876×3217 长图切帧复测：向上从 y=1000 回到 y=800 时，向下候选=70（误）、向上候选=200（真）；y=800→600 向下=55（误）、向上=200（真）。因为页面重复文本/留白导致错误方向也满足匹配阈值，所以走了向下追加。实测还用 `AnalyzeShift` 打印置信度：真实位移 `match=1.000, mean≈0`，误匹配约 `match=0.87–0.92, mean=8–14`，所以可以用置信度区分。

### 11.2 规则（已与用户确认）

- 使用**滚轮方向 + 内容匹配**：监听滚轮消息作为方向提示；首次无歧义匹配时自动校准“滚轮 delta 符号 ↔ 视口方向”，兼容自然滚动/反转滚轮。校准后滚轮方向是硬门槛；无滚轮信号的触控板间隙、键盘 PageUp/Down、拖动滚动条等用双向内容匹配兜底。
- 反向滚动回已捕获区域：**不追加**，只移动 `viewTop`（预览蓝框同步移动）；优先相邻重叠连续性，之后用整张已拼图做全历史定位校验。
- 往上越过初始选区顶部：只有确实首次出现的新内容才 **prepend** 到顶部。动态变化/动画/懒加载若只发生在已捕获区域：**只读不改写**，不算新内容。
- 相同版式的新内容：优先相邻连续性和方向证明是新区域；不能只因“像素像旧内容”就拒绝。
- 无法确认（方向无可靠匹配、双向置信度不足、历史也找不到、重复版式多解）：**不追加、内联提示、继续监听**；恢复可对齐位置后自动收起提示。
- 歧义期间仍允许“完成并预览”，但只交付最后确认结果，并在编辑器/通知警告有未确认内容被跳过（warning code `LONG_UNCONFIRMED_SKIPPED`）。
- 仅改手动模式；自动向下滚动保持原逻辑。

### 11.3 实现要点

- `WheelInputWatcher`（`native/WheelInputWatcher.cs`）：手动模式期间 `WH_MOUSE_LL` 只观察、永不吞事件；记录最近滚轮 delta 符号和 tick（约 900ms 新鲜窗口），结束/取消/错误/重新框选时在 `CloseLongPreview`→`CloseWheelWatcher` 中释放。
- `ManualLongWorker`：首次有滚轮信号且无歧义匹配时校准 `wheelMap = direction * wheelSign`；之后 `directionHint = wheelSign * wheelMap` 传给 `AddFrame(current,hint,out dir)`。歧义时只切换状态卡标题（`ShowManual(progress,true)`：警示黄阶段点、“内容相似，本次未追加”），保持监听，回到确认帧自动恢复普通标题；`acc.LastViewportChanged` 为 true（包括无新增的纯回看）也会刷新预览。
- `ManualLongAccumulator`：`AnalyzeShift` 提供 match/mean 置信度（`Quality = Match − Mean/100`）；方向门控、置信阈值、相邻连续性范围记账、`TryLocateInHistory` 懒建 `Compose()` 快照并按 `FrameMatcher.FindBestVerticalOffset` 全图采样定位（阈值 match≥0.94/mean≤8）。歧义帧保存 `lastAmbiguousFrame` 并短路重复计算；`previousFrame` 保留上一次确认帧用于恢复。`HasUnconfirmedSkipped` 粘滞至结束；`LastFrameAmbiguous`、`LastViewportChanged` 供 Worker 使用。
- 只有方向可靠连续地延伸边界才追加；若候选视口已落入 `[minTop,maxBottom]` 只更新 `viewTop` 并返回 `added=0`。越界新增条带仍受 64M 像素/65,000px 安全上限约束。
- 结束警告：`CaptureSession.WarningCode` 区分 `LONG_LIMIT_REACHED` 与 `LONG_UNCONFIRMED_SKIPPED`；Client `buildSuccessNotice` 对后者追加 `notice.success.unconfirmedSkipped` 文案；编辑器状态栏同样带初始 warning。

### 11.4 自动化证据

- Native `--selftest`：32+ 项通过。新增 `manual_history_locator_recognizes_already_captured_jump`（随机图案整图定位回旧位置 viewTop=-180，total 不变）、`manual_reverse_direction_gate_prevents_false_down_append`（period-200 重复版式：向下两次+100，反向 hint -1 得 dir=-1、added=0、viewTop 退 100），原有向上隔离/向下追加/滚动去重/歧义检测均保留。
- `--layout-selftest`：新增 `wheel_direction_watcher_installs_and_releases`；`long_controls_states_callbacks_and_escape_paths` 新增 manualAmbiguity 状态检查。
- 用户真实图 876×3217 的临时切帧探针验证：hint=-1 的 1000→800→600→400→200 全部 `dir=-1 added=0 total=1400`，viewTop 由800→0；hint=-1 200→100→0 才各 prepend 100；无 hint 质量回退 400→600→400→200 方向正确；无重叠跳回400 经历史定位 `dir=0 added=0 viewTop=200 LastViewportChanged=true`，不追加。
- 真实鼠标/键盘体验与视觉对比度仍需在桌面会话中复核；无 CUA 授权时不得把自动化状态检查等同于完整真机验收。
