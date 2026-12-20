# Windows 11 任务栏与 Bottom

## 操作

默认开启更多菜单中的 Native Taskbar（原生任务栏）。按减号进入 Bottom，左右拖动任务栏图标排序。点击图标展开或收起控制面板，点击面板右上角的展开按钮恢复原尺寸

把鼠标停在图标上方，移到白色卡片。点卡片播放或暂停，向上拖出歌词，右键恢复。直接右键任务栏图标仍由 Windows 显示系统菜单

关闭 Native Taskbar 后再按减号，可直接在大封面上点按、上拉或右键。这个模式会接管指针，如需调整系统图标顺序，请先退出 Bottom

## 项目参考

| 项目 | 实现 | 对唱片架的启发 |
| --- | --- | --- |
| [TaskbarPlayer 子窗口](https://github.com/RDirven/TaskbarPlayer/blob/638880a496cee5965bcf2f7c84727e63162cb39d/TaskbarWidget.cs#L100-L135) 与 [位置读取](https://github.com/RDirven/TaskbarPlayer/blob/638880a496cee5965bcf2f7c84727e63162cb39d/TaskbarProbe.cs#L19-L45) | 在任务栏内创建子窗口，用 UI Automation 批量读取按钮 | 子窗口可以接收自定义手势，但需要自行处理位置。唱片架采用批量读取，保留 Explorer 原生按钮接收横向拖动 |
| [Barline](https://github.com/madeitdisfar/Barline/blob/237a6b5e1ae6a14e9dda1aefa4f116d83dfd46e8/src/Barline/Shell/OverlayWindow.xaml.cs#L98-L124) | 在窗口仍可见且置顶时防止被任务栏遮住 | 大封面模式检查实际命中的窗口，必要时无焦点地恢复层级 |
| [TaskbarTunes](https://github.com/ClaudioPenta/TaskbarTunes/blob/a1ab67e025b263acf9f1783f9cd96d845e74bb23/Services/TaskbarPositioner.cs) | 区分主副屏任务栏，使用物理像素定位 | 按显示器查找对应按钮，换算面板坐标时只应用一次缩放 |
| [TrafficMonitor](https://github.com/zhongyang219/TrafficMonitor/blob/930f17533d6098989ebad62f210aa97d75ef174b/TrafficMonitor/Win11TaskbarDlg.cpp#L5-L84) | 处理不同对齐方式与小组件区域 | 不猜图标所在的固定位置，优先读取唱片架自身按钮的边界 |

## 兼容性

图标位置、右键菜单和排序由 Windows 控制。未固定时，唱片架使用独立的应用标识并直接更新窗口图标，关闭应用后图标消失。若想试用此模式，右键任务栏里的 Self Coverflow 并选择取消固定，重新打开唱片架后按减号

固定快捷方式可能让 Windows 一直显示原来的图标。检测到本程序的固定快捷方式时，唱片架在任务栏内创建一个鼠标可穿透的子窗口，只绘制自己的封面。退出 Bottom 时会销毁子窗口，不修改固定快捷方式

单独的歌词面板和悬浮卡片仍由唱片架绘制。找不到本程序对应的底部任务栏按钮时，临时退回工作区内的封面。连续三次定位失败后才切换，避免拖动途中闪烁

## 悬停预览

当鼠标停在原生封面上且没有按下按键时，唱片架会重新核对这个任务栏按钮的位置，然后给任务栏发送鼠标离开通知，让系统结束预览倒计时。白色卡片使用单独的计时器。按下鼠标、离开按钮或者退出 Bottom 后，这项处理停止

Windows 11 的部分版本使用名为 `TaskbarExtendedUIFlyout` 的全屏 XAML 窗口承载任务栏缩略图。为处理从相邻图标移入时已经排队的预览，唱片架在悬停期间订阅任务栏线程的窗口显示事件。它会核对窗口可见区域、进程、线程和鼠标所在的按钮，只收起覆盖当前封面卡片的系统预览。系统的全局预览设置不变

实机复测时，在播放和暂停状态下分别悬停三秒。确认能看到白色卡片，移入卡片后可以上拉歌词，然后检查相邻应用的预览和唱片架的右键菜单。自动测试使用模拟的播放电平和窗口样本，无法代替不同 Windows 版本上的实机复测

验证时运行 Windows 版本并传入 `--verify-ui --bottom-check`，查看对应用户目录中的 `bottom-check.json`。其中 `passThrough` 检查原生图标是否被窗口挡住，`pull` 检查悬浮卡片上拉，`quiet` 检查拖动过程中是否发起播放。系统实际排序还需单独验证
