#!/bin/sh
set -eu
cd "$(dirname "$0")"
test "$(id -u)" = 0 || { echo 'Run with sudo sh install.sh'; exit 1; }
test -x /usr/bin/python3
test -d /run/systemd/system
/usr/bin/python3 -B test_circle.py
/usr/bin/python3 -B test_groups.py
if test -x /opt/xivcircle/venv/bin/python; then
    /opt/xivcircle/venv/bin/python -B test_hybrid.py
fi
if ! id xivcircle >/dev/null 2>&1; then
    useradd --system --home-dir /var/lib/xivcircle --no-create-home --shell /usr/sbin/nologin xivcircle
fi
install -d -m 755 /opt/xivcircle
install -m 644 circle_socket.py /opt/xivcircle/circle_socket.py
install -m 644 groups.py /opt/xivcircle/groups.py
install -m 644 circle.py /opt/xivcircle/circle.py
install -m 644 xivcircle.service /etc/systemd/system/xivcircle.service
if test -x /opt/xivcircle/venv/bin/python; then
    sed -i 's|^ExecStart=/usr/bin/python3 |ExecStart=/opt/xivcircle/venv/bin/python |' /etc/systemd/system/xivcircle.service
fi
systemctl daemon-reload
systemctl enable xivcircle
systemctl restart xivcircle
systemctl is-active xivcircle
