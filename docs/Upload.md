# Snow Brush 1.1.3 · 打包和发布

社区作品为 [Snow Brush | 雪地笔刷](https://mods.paradoxplaza.com/mods/174342/Windows)，Mod ID 为 `174342`。源码及手动安装包位于 [GitHub](https://github.com/zilianli/SnowBrush)。

| 文件 | 用途 |
| --- | --- |
| `SnowBrush/` | 游戏运行目录。主 DLL、三个原生库和 `Icons/SnowBrush.svg`。 |
| `docs/Listing.txt` | 网页发布用的中英文文案、更新说明与 AI 使用说明。 |
| `Properties/Thumbnail.jpg` | 1254 × 1254 中英双语封面，基于作者原图增加中文标题「雪地笔刷」。 |
| `Properties/PublishConfiguration.xml` | 官方发布工具配置，含社区作品 ID、版本、GitHub 链接和披露文本。 |

## 维护者发布

1. 更新工程和发布配置中的版本号、说明及更新记录，运行 README 中的构建、测试和打包命令。
2. 核对 `dist/SHA256SUMS.txt`，解压 `UploadKit.zip` 到一个空目录。该资料包仅供发布者使用。玩家安装和 GitHub Release 使用独立的 `Content.zip`。
3. 在解压出的目录下检查 `Properties/PublishConfiguration.xml` 的作品 ID、封面和披露内容。以下命令会向已存在的作品提交新版本，仅在确认发布时运行。

```powershell
$env:DOTNET_ROLL_FORWARD = "Major"
& $env:CSII_MODPUBLISHERPATH NewVersion ".\Properties\PublishConfiguration.xml" -c ".\SnowBrush"
```

发布完成后，用未登录窗口确认条目可见，并核对封面、版本、源码链接和下载包。不要为已有作品重复执行首发命令。

## English

The Content ZIP is the player download. The UploadKit ZIP contains the content folder, publisher configuration, cover and listing for maintainers. The configuration targets the existing Paradox Mods entry `174342`. Use the official publisher from the extracted kit directory to submit a new version. Check public visibility and download integrity after publishing.
