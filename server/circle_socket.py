"""Optional WebSocket transport. All state and permissions stay in circle.dispatch."""
import asyncio
import json
import threading
from urllib.parse import unquote
from concurrent.futures import Future
from websockets.asyncio.server import serve
from websockets.exceptions import ConnectionClosed


class Hub:
    def __init__(self, dispatch, lock, port):
        self.dispatch, self.lock = dispatch, lock
        self.clients = {}
        self.start = Future()
        threading.Thread(target=self.run, args=(port,), daemon=True).start()
        self.port = self.start.result(timeout=5)

    def run(self, port):
        try:
            asyncio.run(self.listen(port))
        except Exception as exc:
            if not self.start.done():
                self.start.set_exception(exc)
            else:
                raise

    async def listen(self, port):
        self.loop = asyncio.get_running_loop()
        async with serve(self.handle, "127.0.0.1", port, origins=[None],
                         compression=None, max_size=16384, max_queue=8,
                         ping_interval=5, ping_timeout=8, close_timeout=2) as server:
            self.start.set_result(server.sockets[0].getsockname()[1])
            await server.serve_forever()

    def changed(self, key):
        # Capture sender on the dispatch thread. Legacy HTTP has no sender.
        sender = getattr(self, "sender", None)
        self.loop.call_soon_threadsafe(self.notify, key, sender, False)

    def group(self, group):
        self.loop.call_soon_threadsafe(self.notify, group, None, True)

    def notify(self, key, sender, group):
        for ws, (room, wake) in self.clients.items():
            if group:
                if isinstance(room, tuple) and room[0] == key:
                    wake.set()
            elif room == key and ws != sender:
                wake.set()

    async def signal(self, ws, wake):
        while True:
            await wake.wait()
            await asyncio.sleep(.025)
            wake.clear()
            # Never broadcast another user's snapshot, notes or permissions.
            await asyncio.wait_for(ws.send("changed"), 3)

    async def handle(self, ws):
        path = ws.request.path
        prefix = "/api/rooms/ws/"
        if not path.startswith(prefix) or "?" in path:
            return
        tail = path[len(prefix):]
        parts = unquote(tail).split("/")
        if parts[-1] != "circle":
            return
        if len(parts) == 2:
            room = parts[0]
        elif len(parts) == 4 and parts[0] == "groups":
            room = (parts[1], parts[2])
        else:
            return
        token = ws.request.headers.get("X-Circle-Key", "")
        wake = asyncio.Event()
        task = asyncio.create_task(self.signal(ws, wake))
        try:
            while True:
                raw = await asyncio.wait_for(ws.recv(), 35)
                data = json.loads(raw)
                if not isinstance(data, dict):
                    return
                with self.lock:
                    self.sender = ws
                    try:
                        code, state = self.dispatch("POST", "/api/rooms/"+tail, data, token, socket=True)
                    finally:
                        self.sender = None
                    if code == 200:
                        self.clients[ws] = room, wake
                await asyncio.wait_for(ws.send(json.dumps([code, state], allow_nan=False)), 4)
                if code != 200:
                    return
        except (ValueError, RecursionError, ConnectionClosed, asyncio.TimeoutError):
            pass
        finally:
            self.clients.pop(ws, None)
            task.cancel()
            await asyncio.gather(task, return_exceptions=True)
