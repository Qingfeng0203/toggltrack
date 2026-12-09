using DynamicData.Binding;
using System;
using System.Collections.Generic;
using System.Windows.Input;
using TogglDesktop.AutoCompletion;
using TogglDesktop.AutoCompletion.Items;
using TogglDesktop.Diagnostics;
using TogglDesktop.ui.ViewModels;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace TogglDesktop
{
    public partial class MiniTimer
    {
        public TimerViewModel ViewModel
        {
            get => (TimerViewModel)DataContext;
            set => DataContext = value;
        }

        public MiniTimer()
        {
            this.InitializeComponent();
            ViewModel = new TimerViewModel(true);
            ViewModel.WhenValueChanged(x => x.IsRunning).Subscribe(x => { if (!x) FocusFirstInput(); });

            Toggl.OnMinitimerAutocomplete += this.onMiniTimerAutocomplete;

            // v2: 迷你窗口输入框挂「今日任务列表」下拉。有计时任务时输入框本身不可见，
            // 自然不会弹出（对应需求 h）；双击任务开始计时（preventOnApp 不弹主窗口）。
            this.todayTasksDropdown.Attach(
                this.descriptionTextBox,
                () => !this.ViewModel.IsRunning,
                task => TodayTasksStore.StartOrSwitch(task, preventOnApp: true),
                this.descriptionAutoComplete);

            this.timer.MouseCaptured += OnMouseCaptured;

            KeyboardShortcuts.RegisterShortcuts(this);
        }

        public event MouseButtonEventHandler MouseCaptured;

        private readonly TodayTasksDropdown todayTasksDropdown = new TodayTasksDropdown();

        #region toggl events

        private void onMiniTimerAutocomplete(List<Toggl.TogglAutocompleteView> list)
        {
            if (this.TryBeginInvoke(this.onMiniTimerAutocomplete, list))
                return;

            using (Performance.Measure("timer building auto complete controller, {0} items", list.Count))
            {
                this.descriptionAutoComplete.SetController(AutoCompleteControllersFactory.ForTimer(list));
            }
        }

        #endregion

        #region ui events

        private void onProjectLabelMouseDown(object sender, MouseButtonEventArgs e)
        {
            TryOpenEditViewIfRunning(e, Toggl.Project);
        }

        private void onAddProjectLabelMouseDown(object sender, MouseButtonEventArgs e)
        {
            // 「+ 添加项目」看起来就是可点的链接：单击打开编辑视图并定位到项目输入框。
            // 描述 / 时长 / 已有项目名仍保持双击打开，避免误触。
            ViewModel.tryOpenEditViewIfRunning(Toggl.Project);
            e.Handled = true;
        }

        private void onDescriptionLabelMouseDown(object sender, MouseButtonEventArgs e)
        {
            TryOpenEditViewIfRunning(e, Toggl.Description);
        }

        private void onTimeLabelMouseDown(object sender, MouseButtonEventArgs e)
        {
            TryOpenEditViewIfRunning(e, Toggl.Duration);
        }

        private void onGridMouseDown(object sender, MouseButtonEventArgs e)
        {
            TryOpenEditViewIfRunning(e, "");
        }

        private void TryOpenEditViewIfRunning(MouseButtonEventArgs e, string focusedField)
        {
            if (e.ClickCount == 2)
            {
                ViewModel.tryOpenEditViewIfRunning(focusedField);
                e.Handled = true;
            }
        }

        private void descriptionAutoComplete_OnConfirmCompletion(object sender, IAutoCompleteItem e)
        {
            ViewModel.DescriptionAutoCompleteConfirm(e);
            descriptionTextBox.CaretIndex = descriptionTextBox.Text.Length;
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            FocusFirstInput();
        }

        private void FocusFirstInput()
        {
            if (this.TryBeginInvoke(FocusFirstInput))
                return;

            if (!this.IsKeyboardFocused)
                return;

            if (this.manualPanel.IsVisible)
            {
                this.manualAddButton.Focus();
            }
            else if (this.descriptionTextBox.IsVisible)
            {
                this.descriptionTextBox.Focus();
            }
        }

        #endregion

        public void SetManualMode(bool manualMode)
        {
            this.manualPanel.ShowOnlyIf(manualMode);
            this.timerPanel.ShowOnlyIf(!manualMode);
        }

        private void MiniTimer_OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!startStopButton.IsMouseOver)
            {
                MouseCaptured?.Invoke(sender, e);
            }
        }
    }
}