using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace TogglDesktop
{
    /// <summary>
    /// 主界面「今日任务列表」区（Timer 下方）：展示从 mirror 拉取的任务，
    /// 双击条目开始计时（正在计时则先停当前再启新任务）。
    /// </summary>
    public partial class TodayTasksPanel : UserControl
    {
        public static readonly DependencyProperty PanelVisibilityProperty =
            DependencyProperty.Register("PanelVisibility", typeof(Visibility), typeof(TodayTasksPanel),
                new PropertyMetadata(Visibility.Collapsed));

        public Visibility PanelVisibility
        {
            get => (Visibility)GetValue(PanelVisibilityProperty);
            set => SetValue(PanelVisibilityProperty, value);
        }

        public static readonly DependencyProperty ExpandedProperty =
            DependencyProperty.Register("Expanded", typeof(bool), typeof(TodayTasksPanel),
                new PropertyMetadata(true));

        public bool Expanded
        {
            get => (bool)GetValue(ExpandedProperty);
            set => SetValue(ExpandedProperty, value);
        }

        public TodayTasksPanel()
        {
            this.InitializeComponent();
            TodayTasksStore.Changed += this.refresh;
            // 保险：若数据在面板构造前已加载（Changed 事件错过），立即自刷一次
            if (TodayTasksStore.HasData)
                this.refresh();
        }

        private void refresh()
        {
            if (this.TryBeginInvoke(this.refresh))
                return;

            this.taskList.ItemsSource = null;
            this.taskList.ItemsSource = TodayTasksStore.Tasks;

            this.countText.Text = TodayTasksStore.HasData
                ? "(" + TodayTasksStore.Tasks.Count + ")"
                : "";

            this.emptyText.Visibility = TodayTasksStore.HasData
                ? Visibility.Collapsed
                : Visibility.Visible;

            // 面板本身：有任何数据（或尚无数据但已联网拉取过）都展示；无镜像配置时保持隐藏
            this.PanelVisibility = TodayTasksStore.HasData ? Visibility.Visible : this.PanelVisibility;
        }

        private void onHeaderClick(object sender, MouseButtonEventArgs e)
        {
            this.Expanded = !this.Expanded;
            this.expandIcon.Text = this.Expanded ? "▼" : "▶";
        }

        private void onTaskDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (this.taskList.SelectedItem is TodayTask task)
            {
                TodayTasksStore.StartOrSwitch(task, preventOnApp: false);
            }
        }
    }
}
