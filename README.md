# OpenSky

**OpenSky** 是一款为 **PICO Space Pro** 开发的免费 VR/MR 星空馆。抬头观察真实地点和时间下的星空，用视线与捏合寻找天体，也可以拖动时间，重访不同季节的夜空。

![OpenSky 中的夏季银河、星座与地平线](Docs/preview.png)

北京的夏季夜空。银河全景影像由 ESO/S. Brunier 提供，原图按 CC BY 4.0 发布。 [影像来源](https://www.eso.org/public/images/eso0932a/)

由 [Dis-Able](https://github.com/Dis-Able) 维护。项目自有代码及相关原创文档采用 [MIT 许可证](LICENSE)。

第三方代码、SDK、星表、影像和其他素材适用各自的许可。完整资源集包含采用 CC BY-NC-SA 4.0 的 DSS2 巡天切图。复制、修改或分发素材前请查阅[第三方来源与使用范围](THIRD_PARTY.md)和[逐图署名](Assets/Planetarium/Resources/SourceNotices.txt)。

## 安装与观星

在 GitHub 仓库的 **Releases** 页面下载 APK。在 PICO Space Pro 上安装后，先在「地点」核对城市与坐标。看向视野下方的罗盘，轻捏或用手柄扳机打开工具栏，菜单里有操作指南。

- 用 1×–4× 局部长焦寻找和细看天体，选择后可展开星旁信息卡。
- 在现代星座和中国传统星空之间切换，浏览太阳系、星团、星云与银河。
- 在 VR 地景或 MR 透视中观星，通过地理北、单星或双星校准对齐现场方向。

## 从源码运行

源码版本为 0.2.1，Android 版本码 6，目标为 PICO XR、ARM64 和 IL2CPP。开发包名为 `org.openskyplanetarium.app.dev`，正式包名为 `org.opensky.app`。

1. 准备 Git、Unity Hub 和 **Unity 6000.3.25f1**，安装该版本的 Android Build Support、SDK、NDK 和 OpenJDK。验证环境为 Windows。使用短路径解压整个工程，保留所有 `.meta` 文件。
2. 在 Unity Hub 中添加含 `Assets`、`Packages`、`ProjectSettings` 的目录。选择 Android 平台，首次导入需要访问 Unity 包注册表和 GitHub。PICO XR 从官方仓库的固定提交获取。也可以在该目录运行 `unity open . --build-target Android --until-ready --timeout 900`。
3. 打开 [PlanetariumPrototype 场景](Assets/Scenes/PlanetariumPrototype.unity)，点击 Play。在编辑器中按住鼠标右键转动视角，滚轮缩放，左键选择。编辑器可用手动坐标。眼动、手部、系统定位、空间锚点和真实透视需在设备上验证。
4. 在 Unity Test Runner 中运行下文的检查。若 PICO 首次导入重建项目设置，工程会在首次 Android 初始化时识别 SDK 的全关闭默认状态，恢复本项目所需的手部、眼动、透视和锚点开关。需要手动恢复时使用 `Tools → Planetarium → Restore PICO XR features`。
5. 安装到头显前，按 [Android 构建说明](ANDROID_BUILD.md)生成开发 APK。开发和正式应用采用不同包名，本地设置各自独立。

已包含全部运行时星表、字体、地景和本地影像。普通导入无需 Python、原始母图、开发者账号密钥或 AI 编辑器插件。首次解析依赖后，可离线使用本地星图。联网条件和定位回退详见[数据与联网行为](PRIVACY.md)。

## 观测操作

| 操作 | 方法 |
| --- | --- |
| 打开菜单 | 看向视野下方的罗盘，轻捏并松开，或用手柄扳机点选 |
| 选择与取消 | 注视约 1.5 秒出现准星，可提前轻点选择。点击信息卡展开详情，点空白取消 |
| 长焦 | 捏住向胸前拉近，向前推远，或上下推动手柄摇杆。已选目标锁定长焦中心 |
| 纯观星 | 一级菜单选择“隐藏UI”，首次短点恢复界面。隐藏期间仍可拖动缩放 |
| 时间 | 点击时间，拖动昼夜条。也可进入「设置 → 日期」用数字键输入，或逐项调节年、月、日、时、分。点“现在”恢复实时 |
| 地点与方向 | 地点页检查来源和坐标。面向地理北校准，或在实时模式下依次对准一颗或两颗已辨认的亮星、月球或行星 |
| 透视 | 透视星图覆盖现实环境，环境深度遮挡关闭。使用天体校准时会临时进入透视 |

天体校准允许高度 4°–80°。双星方位间隔至少 30°，两次北向解算相差超过 3° 时保留原结果。太阳已排除。地点与真北分别决定天空的几何位置和现场朝向。自动定位失败时可能沿用上次地点或默认北京，请先核对地点。

## 数据与精度

| 内容 | 这个快照提供的范围 |
| --- | --- |
| 恒星 | 8,920 颗主表恒星，另有 90,128 颗仅供长焦显示的暗星 |
| 太阳系 | 日、月及地球以外七颗行星的视位置、相位和角直径 |
| 星空文化 | 88 个现代星座，315 条传统星官图形和 3,053 条星名映射 |
| 深空 | 12,160 条目录记录，84 组本地影像，10 组有独立高清图，另可开启在线巡天 |
| 地点 | 7,421 条离线地点记录、时区边界、设备时区和 UTC |

时间范围为 1600–2500 年。恒星使用 J2000 目录方向和随时间变化的坐标变换，尚未逐星计算自行。观测海拔取零，折射、光污染、地景和部分影像亮度采用显示模型。长焦外围存在几何过渡，离线城市名称是近似参考。

## 工程地图

- [运行时入口](Assets/Planetarium/PlanetariumPrototype.cs)负责观测状态、输入和图层调度。[生命周期](Assets/Planetarium/PlanetariumPrototype.Lifecycle.cs)处理失焦、暂停、重入与释放。
- [天体投影](Assets/Planetarium/SkyObjects.cs)、[星表](Assets/Planetarium/SkyCatalogue.cs)、[巡天](Assets/Planetarium/HipsSurveyLayer.cs)和 [Shader 投影](Assets/Planetarium/SkyProjection.hlsl)共享长焦和天球坐标。
- [操作面板](Assets/Planetarium/ObservatoryPanel.cs)与同目录的 Observatory 系列文件管理界面、搜索和信息卡。
- [运行时资源](Assets/Planetarium/Resources/SourceNotices.txt)、[素材维护说明](Docs/DATA.md)、[贡献与验证](CONTRIBUTING.md)记录资源归属、生成顺序与验收方法。

## 运行回归检查

在 Unity Test Runner 的 EditMode 下运行 `PlanetariumRegressionTests` 和 `PlanetariumLifecycleTests`。后者进入 Play Mode 并反复加载观测场景，请先保存工作。CLI 命令见 [ANDROID_BUILD.md](ANDROID_BUILD.md)。

在 Python 3.10 或更高版本执行 `python Tools/VerifySource.py` 可核对本地快照。归档校验清单为 [SOURCE.sha256](SOURCE.sha256)。每次发布前重新验证真机输入、休眠唤醒和透视恢复。
