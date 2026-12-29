"""One endpoint, same screen ID, independent original and Studio clients."""
import importlib.util
from pathlib import Path
spec=importlib.util.spec_from_file_location("c",Path(__file__).with_name("circle.py"))
c=importlib.util.module_from_spec(spec)
spec.loader.exec_module(c)
dispatch = c.dispatch

def request(method, route, payload=None):
    code, result = dispatch(method, "/api/rooms/"+route, payload)
    assert code == 200, (route, code)
    return result

for area in ("zone_", "house_", "island_"):
    original = area+"1_2_3"
    studio = area+"xcs1_1_2_3"
    def screens():
        return request("POST",studio+"/circle",dict(peer="a"*32))["screens"]
    a = request("POST",original+"/tvs",dict(id="same",positionX=1))
    assert screens()==[]
    b = request("POST",studio+"/tvs",dict(id="same",positionX=2))
    assert screens()==[b]
    assert request("POST","batch/tvs",[studio])==[b]
    for key in (original,studio):
        request("POST",key+"/media",dict(ownerId="a",currentUrl="https://example.org/"+key))
    assert request("GET",original+"/media")["currentUrl"].endswith(original)
    request("DELETE",studio+"/tvs/same")
    assert screens()==[] and request("GET",original+"/tvs")==[a]
    assert request("GET",original+"/media")["currentUrl"].endswith(original)
print("PASS independent TV IDs, deletion, media and session screens in all area types")
