# -*- coding: utf-8 -*-
"""本次改动的静态自校验：字典键对齐、符号链路、XAML 绑定。"""
import os
import re
import sys

ROOT = r"D:\Download\toggldesktop-7.5.363"
SRC = os.path.join(ROOT, "src")
WPF = os.path.join(SRC, "ui", "windows", "TogglDesktop", "TogglDesktop")
LOC = os.path.join(WPF, "ui", "Resources", "Localization")

ok = True


def check(label, cond, extra=""):
    global ok
    print("%s %s %s" % ("[OK] " if cond else "[FAIL]", label, extra))
    if not cond:
        ok = False


def read(p):
    with open(p, "r", encoding="utf-8-sig") as f:
        return f.read()


# --- 1. 三份本地化字典键集合一致 ---
def keys_xaml(path):
    return set(re.findall(r'x:Key="([^"]+)"', read(path)))


def keys_cs(path):
    return set(re.findall(r'\{\s*"([^"]+)"\s*,', read(path)))


en = keys_xaml(os.path.join(LOC, "Strings.xaml"))
zh = keys_xaml(os.path.join(LOC, "Strings.zh-CN.xaml"))
fb = keys_cs(os.path.join(WPF, "ui", "Localization", "Localization.Fallback.cs"))

check("英文/中文字典键一致", en == zh, "en=%d zh=%d diff=%s" % (len(en), len(zh), sorted(en ^ zh)[:8]))
check("Fallback 字典键一致", en == fb, "fb=%d diff=%s" % (len(fb), sorted(en ^ fb)[:8]))

new_keys = {"s_stop_after", "s_stop_timer_on_idle", "s_stop_timer_on_idle_hint"}
check("三个新键都在三份字典里", new_keys <= en and new_keys <= zh and new_keys <= fb)


# --- 2. XAML 引用的 DynamicResource 都有定义 ---
xaml = read(os.path.join(WPF, "ui", "windows", "PreferencesWindow.xaml"))
used = set(re.findall(r'\{DynamicResource ([a-zA-Z0-9_]+)\}', xaml))
missing = used - en
check("首选项所有动态资源键都有定义", not missing, "missing=%s" % sorted(missing)[:10])

# 元素内容位置出现 {DynamicResource 会原样显示（之前踩过的坑）
bad_content = re.findall(r'>\s*\{DynamicResource[^<]*<', xaml)
check("没有把 DynamicResource 写在元素内容位置", not bad_content, str(bad_content[:3]))


# --- 3. C++ / C# 结构体字段顺序一致 ---
h = read(os.path.join(SRC, "toggl_api.h"))
cs = read(os.path.join(WPF, "TogglApi.cs"))


def cpp_fields(text):
    end = text.index("} TogglSettingsView;")
    start = text.rindex("typedef struct {", 0, end)
    out = []
    for line in text[start:end].splitlines():
        line = line.strip().rstrip(";")
        mm = re.match(r"^(?:bool_t|uint8_t|int64_t|uint64_t|char_t\s*\*)\s*(\w+)$", line)
        if mm:
            out.append(mm.group(1))
    return out


def cs_fields(text):
    m = re.search(r"public struct\s+TogglSettingsView\s*\{(.*?)public override string ToString", text, re.S)
    out = []
    for line in m.group(1).splitlines():
        line = line.strip().rstrip(";")
        mm = re.match(r"^public\s+(?:bool|byte|Int64|UInt64|string)\s+(\w+)$", line)
        if mm:
            out.append(mm.group(1))
    return out


cf, sf = cpp_fields(h), cs_fields(cs)
check("TogglSettingsView 字段顺序/数量一致", cf == sf,
      "cpp=%d cs=%d diff=%s" % (len(cf), len(sf), [(a, b) for a, b in zip(cf, sf) if a != b][:8]))
check("新字段位于结构体末尾",
      cf[-2:] == ["StopTimerOnIdle", "StopTimerOnIdleMinutes"], str(cf[-3:]))


