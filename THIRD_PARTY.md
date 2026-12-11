# 来源与许可边界

项目根目录的 [MIT 许可证](LICENSE) 适用于 Dis-Able 有权授权的项目自有代码和相关原创文档。下列第三方组件和素材适用各自的许可。原始许可、署名和变更记录随相应材料保留。打包的 [SourceNotices.txt](Assets/Planetarium/Resources/SourceNotices.txt) 提供逐图原链接、作者、加工说明与许可，应用中可打开“显示 → 素材与鸣谢”，有独立照片的目标也可从详情页进入“影像来源”。

## 项目代码与依赖

| 内容 | 来源、许可和边界 |
| --- | --- |
| 观测程序 | 自有 C#、着色器、编辑器工具和 Python 脚本采用 [MIT](LICENSE)。作者、论文、来源链接、第三方记录和嵌入脚本的少量参考坐标保留其原始归属。 |
| Astronomy.cs | Don Cross，Astronomy Engine [v2.1.19](https://github.com/cosinekitty/astronomy/tree/v2.1.19/source/csharp)。与该版本上游 C# 文件对照，统一行尾和首尾空白后相同。保留[原 MIT 声明](Assets/Planetarium/AstronomyEngine-LICENSE.txt)。 |
| Unity | 使用方自行取得适用的 Unity 引擎授权。项目带有 XR Interaction Toolkit 3.4.0 的 XR Origin 及引用资源、TextMesh Pro 必要资源。保留 [Unity Companion License](Licenses/Unity-Companion.txt)、[XRI 声明](Licenses/Unity-XRI.md)、[XRI 第三方声明](Licenses/Unity-XRI-Third-Party.md)和 [uGUI 声明](Licenses/Unity-uGUI.md)。[官方条款](https://unity.com/legal/licenses/unity-companion-license) |
| PICO XR | [官方 SDK](https://github.com/Pico-Developer/PICO-Unity-SDK/tree/a4010e79840d27b66e1dc564784217f7a1ea6654/XR) 6.3.2 由 UPM 获取，适用 [PICO 条款](https://github.com/Pico-Developer/PICO-Unity-SDK/blob/a4010e79840d27b66e1dc564784217f7a1ea6654/XR/LICENSE.md)。本快照包含本项目设置和组件引用，排除 SDK 包、二进制和自动生成的调试预制体。 |
| 其他 Unity 包 | 以 [manifest.json](Packages/manifest.json) 和 [packages-lock.json](Packages/packages-lock.json) 为准。包缓存不会进入源码归档。发布二进制时应另核对实际包含的 SDK、库及随附通知。 |

## 数据和素材

以下相对资源路径基于 `Assets/Planetarium/Resources`。

| 范围 | 来源和处理 | 分发条件 |
| --- | --- | --- |
| HygBrightStars、HygFaintStars | David Nash，[HYG v4.0](https://github.com/astronexus/HYG-Database/tree/main/hyg/CURRENT)。抽取、过滤、转码 | [CC BY-SA 4.0](Assets/Planetarium/Resources/DeepSky/OpenNGC-CC-BY-SA-4.0.txt) |
| ModernIauLines、ConstellationNames、ChineseSkyCulture | Stellarium v25.4 的[现代星座](https://github.com/Stellarium/stellarium/blob/v25.4/skycultures/modern_iau/description.md)和[中国传统星空](https://github.com/Stellarium/stellarium/blob/v25.4/skycultures/chinese/description.md)。转为线段、名称和天球方向。作者与少量额外坐标来源详见随附清单 | CC BY-SA 4.0。使用这两组数据本身无需将自有应用程序改为 Stellarium 的代码许可 |
| DeepSky/OpenNgcCatalogue、SkyPinyin | [OpenNGC](https://github.com/mattiaverga/OpenNGC/tree/be3cd6c5498806a2fbb2f7e0452ef802dbb02be0) 由 Mattia Verga 提供，筛选、坐标转换、编号规范化，IC 1318 补用 SIMBAD 坐标。拼音键由项目使用 pypinyin 根据名称生成 | 目录和派生名称数据按 CC BY-SA 4.0 处理 |
| DeepSky 中 46 张 DSS2 预览、8 张额外详细图及其在线图层 | STScI、CDS、NASA/IPAC IRSA。采用 CDS HiPS2FITS 裁图与 TAN 定位，调整采样、压缩和显示色调。每张路径见 [SourceNotices](Assets/Planetarium/Resources/SourceNotices.txt) | [CC BY-NC-SA 4.0](Licenses/CC-BY-NC-SA-4.0.txt)。保留[原底片权利说明](https://archive.stsci.edu/publishing/data-use#dss-copyright-holders)。关闭在线图层后本地切图仍然存在 |
| 另外 38 组深空影像、银河和太阳系贴图 | [ESO](https://www.eso.org/public/outreach/copyright/)、[ESA/Hubble](https://esahubble.org/copyright/)、NOIRLab 的 AstroPix 对象页、[Solar System Scope](https://www.solarsystemscope.com/textures/)。经过配准、重采样或渲染处理 | 按发布页标注的 [CC BY 4.0](Licenses/CC-BY-4.0.txt) 和个别署名要求保留完整作者信息。M13、M31、M46/M47 的发布图也有 DSS2 署名，涉及其他用途需复核底片范围 |
| PlateAvm、PlateAppearance、PlateStarMatches | 分别记录投影、显示参数和亮星匹配。按图幅编号对应上面的各类影像及 HYG | 随对应行保留源数据与影像条款。完整混合数据集按非商用场景使用 |
| ObservationZones | [Timezone Boundary Builder 2026d](https://github.com/evansiroky/timezone-boundary-builder/releases/tag/2026d) 与 © OpenStreetMap contributors，简化量化后的边界。Windows 别名源于 Unicode CLDR | 边界数据库按 [ODbL 1.0](Licenses/ODbL-1.0.txt) 提供。转换脚本和机器可读的数据随仓库提供。别名保留 [Unicode License v3](Licenses/Unicode-3.0.txt) |
| ObservationCities | [Natural Earth](https://www.naturalearthdata.com/about/terms-of-use/) 地点与 [GeoNames](https://www.geonames.org/export/) 城市记录，中文名称整理、坐标取整 | Natural Earth 公有领域，GeoNames CC BY 4.0 |
| 三个编辑器 TTF 子集、三个 SDF 图集、Liberation Sans | [Noto Sans SC](https://github.com/google/fonts/tree/main/ofl/notosanssc) 经过字重实例化和子集化。另有 TMP 默认字体 | [项目字体 OFL](Assets/Planetarium/ObservationFont-OFL.txt) 及 [Liberation Sans OFL](Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt)，遵守保留字体名条款 |
| 四套地景和地平线轮廓 | [Poly Haven](https://polyhaven.com/license)，重采样、去天幕、提取轮廓 | [CC0 1.0](Licenses/CC0-1.0.txt) |
| 三段已有背景录音 | [Cosmic Navigation](https://opengameart.org/content/cosmic-navigation)、[Outer Space Loop](https://opengameart.org/content/outer-space-loop)、[Gates to Infinity](https://opengameart.org/content/gates-to-infinity)，项目中为已做电平处理的 Vorbis 文件 | 三个原发布页面均标示 CC0 1.0，完整作者名见随附清单 |

## 再分发时

保留第三方许可与来源，在派生素材中说明修改。自有代码的授权范围和整套应用的分发条件应分开核对。以本仓库现有素材制作分发包时，需遵守 DSS2 非商用及相同方式共享条件。拟用于商业用途时，逐项复核本地预览、详细图、关联数据、网络图层和外部服务，另行取得必要授权或使用有合适授权的替代数据。

本次检查依据本地文件、上游许可和发布页。它涵盖当前源码候选包，未验证未来商店提交包的二进制依赖或第三方服务合同。
