# 趴趴小狗 · PapaPup

一个免费、开源的 Windows 桌宠。可以导入人物、动物、植物或其他主体的照片，让它在桌面陪你打字。

![自带的小狗](dog.png)

## 下载和使用

到 [Releases](../../releases) 找到 Windows x64 安装包。支持 Windows 10 22H2 和 Windows 11 的 x64 电脑。安装后从桌面或开始菜单启动，也可以从 Windows 设置中卸载。

- 点击小狗的头可以摸它。打字时它会抬前爪，趴着时尾巴会摇。
- 点自带小狗嘴边的棉签，它会吐掉棉签、叫两声，过一会儿再叼回来。右键菜单里可以关闭叫声。
- 右键桌宠或托盘图标，选择「从照片制作桌宠」，打开 PNG、JPG 或 BMP。导入页会预览主体，按透明轮廓和照片比例自动适配动作。透明 PNG 可直接使用，普通照片会尝试根据边缘颜色去除背景。复杂背景可手动圈选，也可保留整张照片。
- 选择通用律动、人物轻轻点头、动物起伏或植物随风摆动，点击「生成并使用」即可，无需标记。打字和触摸会触发额外动作。
- 可多次导入同一张照片尝试不同风格，用「切换桌宠」选择收藏。动物可在「调整当前桌宠的动作」中额外标记眼睛、爪子、尾巴和嘴角。

## 本机数据与键盘动画

导入的素材副本、动作标记和偏好保存在本机的 %LOCALAPPDATA%\PapaPup，不会上传。键盘联动默认开启，使用 Windows 按键事件触发抬爪，运行时临时区分按住和松开以处理按键重复，不显示、保存或发送输入内容。可从右键菜单关闭键盘联动。

软件可以独立使用。启用可选的 KuroCat 联动时，小狗从本机的 KuroCat OBS 浏览器源接收动画事件，无需连接外部服务器。

## 从源码构建

在 Windows 上准备 NSIS 3.08 或以上版本。构建脚本使用系统 .NET Framework 提供的 C# 编译器。

    New-Item -ItemType Directory -Force ./dist
    pwsh -File ./build.ps1 -MakeNsis "C:\Program Files (x86)\NSIS\makensis.exe" -OutputDirectory ./dist

安装包生成在 dist 目录。仓库的 Windows 构建工作流也会生成安装包和 SHA-256 校验文件。构建产物先保存在 Actions 中，发布页会标注安装包的代码签名状态。

## 许可证和来源

- 本项目原创部分采用 [MIT 许可证](LICENSE)。
- Windows 键盘事件处理参考 [KuroCat v5.1.3](https://github.com/qianyiai/KuroCat/tree/v5.1.3)，并兼容其 OBS 浏览器源接口。上游的 [MIT 版权与许可](KuroCat-LICENSE.txt) 在仓库及安装包中随附。
- 叫声来自 pauliuw 的 [Dog sounds](https://opengameart.org/content/dog-sounds)，采用 CC0 1.0，使用其中两段叫声剪辑混合。
