import sys, pathlib
sys.path.insert(0, str(pathlib.Path(__file__).parent))
from circle import dispatch
for path in ("/api/rooms/zone_lab/venue","/api/rooms/zone_lab/banners","/api/events"):
    for method in ("GET","POST","DELETE"):
        assert dispatch(method,path,{})[0]==404
print("PASS viewing-only endpoints")

