# -*- coding: utf-8 -*-
"""从 HEAD 版本重建两个本地化 XAML，只插入新键，保持原有 CRLF/LF 字节不变。"""
import subprocess

BASE = "src/ui/windows/TogglDesktop/TogglDesktop/ui/Resources/Localization/"
REPO = r"D:\Download\toggldesktop-7.5.363"

MARKER = b'    <system:String x:Key="s_stop_timer_automatically">'

INSERTS = {
    "Strings.xaml": [
        '    <system:String x:Key="s_stop_after">Stop after</system:String>',
        '    <system:String x:Key="s_stop_timer_on_idle">Stop timer on idle</system:String>',
        '    <system:String x:Key="s_stop_timer_on_idle_hint">When this is on and a timer is running while you are away, the running time entry is stopped automatically once the idle notification threshold has been reached and the idle time below has elapsed. Requires idle notification above to be enabled.</system:String>',
    ],
    "Strings.zh-CN.xaml": [
        '    <system:String x:Key="s_stop_after">空闲达到</system:String>',
        '    <system:String x:Key="s_stop_timer_on_idle">停止计时</system:String>',
        '    <system:String x:Key="s_stop_timer_on_idle_hint">开启后，离开电脑且计时仍在运行时，先达到上方空闲提醒的时间点，再达到下面设定的空闲时长，就会自动结束当前计时。需要先开启空闲提醒。</system:String>',
    ],
}

for name, lines in INSERTS.items():
    path = BASE + name
    old = subprocess.check_output(["git", "show", "HEAD:" + path], cwd=REPO)
    pos = old.find(MARKER)
    assert pos >= 0, name
    # 找到该行的行尾（保留原行的换行风格）
    eol = old.find(b"\n", pos)
    assert eol >= 0
    line_end = eol + 1
    original_line = old[pos:line_end]
    has_crlf = original_line.endswith(b"\r\n")
    nl = b"\r\n" if has_crlf else b"\n"
    addition = b"".join(l.encode("utf-8") + nl for l in lines)
    new = old[:line_end] + addition + old[line_end:]
    with open(REPO + "\\" + path.replace("/", "\\"), "wb") as f:
        f.write(new)
    print("%s: 插入 %d 行, 行尾=%s, crlf %d -> %d" %
          (name, len(lines), "CRLF" if has_crlf else "LF",
           old.count(b"\r\n"), new.count(b"\r\n")))
