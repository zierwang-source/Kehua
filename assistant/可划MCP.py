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
pipe = r"\\.\pipe" + chr(92) + os.environ.get("KEHUA_PIPE", "KehuaDemoLocal")


def request(action, **data):
    try:
        with open(pipe, "r+b", buffering=0) as stream:
            stream.write((json.dumps(dict(action=action, **data)) + "\n").encode())
            reply = json.loads(stream.readline())
    except FileNotFoundError as exc:
        raise RuntimeError("请先打开可划.exe") from exc
    if "error" in reply:
        raise ValueError(reply["error"])
    return reply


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
    app.run()

