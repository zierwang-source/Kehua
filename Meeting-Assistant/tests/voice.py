# Use only against the Fixture test build. Sends the chosen WAV to Qwen.
import websocket,os,json,time
from urllib.parse import urlsplit
u=os.environ['MEETING_TEST_URL']
ws=websocket.create_connection(u.replace('http:','ws:')+'voice',origin='http://'+urlsplit(u).netloc,timeout=22)
ws.send(json.dumps(dict(mode='system')))
start=time.monotonic();partial=False
try:
 while True:
  v=json.loads(ws.recv())
  print(json.dumps(dict(seconds=round(time.monotonic()-start,2),**v),ensure_ascii=False),flush=True)
  if v['type']=='caption':
   if v['final']:
    assert partial and v['text']
    if '谈' in v['text']:break
   partial=True
finally:
 ws.close(timeout=1)

