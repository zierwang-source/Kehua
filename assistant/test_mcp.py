# /// script
# dependencies = ["mcp>=1.12,<2"]
# ///
import sqlite3,json,asyncio,os,sys,subprocess,tempfile,uuid
from pathlib import Path
from datetime import date,timedelta
from mcp import ClientSession,StdioServerParameters
from mcp.client.stdio import stdio_client
async def main():
 root=Path(__file__).resolve().parent
 key="KehuaTest"+uuid.uuid4().hex
 with tempfile.TemporaryDirectory() as d:
  for i in range(2):
   proc=subprocess.Popen([os.environ.get("KEHUA_TEST_EXE",str(root/"可划.exe")),"--sandbox",d,key])
   try:
    await asyncio.sleep(1)
    assert proc.poll() is None,Path(d,"error.txt").read_text()
    cfg=StdioServerParameters(command=sys.executable,args=[str(root/"可划MCP.py")],env={"KEHUA_PIPE":key,**os.environ})
    async with stdio_client(cfg) as (reader,writer):
     async with ClientSession(reader,writer) as session:
      await session.initialize()
      async def call(name,**kw):
       r=await session.call_tool(name,kw)
       assert not r.isError,r.content
       return r.structuredContent or __import__("json").loads(r.content[0].text)
      assert {t.name for t in (await session.list_tools()).tools}=={"tasks","add_tasks"}
      future=(date.today()+timedelta(days=7)).isoformat()
      today=date.today().isoformat()
      args=dict(start=today,end=today)
      if not i:
       assert len((await call("tasks",**args))["tasks"])==5
       items=[dict(name="MCP test"),dict(name="weekly",start=future,repeat="每周",clock="15:00",finish="16:00",alarm="14:50")]
       assert (await session.call_tool("add_tasks",dict(items=items,confirmed=False))).isError
       assert (await call("add_tasks",items=items,confirmed=True))["added"]==2
      rows=(await call("tasks",**args))["tasks"]
      assert len(rows)==6 and rows[-1]["name"]=="MCP test"
      assert len((await call("tasks",by_completion=True,**args))["tasks"])==2
      assert all("project" not in row for row in rows)
      later=(date.today()+timedelta(days=14)).isoformat()
      weekly=(await call("tasks",start=later,end=later))["tasks"]
      assert len(weekly)==1 and weekly[0]["finish"]=="16:00" and weekly[0]["alarm"]=="14:50"
      print("PASS",i)
   finally:
    proc.terminate();proc.wait()
   db=sqlite3.connect(Path(d,"demo.sqlite"))
   with db:
    state=json.loads(db.execute("select content from demo where id=1").fetchone()[0])
    if not i:
     original=json.loads(json.dumps(state))
     state.update(projects={"legacy":""},order=["legacy"],skin=5,widget=8,motion=4)
     for row in state["jobs"]+state["rules"]:row["project"]="legacy"
     db.execute("update demo set content=? where id=1",(json.dumps(state).replace("/",r"\/"),))
    else:
     assert (state["skin"],state["widget"],state["motion"])==(5,8,4)
     assert "projects" not in state and "order" not in state
     assert state["jobs"]==original["jobs"] and state["rules"]==original["rules"]
   db.close()
asyncio.run(main())
