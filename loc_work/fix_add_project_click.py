"""Fix: mini timer「+ 添加项目」单击无反应。

用字节级替换，保留原文件的 CRLF / BOM。
"""
from pathlib import Path

ROOT = Path(r"D:\Download\toggldesktop-7.5.363\src\ui\windows\TogglDesktop\TogglDesktop")

changes = []

# 1) TimeEntryLabel.xaml：给「+ 添加项目」单独事件 + 扩大热区 + 手型光标
p = ROOT / "ui" / "controls" / "TimeEntryLabel.xaml"
b = p.read_bytes()
old = (b'<TextBlock Grid.Row="1"\r\n'
       b'                   Style="{StaticResource Toggl.BodyGrayishText}"\r\n'
       b'                   Text="{DynamicResource s_add_project}"\r\n'
       b'                   TextWrapping="NoWrap"\r\n'
       b'                   MouseLeftButtonDown="onProjectLabelMouseDown"\r\n'
       b'                   Visibility="{Binding IsAddProjectLabelVisible, Converter={StaticResource BooleanToVisibilityConverter}}"/>')
new = (b'<TextBlock Grid.Row="1"\r\n'
       b'                   Style="{StaticResource Toggl.BodyGrayishText}"\r\n'
       b'                   Text="{DynamicResource s_add_project}"\r\n'
       b'                   TextWrapping="NoWrap"\r\n'
       b'                   Background="Transparent"\r\n'
       b'                   Cursor="Hand"\r\n'
       b'                   MouseLeftButtonDown="onAddProjectLabelMouseDown"\r\n'
       b'                   Visibility="{Binding IsAddProjectLabelVisible, Converter={StaticResource BooleanToVisibilityConverter}}"/>')
assert b.count(old) == 1, "TimeEntryLabel.xaml: 目标块未唯一匹配"
changes.append((p, b.replace(old, new)))

# 2) TimeEntryLabel.xaml.cs：暴露新事件
p = ROOT / "ui" / "controls" / "TimeEntryLabel.xaml.cs"
b = p.read_bytes()
old = b'        public event MouseButtonEventHandler ProjectLabelMouseDown;\r\n'
new = old + b'        public event MouseButtonEventHandler AddProjectLabelMouseDown;\r\n'
assert b.count(old) == 1, "TimeEntryLabel.xaml.cs: 事件声明未唯一匹配"
b = b.replace(old, new)
old2 = (b'        private void onProjectLabelMouseDown(object sender, MouseButtonEventArgs e)\r\n'
        b'        {\r\n'
        b'            ProjectLabelMouseDown?.Invoke(sender, e);\r\n'
        b'        }\r\n')
new2 = old2 + (b'\r\n'
               b'        private void onAddProjectLabelMouseDown(object sender, MouseButtonEventArgs e)\r\n'
               b'        {\r\n'
               b'            AddProjectLabelMouseDown?.Invoke(sender, e);\r\n'
               b'        }\r\n')
assert b.count(old2) == 1, "TimeEntryLabel.xaml.cs: handler 未唯一匹配"
changes.append((p, b.replace(old2, new2)))

# 3) MiniTimer.xaml：绑定新事件
p = ROOT / "ui" / "controls" / "MiniTimer.xaml"
b = p.read_bytes()
old = b'                                  ProjectLabelMouseDown="onProjectLabelMouseDown"\r\n'
new = old + b'                                  AddProjectLabelMouseDown="onAddProjectLabelMouseDown"\r\n'
assert b.count(old) == 1, "MiniTimer.xaml: 事件绑定未唯一匹配"
changes.append((p, b.replace(old, new)))

# 4) MiniTimer.xaml.cs：单击打开编辑视图并聚焦项目框
p = ROOT / "ui" / "controls" / "MiniTimer.xaml.cs"
b = p.read_bytes()
old = (b'        private void onProjectLabelMouseDown(object sender, MouseButtonEventArgs e)\r\n'
       b'        {\r\n'
       b'            TryOpenEditViewIfRunning(e, Toggl.Project);\r\n'
       b'        }\r\n')
comment1 = '            // 「+ 添加项目」看起来就是可点的链接：单击打开编辑视图并定位到项目输入框。\r\n'.encode('utf-8')
comment2 = '            // 描述 / 时长 / 已有项目名仍保持双击打开，避免误触。\r\n'.encode('utf-8')
new = old + (b'\r\n'
             b'        private void onAddProjectLabelMouseDown(object sender, MouseButtonEventArgs e)\r\n'
             b'        {\r\n'
             + comment1 + comment2 +
             b'            ViewModel.tryOpenEditViewIfRunning(Toggl.Project);\r\n'
             b'            e.Handled = true;\r\n'
             b'        }\r\n')
assert b.count(old) == 1, "MiniTimer.xaml.cs: handler 未唯一匹配"
changes.append((p, b.replace(old, new)))

for path, data in changes:
    path.write_bytes(data)
    print("updated:", path.name, len(data), "bytes")
