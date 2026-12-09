using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace TogglDesktop
{
    /// <summary>
    /// 今日任务下拉列表（v2）：挂在输入框上，获得焦点时向下弹出，
    /// 输入时模糊匹配高亮，双击条目开始计时（正在计时则先停再启）。
    /// Enter 键不做任何拦截，保持原有「直接按描述开始计时」的行为。
    /// </summary>
    public class TodayTasksDropdown : IDisposable
    {
        private readonly Popup popup = new Popup
        {
            AllowsTransparency = true,
            StaysOpen = true,
            Placement = PlacementMode.Bottom,
        };

        private readonly Border border = new Border
        {
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xD8, 0xD8, 0xD8)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Margin = new Thickness(0, 2, 8, 8),
            Effect = new DropShadowEffect
            {
                Direction = 270,
                ShadowDepth = 2,
                BlurRadius = 8,
                Opacity = 0.25,
            },
        };

        private readonly ListBox list = new ListBox
        {
            Focusable = false, // 点击条目不抢键盘焦点，宿主输入框保持输入状态
            BorderThickness = new Thickness(0),
            MaxHeight = 240,
        };

        private readonly TextBlock emptyHint = new TextBlock
        {
            Text = "今日任务列表为空",
            Foreground = new SolidColorBrush(Color.FromRgb(0x99, 0x99, 0x99)),
            Margin = new Thickness(10, 8, 10, 8),
        };

        private TextBox host;
        private Func<bool> canOpen;
        private Action<TodayTask> onPick;
        private AutoCompletionPopup autoCompleteToSuppress;
        private DispatcherTimer closeGuard;

        public bool IsOpen => popup.IsOpen;

        /// <summary>绑定到输入框。suppressAutoComplete 用于避免与原有历史补全弹层重叠。</summary>
        internal void Attach(TextBox textBox, Func<bool> canOpenWhen, Action<TodayTask> onPickTask,
            AutoCompletionPopup suppressAutoComplete = null)
        {
            this.host = textBox;
            this.canOpen = canOpenWhen ?? (() => true);
            this.onPick = onPickTask;
            this.autoCompleteToSuppress = suppressAutoComplete;

            border.Child = list;
            popup.Child = border;
            popup.PlacementTarget = textBox;

            textBox.GotKeyboardFocus += onHostFocus;
            textBox.TextChanged += onHostTextChanged;
            textBox.LostKeyboardFocus += onHostLostFocus;
            textBox.PreviewKeyDown += onHostKeyDown;
            textBox.IsVisibleChanged += onHostVisibleChanged;

            list.MouseDoubleClick += onListDoubleClick;
            closeGuard = new DispatcherTimer(DispatcherPriority.Input)
            {
                Interval = TimeSpan.FromMilliseconds(120),
            };
            closeGuard.Tick += (_, __) =>
            {
                closeGuard.Stop();
                if (popup.IsOpen && !isFocusInside())
                {
                    Close();
                }
            };
        }

        public void Dispose()
        {
            if (host != null)
            {
                host.GotKeyboardFocus -= onHostFocus;
                host.TextChanged -= onHostTextChanged;
                host.LostKeyboardFocus -= onHostLostFocus;
                host.PreviewKeyDown -= onHostKeyDown;
                host.IsVisibleChanged -= onHostVisibleChanged;
            }
            list.MouseDoubleClick -= onListDoubleClick;
            closeGuard?.Stop();
        }

        public void Close()
        {
            popup.IsOpen = false;
        }

        // ---- 事件 ----

        private void onHostVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!(bool)e.NewValue)
            {
                Close();
            }
        }

        private void onHostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (!canOpen()) return;
            if (!TodayTasksStore.HasData) return;
            Open();
        }

        private void onHostTextChanged(object sender, TextChangedEventArgs e)
        {
            if (!popup.IsOpen)
            {
                // 输入内容时也允许弹出（模糊匹配），但仅在可打开状态下
                if (string.IsNullOrEmpty(host.Text) || !canOpen() || !TodayTasksStore.HasData)
                    return;
                Open();
                return;
            }
            Refresh(host.Text);
        }

        private void onHostLostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            // 延迟检查：双击条目时宿主可能短暂失焦，条目不抢焦点所以通常不会
            closeGuard.Stop();
            closeGuard.Start();
        }

        private void onHostKeyDown(object sender, KeyEventArgs e)
        {
            if (!popup.IsOpen) return;
            switch (e.Key)
            {
                case Key.Escape:
                    Close();
                    e.Handled = true;
                    break;
                case Key.Down:
                    moveSelection(+1);
                    e.Handled = true;
                    break;
                case Key.Up:
                    moveSelection(-1);
                    e.Handled = true;
                    break;
                // Enter / Return 不拦截：保持原有「按描述开始计时」行为
            }
        }

        private void onListDoubleClick(object sender, MouseButtonEventArgs e)
        {
            pickSelected();
        }

        // ---- 逻辑 ----

        private bool isFocusInside()
        {
            var focus = Keyboard.FocusedElement;
            if (focus == host) return true;
            return focus is DependencyObject d && isAncestorOf(popup.Child, d);
        }

        private static bool isAncestorOf(DependencyObject ancestor, DependencyObject node)
        {
            while (node != null)
            {
                if (ReferenceEquals(node, ancestor)) return true;
                node = System.Windows.Media.VisualTreeHelper.GetParent(node);
            }
            return false;
        }

        private void moveSelection(int delta)
        {
            if (list.Items.Count == 0) return;
            var idx = list.SelectedIndex + delta;
            if (idx < 0) idx = 0;
            if (idx >= list.Items.Count) idx = list.Items.Count - 1;
            list.SelectedIndex = idx;
            list.ScrollIntoView(list.SelectedItem);
        }

        private void pickSelected()
        {
            // 列表条目是我们手动创建的 ListBoxItem（任务对象放在 Tag 里），
            // 因此 SelectedItem 是 ListBoxItem 而不是 TodayTask，必须从 Tag 取。
            if (list.SelectedItem is ListBoxItem item && item.Tag is TodayTask task)
            {
                Close();
                host.Text = ""; // 清空输入，避免新计时带残留文本
                onPick?.Invoke(task);
            }
        }

        public void Open()
        {
            if (autoCompleteToSuppress != null && autoCompleteToSuppress.IsOpen)
            {
                autoCompleteToSuppress.IsOpen = false;
            }
            popup.MinWidth = host.ActualWidth + 4;
            Refresh(host.Text);
            popup.IsOpen = true;
        }

        /// <summary>按输入过滤并构建高亮条目。空输入显示全部。</summary>
        public void Refresh(string filter)
        {
            var all = TodayTasksStore.Tasks;
            var f = (filter ?? "").Trim();

            IEnumerable<TodayTask> matched;
            if (f.Length == 0)
            {
                matched = all;
            }
            else
            {
                matched = all.Where(t =>
                    (t.TaskName ?? "").IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (t.ProjectName ?? "").IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (t.TaskContent ?? "").IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            list.Items.Clear();
            foreach (var task in matched)
            {
                list.Items.Add(buildItem(task, f));
            }

            if (list.Items.Count > 0)
            {
                list.SelectedIndex = 0; // 首个匹配高亮
                list.ScrollIntoView(list.SelectedItem);
            }

            emptyHint.Text = f.Length == 0
                ? "今日任务列表为空"
                : "没有匹配「" + f + "」的任务";
            if (list.Items.Count == 0)
            {
                border.Child = emptyHint;
            }
            else
            {
                border.Child = list;
            }
        }

        private ListBoxItem buildItem(TodayTask task, string filter)
        {
            var stack = new StackPanel { Margin = new Thickness(2) };

            var name = new TextBlock
            {
                TextTrimming = TextTrimming.CharacterEllipsis,
                Style = (Style)Application.Current.TryFindResource("Toggl.BodyText"),
                Margin = new Thickness(0, 2, 0, 1),
            };
            addHighlightRuns(name.Inlines, task.TaskName ?? "", filter);
            stack.Children.Add(name);

            var subtitle = task.Subtitle;
            if (!string.IsNullOrEmpty(subtitle))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    Style = (Style)Application.Current.TryFindResource("Toggl.BodyGrayishText"),
                    FontSize = 11,
                    Margin = new Thickness(0, 0, 0, 2),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
            }

            return new ListBoxItem
            {
                Content = stack,
                Focusable = false,
                Tag = task,
                Padding = new Thickness(8, 2, 8, 2),
            };
        }

        private static void addHighlightRuns(InlineCollection inlines, string text, string filter)
        {
            inlines.Clear();
            if (string.IsNullOrEmpty(filter))
            {
                inlines.Add(new Run(text));
                return;
            }
            var idx = text.IndexOf(filter, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                inlines.Add(new Run(text));
                return;
            }
            if (idx > 0)
            {
                inlines.Add(new Run(text.Substring(0, idx)));
            }
            inlines.Add(new Run(text.Substring(idx, filter.Length))
            {
                Background = new SolidColorBrush(Color.FromArgb(0x55, 0x4C, 0xAF, 0x50)),
                FontWeight = FontWeights.SemiBold,
            });
            var rest = idx + filter.Length;
            if (rest < text.Length)
            {
                inlines.Add(new Run(text.Substring(rest)));
            }
        }
    }
}
