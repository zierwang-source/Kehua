"""可划本地日历。使用 uv run 可划MCP.py 启动。"""
# /// script
# requires-python = ">=3.11"
# dependencies = ["mcp>=1.12,<2"]
# ///
import json
import os
from datetime import date, time
from typing import Literal

from mcp.server.fastmcp import FastMCP
from pydantic import BaseModel, Field

app = FastMCP("可划")
import sqlite3
import sys
import uuid
from pathlib import Path
from datetime import timedelta

base = Path(os.environ.get("KEHUA_HOME", Path.home() / "Library/Application Support/Kehua"))


def request(action, **data):
    base.mkdir(parents=True, exist_ok=True)
    with sqlite3.connect(base / "events.sqlite") as db:
        db.execute("CREATE TABLE IF NOT EXISTS events(id TEXT PRIMARY KEY, data TEXT NOT NULL)")
        if action == "add":
            saved = []
            for row in data["items"]:
                row.update(id=str(uuid.uuid4()), cycle=row.pop("repeat"), source="", status=0, done="")
                db.execute("INSERT INTO events VALUES(?,?)", (row["id"], json.dumps(row, ensure_ascii=False)))
                saved.append(row["id"])
            return {"added": saved}
        rows = {k: json.loads(v) for k,v in db.execute("SELECT id,data FROM events")}
    first = date.fromisoformat(data["start"])
    last = date.fromisoformat(data["end"])
    result = []
    for item in rows.values():
        state = ["未完成","已完成","已取消"][item["status"]]
        if data["status"] not in ("全部",state):
            continue
        if data["completed"]:
            if item["done"] and data["start"] <= item["done"] <= data["end"]:
                result.append(dict(item,status=state))
            continue
        start = date.fromisoformat(item["start"])
        end = date.fromisoformat(item["end"])
        rule = item["cycle"]
        if rule == "不重复":
            if end >= first and start <= last:
                result.append(dict(item,status=state))
            continue
        span = end-start
        day = max(start,first-span)
        while day <= last:
            ident = item["id"]+"/"+day.isoformat()
            matches = {"每天":True,"每个工作日":day.weekday()<5,"每周":day.weekday()==start.weekday(),
                       "每月":day.day==start.day,"每年":(day.month,day.day)==(start.month,start.day)}
            if matches[rule] and ident not in rows:
                result.append(dict(item,id=ident,start=day.isoformat(),end=(day+span).isoformat(),status=state))
            day += timedelta(days=1)
    return {"tasks":sorted(result,key=lambda e:(e["start"],e["clock"]))}


@app.tool()
def tasks(start: date, end: date, status: Literal["全部", "未完成", "已完成", "已取消"] = "全部", by_completion: bool = False) -> dict:
    """按日期范围和状态查询。周报请用 by_completion=True 按实际完成日查询。"""
    if end < start:
        raise ValueError("结束日期早于开始日期")
    return request("tasks", start=start.isoformat(), end=end.isoformat(), status=status, completed=by_completion)


class Task(BaseModel):
    name: str = Field(min_length=1)
    start: date = Field(default_factory=date.today)
    repeat: Literal["不重复", "每天", "每个工作日", "每周", "每月", "每年"] = "不重复"
    finish: time | None = None
    end: date | None = None
    note: str = ""
    clock: time | None = None
    alarm: time | None = None


@app.tool()
def add_tasks(items: list[Task], confirmed: bool) -> dict:
    """仅在会话中逐项展示名称、描述、起止日期、重复周期、事件与提醒时间并获得用户明确确认后调用。支持批量。只写本地可划日历，时间按本机本地分钟。"""
    if not confirmed or not items:
        raise ValueError("需要先展示事件并获得用户确认")
    rows = []
    for item in items:
        end = item.end or item.start
        if not item.name.strip() or end < item.start:
            raise ValueError("请检查名称和起止日期")
        if end == item.start and item.clock and item.finish and item.finish.strftime("%H:%M") < item.clock.strftime("%H:%M"):
            raise ValueError("结束时间早于开始时间")
        rows.append(dict(name=item.name.strip(), repeat=item.repeat, finish=item.finish.strftime("%H:%M") if item.finish else "", note=item.note,
                         start=item.start.isoformat(), end=end.isoformat(),
                         clock=item.clock.strftime("%H:%M") if item.clock else "",
                         alarm=item.alarm.strftime("%H:%M") if item.alarm else ""))
    return request("add", items=rows)


if __name__ == "__main__":
    if "--test" in sys.argv:
        assert "KEHUA_HOME" in os.environ
        d = date(2026,12,16)
        add_tasks([Task(name="MCP-test",start=d,clock=time(9,30),repeat="每周")],True)
        assert any(e["name"]=="MCP-test" for e in tasks(d+timedelta(days=7),d+timedelta(days=7))["tasks"])
        print("MCP weekly test passed")
    else:
        app.run()
