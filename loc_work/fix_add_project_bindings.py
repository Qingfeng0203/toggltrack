"""给主窗口计时器与时间列表的「+ 添加项目」补齐新事件绑定，避免回归。"""
from pathlib import Path

ROOT = Path(r"D:\Download\toggldesktop-7.5.363\src\ui\windows\TogglDesktop\TogglDesktop")

targets = [
    (ROOT / "ui" / "views" / "Timer.xaml",
     b'                                  ProjectLabelMouseDown="onProjectLabelMouseDown"',
     b'                                  AddProjectLabelMouseDown="onProjectLabelMouseDown"'),
    (ROOT / "ui" / "controls" / "TimeEntryCell.xaml",
     b'                              ProjectLabelMouseDown="labelProject_MouseDown"',
     b'                              AddProjectLabelMouseDown="labelProject_MouseDown"'),
]

for p, old, add in targets:
    b = p.read_bytes()
    eol = b"\r\n" if b.count(b"\r\n") == b.count(b"\n") else b"\n"
    old = old.replace(b" ", b" ").replace(b"\n", eol)
    add = add.replace(b"\n", eol)
    assert b.count(old) == 1, "%s: 绑定未唯一匹配" % p.name
    p.write_bytes(b.replace(old, old + eol + add))
    print("updated:", p.name, "EOL=", repr(eol))
