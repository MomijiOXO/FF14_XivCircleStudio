# XivCircle 同步服务 v3

Ubuntu + Python 3.9 以上。执行 python3 -B test_circle.py 和 python3 -B test_session.py，确认通过后在准备好的服务器上运行 sudo sh install.sh。脚本创建 xivcircle 系统用户，安装并重启同名 systemd 服务。升级前请备份已有 /opt/xivcircle/circle.py 和服务文件。重启清空内存中的所有状态。

仅监听 127.0.0.1:17826，公网请在已有 HTTPS 反向代理上转发 /api/rooms/ 并保留完整路径。设置 256KB 请求限制、限流、关闭请求体日志。公开区中任何可访问此接口的人都能操作该位置的队列和屏幕。无需帐号。客户端生成的随机 peer 仅用于心跳和统计就绪数。

插件每隔约 350 至 850 毫秒向 /api/rooms/{地点}/circle 提交一次 POST。状态由一次完整响应返回。seq 用于丢弃前一条视频的延迟指令，event 用于去重。每个地点最多 48 个在线端和 100 条待播。所有人就绪或等待满 30 秒且至少一人就绪时，单人立即开播，多人倒数 1 秒。所有人都未就绪时继续等待。8 秒无心跳移出在线统计。会话 10 分钟无活动后在后续访问时回收。

v1 的 /tvs、/media 和批量接口保留。两版共享屏幕坐标，播放状态与队列各自独立。v1 接口不参与就绪同步。

小组需要同时部署 circle.py 和 groups.py。反向代理保留 X-Circle-Key 请求头，禁止记录凭据和请求正文。通过 HTTPS 访问 /api/rooms/groups，私有同步按小组及地点隔离。升级前停服备份工作目录 /var/lib/xivcircle 下的 groups.sqlite3 及关联文件，服务用户需可写。重启后小组、成员、权限和组内屏幕仍在，公开屏幕和播放队列属于内存状态。运行 python3 -B test_groups.py 检查隔离和权限。
