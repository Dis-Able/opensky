# Android APK 构建

工程使用 Unity 6000.3.25f1、PICO XR、ARM64 和 IL2CPP。入口场景为 `Assets/Scenes/PlanetariumPrototype.unity`。最低 Android API 为 29，目标 API 为 36。

| 用途 | 包名 | 当前版本名 | 签名 |
| --- | --- | --- | --- |
| 开发 | `org.openskyplanetarium.app.dev` | `0.2.1-dev` | Unity 默认调试签名 |
| 发布 | `org.opensky.app` | `0.2.1` | 指定的发布密钥 |

头显中，正式版显示为 **OpenSky**，开发版显示为 **OpenSky Dev**。开发版沿用原包名，同一个调试证书签出的新版可覆盖已安装的开发版。正式版与开发版可以同时安装。

两个入口使用 `ProjectSettings/ProjectSettings.asset` 的版本和 Android 版本号，当前 `versionCode` 为 `4`。每次发新版时递增 `versionCode`，按产品版本更新 `bundleVersion`。同一发布渠道的后续 APK 继续使用同一个包名和签名证书。旧 `com.example.myunityapp` 安装包使用另一应用身份，其本地设置不会自动迁移。

构建结束会恢复项目设置。如果构建进程被中断，下次打开项目或运行构建入口会从 `Library` 内的恢复记录还原临时覆盖项。恢复记录没有密码。

## 构建前回归

在打开此项目的 Unity 编辑器中保存改动，退出播放模式。从项目目录运行下面的命令。第一组检查时区、星图、输入、目录与发布配置，第二组进入播放模式，重复加载星空场景并检查前后台恢复、组件启停和隐藏界面返回。

```powershell
unity command test run --project-path . -- --mode editor --filter-type Category --filter Planetarium
unity command test run --project-path . -- --mode editor --filter-type Category --filter PlanetariumLifecycle --async-tests
unity command test status --project-path . -- --detail failures
```

第二组在切换播放模式时会重载程序集。等编辑器恢复连接后，再查询状态直到完成。核对每组都有用例执行且失败数为零。真机验收另查系统权限弹窗、摘戴、休眠和透视恢复。

## 打包

构建处理器在 PICO XR 写入清单后移除无用的 `WRITE_SETTINGS` 和旧外部存储标记。正式构建校验包名、版本和常见调试密钥标识，最终仍要比对成品签名证书指纹。

从项目目录执行。批处理前先保存并关闭打开此项目的 Unity 编辑器。

```powershell
unity build . --target Android --execute-method Planetarium.Editor.PlanetariumAndroidBuild.BuildDevelopmentApk --android-export-type apk --output Builds/Android/planetarium-development.apk --log-file Builds/Android/development.log
```

发布构建从当前进程或 CI 的密钥管理器读取以下环境变量。`PLANETARIUM_ANDROID_KEYSTORE` 接受绝对路径，或相对于 Unity 项目根目录的路径。

| 环境变量 | 用途 |
| --- | --- |
| `PLANETARIUM_ANDROID_KEYSTORE` | 发布密钥库文件路径 |
| `PLANETARIUM_ANDROID_KEYSTORE_PASSWORD` | 密钥库密码 |
| `PLANETARIUM_ANDROID_KEY_ALIAS` | 发布密钥别名 |
| `PLANETARIUM_ANDROID_KEY_PASSWORD` | 发布密钥密码 |

```powershell
unity build . --target Android --execute-method Planetarium.Editor.PlanetariumAndroidBuild.BuildReleaseApk --android-export-type apk --output Builds/Android/planetarium-release.apk --log-file Builds/Android/release.log
```

`BuildApk` 是原有发布入口的兼容名称。`BuildOpenXrApk` 和 `BuildQuestApk` 仍使用同一套发布签名与版本规则，并在构建后恢复原有 XR Loader。正式提交前可用 Android SDK 的 `aapt dump badging` 核对包名和版本，用 `apksigner verify --print-certs` 核对证书。
