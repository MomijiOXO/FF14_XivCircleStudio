# XivCircle 同步服务 v3

Ubuntu + Python 3.9 以上。执行 python3 -B test_circle.py 和 python3 -B test_session.py，确认通过后在准备好的服务器上运行 sudo sh install.sh。脚本创建 xivcircle 系统用户，安装并重启同名 systemd 服务。升级前请备份已有 /opt/xivcircle/circle.py 和服务文件。重启清空内存中的所有状态。

仅监听 127.0.0.1:17826，公网请在已有 HTTPS 反向代理上转发 /api/rooms/ 并保留完整路径。设置 256KB 请求限制、限流、关闭请求体日志。公开区中任何可访问此接口的人都能操作该位置的队列和屏幕。无需帐号。客户端生成的随机 peer 仅用于心跳和统计就绪数。

HTTP 轮询模式下，插件每隔约 350 至 850 毫秒向 /api/rooms/{地点}/circle 提交一次 POST。状态由一次完整响应返回。seq 用于丢弃前一条视频的延迟指令，event 用于去重。每个地点最多 48 个在线端和 100 条待播。所有人就绪或等待满 30 秒且至少一人就绪时，单人立即开播，多人倒数 1 秒。所有人都未就绪时继续等待。HTTP 端 8 秒无心跳移出在线统计。会话 10 分钟无活动后在后续访问时回收。

v1 的 /tvs、/media 和批量接口保留。两版共享屏幕坐标，播放状态与队列各自独立。v1 接口不参与就绪同步。

## WebSocket 与 HTTP 混合同步

可选依赖为 websockets 15.0.1。为 systemd 服务使用的 Python 环境安装依赖。Ubuntu 可用以下命令建立专用环境，需已安装 python3-venv。部署前备份数据库和原服务，先在源码 server 目录内运行测试。

```sh
sudo python3 -m venv /opt/xivcircle/venv
sudo /opt/xivcircle/venv/bin/python -m pip install websockets==15.0.1
/opt/xivcircle/venv/bin/python -B test_hybrid.py
sudo sh install.sh
```

安装脚本发现上述环境时会先跑混合测试，再让服务使用该解释器。主进程同时监听回环地址的 HTTP 17826 和 WebSocket 17827。可用 --ws-port 0 关闭长连接。两种协议使用同一进程的内存状态，不可分开启动两个实例。没有依赖时继续使用 HTTP。

在同一 HTTPS 站点增加下列 Nginx 路由，保留原有 /api/rooms/ 路由。先用 nginx -t 验证再重载。无需对公网开放 17827。

```nginx
location ^~ /api/rooms/ws/ {
    proxy_pass http://127.0.0.1:17827;
    proxy_http_version 1.1;
    proxy_set_header Upgrade $http_upgrade;
    proxy_set_header Connection "upgrade";
    proxy_set_header X-Circle-Key $http_x_circle_key;
    proxy_read_timeout 75s;
    proxy_send_timeout 75s;
    proxy_buffering off;
}
```

首次 HTTP 响应声明能力。长连接发送播放操作和就绪消息，收到变更通知后重新鉴权并读取快照。正常播放最长 15 秒校准一次，加载时最长 3 秒检查一次。长连接观众记录通常保留 23 秒，等待期间刷新后保留 8 秒。断线回退 HTTP，约 30 秒后尝试重连。屏幕保存与小组管理仍走 HTTP。

新版客户端按当前分类、地点和距离统计观众。距屏幕中心 50 个游戏单位内加入，超过 53 个单位才离开，浮窗打开时仍参与。解析失败退出等待。旧客户端未上报观看状态，仍按会话在线人数统计。至少一人就绪后，有播放权限的成员可以提前开播。迟到的客户端按原时间轴追赶。旧服务端不支持提前播放。

小组需要同时部署 circle.py 和 groups.py。反向代理保留 X-Circle-Key 请求头，禁止记录凭据和请求正文。通过 HTTPS 访问 /api/rooms/groups，私有同步按小组及地点隔离。升级前停服备份工作目录 /var/lib/xivcircle 下的 groups.sqlite3 及关联文件，服务用户需可写。重启后小组、成员、权限和组内屏幕仍在，公开屏幕和播放队列属于内存状态。运行 python3 -B test_groups.py 检查隔离和权限。
