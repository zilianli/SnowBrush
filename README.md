# Snow Brush · 雪地笔刷

<img align="right" src="Properties/Thumbnail.jpg" width="220" alt="Snow Brush" />

在《都市：天际线 II》的任何季节为城市局部铺雪。给山坡刷一条雪带，在林间留出草地，或单独为一排屋顶添雪。笔刷只改变画面，天气、交通、除雪服务和地形高度仍由游戏模拟。

Paint snow in any season in Cities: Skylines II. Cover a hillside, leave a green clearing in a forest or dust a row of rooftops. Weather, traffic, snow removal and terrain height stay under the control of the game simulation.

**1.1.0 · Cities: Skylines II 1.7.x · Tested on Windows 1.7.0f1**

[Paradox Mods 订阅 / Subscribe](https://mods.paradoxplaza.com/mods/174342/Windows) · [手动安装 / Download ZIP](https://github.com/zilianli/SnowBrush/releases/download/v1.1.0/SnowBrush-1.1.0-Content.zip) · [English guide](#english) · [反馈 / Issues](https://github.com/zilianli/SnowBrush/issues)

<br clear="right" />

## 安装

可在 [Paradox Mods](https://mods.paradoxplaza.com/mods/174342/Windows) 订阅并加入启用的播放集。手动安装时先退出游戏，下载上方的 `Content.zip`，将压缩包中的文件解压到以下文件夹。主文件应为 `SnowBrush\SnowBrush.dll`，请保留 `Icons` 子目录。

```text
%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Mods\SnowBrush
```

本地版和社区订阅版只启用一份。升级或停用前，先把城市另存一份。

## 使用

![覆雪地块图标预览](docs/SnowBrush-icon.png)

1. 在 **景观 → 地形工具** 中选择带蓝色雪花的覆雪地块。若其他模组合并了工具栏，可在雪刷设置中将它移到表面地皮栏。
2. 使用原版形状、粗细、强度和旋转控件。按住左键堆积雪层，暂停时也可以操作。快速拖动小笔刷时可能出现间隔，放慢速度或调大笔刷能让雪带更均匀。
3. 右键优先擦掉手绘雪。**允许右键隐藏自然积雪** 默认开启。擦净后继续右键，或直接右键涂抹裸地，会留下遮罩，隐藏未来的自然降雪。只想擦掉手绘雪时可先关闭此项。关闭选项会保留已有遮罩。
4. 左键重涂可减弱遮罩。在设置中确认 **清除所有涂抹的雪** 会移除本城全部手绘雪和遮罩，此操作无法撤销。

### 道路、建筑和存档

- 建筑周边地皮与停车场覆盖默认开启。道路和出入口默认关闭，需先开启地皮覆盖。积雪外观不影响路况。
- 屋顶效果受物件采样点和材质影响。大型屋顶可能整片变化，部分材质会出现边缘偏移。
- 雪层和遮罩随城市保存。当前写入格式为 v3，可读取 v1 至 v3。停用模组后，请勿覆盖唯一存档。其他地形和天气模组可能使用同一显示纹理。

## English

### Install

Subscribe on [Paradox Mods](https://mods.paradoxplaza.com/mods/174342/Windows) and add the mod to your active playset. For a manual install, exit the game and extract the [Content ZIP](https://github.com/zilianli/SnowBrush/releases/download/v1.1.0/SnowBrush-1.1.0-Content.zip) to the folder shown above. Keep the `Icons` directory next to `SnowBrush.dll`. Enable only one copy of the mod. Back up your city before upgrading or removing it.

### Paint and erase

- Open **Landscaping → Terrain** and choose the snowy tile with a blue snowflake. You can move the tool to Surfaces in Options.
- Hold the left mouse button to build up snow, even while paused. Use the regular brush controls. Slow down or increase the brush size if gaps appear.
- Right-click to erase painted snow. By default, brushing bare ground with the right mouse button also masks future natural snow. Disable natural snow removal to avoid adding masks. Existing masks remain until you repaint or clear the layer.
- **Clear All Painted Snow** permanently removes all brush snow and masks from the current city after confirmation.
- Lot coverage starts on. Road and driveway coverage starts off and requires lot coverage. Large roofs may change all at once. Some materials show partial coverage or slight offsets.

The brush layer is saved with each city. Version 1.1.0 reads formats v1 through v3 and writes v3. To keep your work, avoid saving over your only copy with the mod disabled.

## 构建和测试 · Build and test

需 Windows、游戏官方模组工具链和 .NET 8 SDK。The build stages files in `dist/SnowBrush` and leaves the installed mod alone.

```powershell
$env:DOTNET_ROLL_FORWARD = "Major"
dotnet build .\SnowBrush.csproj -c Release
dotnet run --project .\Tests\Regression.csproj -c Release
.\Package.ps1
```

[打包说明 · Packaging](docs/Upload.md) · [发布记录 · Releases](https://github.com/zilianli/SnowBrush/releases)

AI assisted with code review, implementation, testing, the toolbar icon, translations and release text. The mod author supplied the cover image. No generative service is used at runtime.
