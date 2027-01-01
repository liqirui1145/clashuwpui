# ClashUwpUI 项目铁律（用户设定，永久有效）

## UI 美化硬规矩（违反任意一条 = 整个美化不做）

1. **统一成 UWP 视觉风格**：无论如何，ClashUwpUI 的任何自定义美化都必须统一成 Windows 原生 UWP 视觉风格——标准 UWP 控件（NavigationView / Button / ToggleSwitch / TextBox / ComboBox / ContentDialog / Flyout / ScrollViewer 等）、系统主题资源（`SystemControl*`、`SystemAccentColor*`）、Segoe UI 字体与字号层级、UWP 间距与动效；同时适配跟随系统 / 浅色 / 深色 / 高对比度 / 减弱动画。做成杂烩风格就不做。
2. **所有元素、所有框一律 90° 直角**：任何元素、任何框都必须 90° 直角——`CornerRadius = 0`，没有圆角、没有胶囊形、没有半圆。按钮、输入框、下拉框、卡片、弹窗/ContentDialog、菜单/Flyout、开关轨道与滑块、滚动条、标签、徽章、遮罩层等全部一样。做不到就不做。

**例外（用户 2027-01-01 后续明确指定，优先于上面第 2 条的“全部”表述）**：
- **单选圆点（RadioButton）** 使用 Windows 原生圆形指示器。
- **开关拉杆（ToggleSwitch）** 使用 Windows 原生胶囊轨道与圆形滑块（用户附图所指的“拉杆”）。
- 其余所有元素/框体（按钮、输入框、下拉框、卡片、弹窗、菜单、标签、遮罩层、滚动条、滑块等）仍必须 90° 直角；`SquareCornerService` 对 ToggleSwitch/RadioButton 整棵子树跳过清零，其余照旧清零。

补充执行要求：
- 若某个美化方案无法同时满足这两条，直接放弃该方案，不要用"降级版/折中版"交付。
- 直角由全局样式资源 + 现有 `Services/SquareCornerService.cs` 共同保证；新增或改 UI 时不得引入任何 >0 的 `CornerRadius`、`RadiusX/RadiusY`（Rectangle）、圆形模板或圆形图标底衬。原有 UWP 控件自带的圆角要在样式里覆盖成 0（含 ToggleSwitch 轨道/滑块、Flyout/ContentDialog/ComboBox 弹出层、滚动条等）。
- 颜色只能用系统主题资源或由主题资源派生的语义色，不硬编码花哨色值；自定义选项（背景图、强调色、卡片密度、每节点备注/标记色等）只是对 UWP 主题参数的有限调节，不是另起一套皮肤。
- 每次 UI 改动都要在浅色、深色、高对比度三种情况下自查：有没有圆角、有没有非 UWP 控件、有没有破坏可读性。

## 其他可持续沿用的约定
- 界面文案与回复都用简体中文；交付说明要完整，不要只给摘要。
- 版本号必须递增（同版本重装 `Install.ps1` 会清数据）；改完 `dist/Install.ps1` 必须保持 UTF-8 BOM。
- README 保持"人话但翔实"，改动同步更新。
- 节点巡检告警用真正的 Windows 系统 Toast（1.10.4 起），不要自绘 Win32 弹窗。
