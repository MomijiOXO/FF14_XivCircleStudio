# XivCircle Studio 同看 0.3.3

基于 Sebane1/XivMediaPlayer 的独立修改版，适用于国服卫月 API 15、Windows x64 和 .NET 10。按 AGPL-3.0 提供源代码。客户端源码位于 src、up 和 core 目录，同看服务位于 server 目录。

## 安装

在卫月第三方插件仓库中添加以下地址，保存后搜索 XivCircle Studio 同看。已有此订阅的用户直接刷新。可与原版 XivMediaPlayer 同时启用。原版使用 /media，同看使用 /circle，即使服务器相同也分开保存屏幕和播放状态。请所有同看成员一起升级并重新放置屏幕，旧版共用的屏幕不会自动迁移或删除。

https://momijioxo.github.io/plugins/all

首次登录需从 GitHub 下载 CEF 和 LibVLC 依赖包（约 297 MiB），以及 FFmpeg、yt-dlp 等组件。等待下载完成后输入 /circle。无需预装原版插件。订阅用于安装和更新，播放服务器地址由用户自行填写。

同看默认不改动游戏背景音乐。自动静音可在播放器设置中开启，影响整个游戏。启用原版时，本地直播若无法通过 yt-dlp 解析，请使用直播直链，以免同时初始化两个内置浏览器。同看只读取自己插件目录下的 cookies.txt。

## 一起看视频

- 所有人输入 /circle，填写相同的完整地址（例如 https://你的域名:443），点「连接同看」。首次无预置服务器，之后记住上次输入的地址，加载时不会自动连接。不要混用「连接经典模式」，经典模式用于旧版播放协议，队列独立，不等待全员就绪。
- 站在同一地点，核对面板地点编号，室外跨网格可能不同。点「屏幕设置」或输入 /circle screen，在左侧点 + 屏幕，调整位置、旋转和大小并保存。室外屏幕默认启用，不需要关安全模式。
- 点「粘贴并排队」提交 HTTP(S) 视频。以服务器收到请求的顺序排队，已在列表或正在播放的同一链接会去重。进度、暂停、切换和队列操作对全员生效，音量和本机重同步只影响自己。
- 全员就绪后倒数 3 秒。若等待满 30 秒且有人就绪，已就绪的人先播，其余人加载完成后追进度。都未就绪时继续等待。链接在每台电脑独立解析和播放，服务端不转发视频。无法访问片源的朋友仍可能加载失败。
- 同步服务无账号及权限分级。知道地址并进入同一地点的人都能观看和控制，不能保证仅好友可见。请只连接可信服务器，勿将私密链接放入共享队列。

## 本地直播

- /circle → 本地直播 → 输入可访问的直播页面或 RTMP(S) 地址 → 本地播放。此操作会离开同步，朋友需要各自在本机打开同一直播源。各端缓冲时间可能不同。/circle video 切换浮窗，/circle settings 打开播放器设置。
- 不提供活动目录、横幅编辑或 Discord 登录。屏幕渲染器保留了与原版共享的底层数据结构。
 
## 开发与自建服务

server 目录仅供自建服务器，普通玩家无需运行。服务重启会清空内存状态，部署前请查看 server/README.md。源码中 up 和 core 为原版播放器及渲染适配，src/Plugin.cs 为同看控制器，src/Player.cs 为独立播放进程。原项目 https://github.com/Sebane1/XivMediaPlayer 。本版于 2026-12-29 修改了上述组件。构建需安装 .NET 10 SDK 和桌面运行库、卫月 API 15 以及 XivMediaPlayer 0.1.7.6 开发依赖和原版运行库，执行 .\build.ps1 后运行 .\Prepare-Studio.ps1。使用 Python 3 运行 test_pair.py 可验证两个本地播放器的等待、起播和暂停。
## 独立发布

[Releases](https://github.com/MomijiOXO/FF14_XivCircleStudio/releases) 提供卫月安装包。仅订阅同看插件可使用 https://raw.githubusercontent.com/MomijiOXO/FF14_XivCircleStudio/main/repo.json 。两个订阅地址任选其一。
