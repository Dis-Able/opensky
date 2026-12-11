# 天文数据与资源维护

工程直接读取已生成的星表、贴图、地平线、时区和字体。打开场景、跑测试、构建 Android 应用都不需要重新生产这些文件。原始高分辨率母图和下载工作区单独保管。各图来源和许可证见 [SourceNotices](../Assets/Planetarium/Resources/SourceNotices.txt)。

## 重新准备数据

以下命令从仓库根目录运行，输入目录以本地 `SourceAssets/` 为例。建议先在独立副本中生成，再比较差异。Python 3.10+，核心星表只用标准库。图像工具还会用到 NumPy、Pillow 和 OpenEXR 3.3+，时区使用 Shapely，字形使用 FontTools，拼音工具使用 pypinyin 0.55。原始工具链未完整保留所有小版本，源码快照的可重现边界是随附的已生成文件。

### 星表与名称

1. 以 [HYG v4.0](https://github.com/astronexus/HYG-Database/tree/main/hyg/CURRENT) 的 gzip CSV 和 [Stellarium v25.4](https://github.com/Stellarium/stellarium/tree/v25.4/skycultures) 的 modern_iau 目录为输入。主表顺序会改变连线及照片消重索引，必须一起更新。
2. 取 [OpenNGC 固定版本](https://github.com/mattiaverga/OpenNGC/tree/be3cd6c5498806a2fbb2f7e0452ef802dbb02be0) 的主表和增补表生成深空目录。中国星空转换同时依赖此目录。
3. 传统星空使用同一 Stellarium 版本的 chinese 数据。IC 1318、个别双星分量和 HYG 缺项的来源见生成脚本注释和素材清单。

```sh
python Tools/GenerateStarCatalog.py SourceAssets/hygdata_v40.csv.gz SourceAssets/modern_iau/index.json Assets/Planetarium/Resources
python Tools/GenerateFaintStarCatalogue.py SourceAssets/hygdata_v40.csv.gz Assets/Planetarium/Resources/HygBrightStars.txt Assets/Planetarium/Resources/HygFaintStars.bytes
python Tools/PrepareDeepSkyCatalogue.py SourceAssets/NGC.csv SourceAssets/addendum.csv Assets/Planetarium/Resources/DeepSky/OpenNgcCatalogue.txt
python Tools/GenerateChineseSkyCulture.py SourceAssets/chinese/index.json SourceAssets/hygdata_v40.csv.gz Assets/Planetarium/Resources
python Tools/GenerateSkyPinyin.py
```

### 图片与配准

- 当前 84 个图幅分别有一张 `<code>Preview.jpg`。10 个图幅另有 `<code>.jpg`。投影参数见 `PlateAvm.txt`，曝光、颜色和星团参数见 `PlateAppearance.txt`，重叠亮星表见 `PlateStarMatches.txt`。运行时映射见 `DeepSkyTargets.cs`。
- `PrepareObservatoryMedia.py` 和 `PrepareAstronomyImages.py` 是早期素材导入工具，后者会重写配准表和银河。只在临时目录运行这两项。维护单个已配准图幅时使用 `PrepareCalibratedPlates.py` 的 `--plates`，随后用 `AnalyzePlateAppearance.py` 计算显示参数。
- 46 组 DSS2 图幅来自 CDS HiPS2FITS，投影为 ICRS TAN。坐标、尺度和方向以已提交的 `PlateAvm.txt` 为准。8 张 DSS2 高清图的编号是 IC2177、M24、NGC6231、IC1396、NGC7000、IC1805、IC1318、IC4604。另两张高清图为 M31、EagleOmega。替换高分辨率图时必须保持参考坐标和图幅一致。
- 银河以 [ESO eso0932a](https://www.eso.org/public/images/eso0932a/) 为基础，使用 `PrepareMilkyWay.py` 进行重采样和亮星抑制。地景使用 `PrepareLowLandscapes.py` 处理 Sunflowers 与 Evening Road 01。每份地平线有 2,048 个按方位排列的弧度样本。

### 时区、地名与字体

- `PrepareObservationZones.py` 参数按顺序为 Timezone Boundary Builder 2026d 的完整历史边界 ZIP、CLDR 的 windowsZones.xml、CLDR 的 common/bcp47/timezone.xml 和输出 ObservationZones.bytes。文件使用小端整数、精度为十万分之一度的坐标以及 IANA 和 Windows 标识。时区规则取自宿主系统。
- `ObservationCities.txt` 是随附的离线快照，取自 Natural Earth v5.1.2 与 GeoNames。按纬度升序存储，以制表符分隔纬度、经度与中文地名，坐标保留四位小数。原始人工名称归并步骤未完全自动化，更新时要校验排序、距离和字符覆盖。
- 先更新目录与城市表，再运行 `python Tools/SubsetObservationFont.py SourceAssets/NotoSansSC.ttf Assets/Planetarium`。使用 Unity 菜单 `Tools → Planetarium → Rebuild SDF Fonts` 烘焙字库。保存现有资源 GUID。Noto、Liberation Sans 的 OFL 声明需与派生字体一起保留。
- 更新后检查 1× 和 4× 的仙女座、猎户座、加利福尼亚星云及银河边缘，再运行回归测试和源码核验。