# --- 4. 新符号全链路存在 ---
needles = [
    (os.path.join(SRC, "model", "settings.h"), ["stop_timer_on_idle", "stop_timer_on_idle_minutes"]),
    (os.path.join(SRC, "model", "settings.cc"), ["stop_timer_on_idle", "stop_timer_on_idle_minutes"]),
    (os.path.join(SRC, "database", "database.cc"), ["SetSettingsStopTimerOnIdle", "SetSettingsStopTimerOnIdleMinutes", "stop_timer_on_idle_minutes"]),
    (os.path.join(SRC, "database", "database.h"), ["SetSettingsStopTimerOnIdle", "SetSettingsStopTimerOnIdleMinutes"]),
    (os.path.join(SRC, "database", "migrations.cc"), ["settings.stop_timer_on_idle", "settings.stop_timer_on_idle_minutes"]),
    (os.path.join(SRC, "context.cc"), ["Context::SetSettingsStopTimerOnIdle", "Context::SetSettingsStopTimerOnIdleMinutes", "Context::SetIdleSeconds", "ShouldStopTimerOnIdle"]),
    (os.path.join(SRC, "context.h"), ["SetSettingsStopTimerOnIdle", "SetSettingsStopTimerOnIdleMinutes", "void SetIdleSeconds"]),
    (os.path.join(SRC, "idle.cc"), ["Idle::ShouldStopTimerOnIdle", "stop_timer_triggered_"]),
    (os.path.join(SRC, "idle.h"), ["ShouldStopTimerOnIdle", "stop_timer_triggered_"]),
    (os.path.join(SRC, "toggl_api.cc"), ["toggl_set_settings_stop_timer_on_idle", "toggl_set_settings_stop_timer_on_idle_minutes"]),
    (os.path.join(SRC, "toggl_api.h"), ["toggl_set_settings_stop_timer_on_idle", "toggl_set_settings_stop_timer_on_idle_minutes"]),
    (os.path.join(SRC, "toggl_api_private.cc"), ["StopTimerOnIdle", "StopTimerOnIdleMinutes"]),
    (os.path.join(WPF, "Toggl.cs"), ["toggl_set_settings_stop_timer_on_idle", "toggl_set_settings_stop_timer_on_idle_minutes", "settings.StopTimerOnIdle"]),
    (os.path.join(WPF, "ui", "windows", "PreferencesWindow.xaml.cs"), ["stopTimerOnIdleCheckBox", "stopTimerOnIdleMinutesTextBox", "StopTimerOnIdle"]),
    (os.path.join(WPF, "ui", "windows", "MainWindow.xaml.cs"), ["keepMiniTimerOnTop", "onMainWindowActivated"]),
]
for path, words in needles:
    text = read(path)
    absent = [w for w in words if w not in text]
    check("符号 %s" % os.path.basename(path), not absent, "缺: %s" % absent)


# --- 5. LoadSettings 列数与 into 数一致（防止漏写导致 Poco 绑定错位）---
db = read(os.path.join(SRC, "database", "database.cc"))
m = re.search(r"error Database::LoadSettings.*?return last_error", db, re.S)
block = m.group(0)
sql_head = block[:block.find('"from settings"')]
# SQL 是逐行字符串拼接：把所有引号片段拼起来，去掉 select 前缀，按逗号切列
fragments = re.findall(r'"([^"]*)"', sql_head)
joined = "".join(fragments)
joined = re.sub(r"^\s*select\s+", "", joined, flags=re.I)
cols = [c.strip() for c in joined.split(",") if c.strip()]
into_cnt = len(re.findall(r"into\(settings->", block))
check("LoadSettings SELECT 列与 into 绑定数量一致", into_cnt == len(cols),
      "select列=%d into=%d cols尾=%s" % (len(cols), into_cnt, cols[-4:]))

print("\n=== %s ===" % ("全部通过" if ok else "存在失败项"))
sys.exit(0 if ok else 1)
