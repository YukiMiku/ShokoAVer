# ShokoAver

Windows x64 原生 C# / .NET 8 / WPF 媒体管理应用，整合 Anime 与 JAV 媒体库、身份匹配、元数据编辑和 Kodi NFO 工具。

## 编译

安装 Windows .NET 8 SDK。桌面应用与测试：

开发只需保留此仓库：`src` 为应用源码，`tests` 为回归测试，`tools` 为宿主与启动器，`third-party/Shoko` 为定制核心源码。素材、许可证和文档随仓库保留。编译产物统一放入 `artifacts`；旧发布包、测试资料库和个人配置不需要留在工作区。

```powershell
dotnet build src/ShokoAver.Desktop -c Release
dotnet run --project tests/ShokoAver.Tests -c Release
dotnet publish src/ShokoAver.Desktop -c Release -r win-x64 --self-contained false -o artifacts/desktop
```

宿主复用发布包 vendor/shoko 中的定制 Shoko 二进制接口，不能任意替换为官方不同版本。将对应发布包解压到 artifacts/release 后执行：

```powershell
dotnet publish tools/ShokoAver.Host -c Release -r win-x64 --self-contained false -p:DReferenceDirectory="$PWD/artifacts/release/vendor/shoko" -o artifacts/host
```

运行需要发布包的 vendor/shoko、bootstrap、assets 及运行库；仅编译桌面项目不会生成这些依赖。启动器编译见 tools/ShokoAver.Launcher/build.ps1。此源码包不含预配置账户或 API Key，请在应用中自行设置。

## 默认规则

分集标题默认优先 AniDB 日文。未手动指定的分集简介默认 TMDB 日语，缺失时英语，两者缺失留空；手写或明确指定来源的内容保留。TMDB 标题与简介候选仅展示中文、英语和日语。文件整理须预览确认，媒体库移除不等于磁盘删除。

## 许可证与发布边界

ShokoAver 自有代码采用根目录 MIT 许可证。Shoko、NuGet 依赖及其附属资源不因本项目 MIT 而改变许可证，见 THIRD-PARTY-NOTICES.md 和 licenses。

包含 third-party/Shoko 对应核心源码，沿用该目录 LICENSE，不适用根目录 MIT。历史恢复核验显示 21065 个方法标准化 IL 一致，见 docs/shoko-il-comparison.json；这不代表 PE 文件哈希完全相同。

从附带核心源码构建：

```powershell
dotnet publish third-party/Shoko/Shoko.Server/Shoko.Server.csproj -c Release -r win-x64 --self-contained false -o artifacts/shoko
dotnet publish tools/ShokoAver.Host -c Release -r win-x64 --self-contained false -p:DReferenceDirectory="$PWD/artifacts/shoko" -o artifacts/host
```

宿主默认也从 `artifacts/shoko` 读取核心构建结果；启动器默认输出到 `artifacts/launcher`。构建不依赖历史工作目录中的发布包或临时文件。

实际分发继续使用已验证的定制核心，重建结果不可未经验证覆盖正在使用的数据目录。个人资料库、密钥、日志、备份均不属于源码仓库。图片素材由项目提供，第三方依赖按原许可分发。

源码构建与验证结果、已知依赖风险见 docs/VALIDATION.md。

## 上游来源与致谢

- Shoko Server：https://github.com/ShokoAnime/ShokoServer ，本项目沿用私人定制分支而非当前官方版本。
- OpenAver：https://github.com/slive777/OpenAver ，JAV 工作流及行为参考；本产品模块以 C# 实现，不携带 Python 运行时。

保留上游版权与许可证；自有代码 MIT 不改变第三方许可。安全更新见 docs/VALIDATION.md。
