using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MahApps.Metro.Controls;
using TogglDesktop.AutoCompletion;
using TogglDesktop.AutoCompletion.Items;
using TogglDesktop.Diagnostics;
using TogglDesktop.Theming;
using TogglDesktop.ViewModels;
using DayOfWeek = System.DayOfWeek;

#if MS_STORE
using TogglDesktop.Services.Win10;
#endif
namespace TogglDesktop
{
    partial class PreferencesWindow
    {
        public PreferencesWindowViewModel ViewModel
        {
            get => (PreferencesWindowViewModel)DataContext;
            private set => DataContext = value;
        }

        private bool isSaving;

        private Toggl.TogglAutocompleteView selectedDefaultProject;
        private List<Toggl.TogglAutocompleteView> knownProjects;

        public PreferencesWindow()
        {
            this.InitializeComponent();
            this.MaxHeight = System.Windows.SystemParameters.WorkArea.Height;

            ViewModel = new PreferencesWindowViewModel(MessageBox.Show(this), this.Close);

            Toggl.OnSettings += this.onSettings;
            Toggl.OnLogin += this.onLogin;
            Toggl.OnProjectAutocomplete += this.onProjectAutocomplete;

            this.selectCurrentLanguage();

            // 这两个值只存在本机文件里，必须从文件读，不能从原生库读：
            // 本窗口在 MainWindow 构造时就创建，早于 Toggl.StartUI()，
            // 那时库端的全局状态尚未从文件恢复，读到的永远是空串。
            this.syncLocalOnlySettings();

            this.Closing += OnClosing;
        }

        /// <summary>
        /// 同步"不参与云端设置"的两项本机配置：镜像推送地址与本地模式开关。
        ///
        /// 每次窗口显示前都重新读一次文件，保证界面上看到的，
        /// 就是文件里存的、也就是下次启动会生效的那个值。
        /// </summary>
        private void syncLocalOnlySettings()
        {
            this.mirrorUrlTextBox.Text = MirrorUrlStore.Load();
            this.localModeCheckBox.IsChecked = LocalModeStore.IsEnabled;
        }

        #region language

        private void selectCurrentLanguage()
        {
            var current = Localization.CurrentLanguage;
            foreach (ComboBoxItem item in this.languageComboBox.Items)
            {
                item.IsSelected = string.Equals(item.Tag as string, current,
                                                StringComparison.OrdinalIgnoreCase);
            }
        }

        private void resetMirrorUrlButtonClicked(object sender, RoutedEventArgs e)
        {
            // 清空并保存 = 停止镜像推送
            this.mirrorUrlTextBox.Text = string.Empty;
        }

        private void languageComboBoxSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var code = (this.languageComboBox.SelectedItem as ComboBoxItem)?.Tag as string;
            if (string.IsNullOrEmpty(code))
                return;
            if (string.Equals(code, Localization.CurrentLanguage,
                              StringComparison.OrdinalIgnoreCase))
                return;

            // 立即生效：所有 {DynamicResource} 会重新求值，本窗口的文案当场变。
            // 少数写在 Style 里的 Setter 受 WPF 限制要重启才刷新，提示语里已说明。
            Localization.SetLanguage(code);
        }

        #endregion

        private void OnClosing(object sender, CancelEventArgs e)
        {
            ViewModel.ResetRecordedShortcuts();
        }

        private void onLogin(bool open, ulong userID)
        {
            if (this.TryBeginInvoke(this.onLogin, open, userID))
                return;

            this.recordTimelineCheckBox.IsEnabled = !open && userID != 0;
            this.recordTimelineCheckBox.IsChecked = Toggl.IsTimelineRecordingEnabled();
        }

        private void onSettings(bool open, Toggl.TogglSettingsView settings)
        {
            if (this.TryBeginInvoke(this.onSettings, open, settings))
                return;

            if (this.isSaving)
                return;

            using (Performance.Measure("filling settings from OnSettings"))
            {
                this.updateUI(settings);
                this.selectDefaultProjectFromSettings();
            }

            if (open)
            {
                // 窗口是单例，整个进程只构造一次，这里补一次从文件回填，
                // 否则界面上会一直停在首次构造时的旧值。
                // 只在窗口尚未显示时回填，避免冲掉用户正在编辑的内容。
                if (!this.IsVisible)
                    this.syncLocalOnlySettings();

                this.Show();
                this.Activate();
            }
        }
        private void onProjectAutocomplete(List<Toggl.TogglAutocompleteView> list)
        {
            if (this.TryBeginInvoke(this.onProjectAutocomplete, list))
                return;

            this.knownProjects = list;

            this.defaultProjectAutoComplete.SetController(AutoCompleteControllersFactory.ForProjects(list));
        }


        private void updateUI(Toggl.TogglSettingsView settings)
        {
            #region general

            this.idleDetectionCheckBox.IsChecked = settings.UseIdleDetection;
            this.idleDetectionDurationTextBox.Text = settings.IdleMinutes.ToString();

            this.stopTimerOnIdleCheckBox.IsChecked = settings.StopTimerOnIdle;
            this.stopTimerOnIdleMinutesTextBox.Text = settings.StopTimerOnIdleMinutes.ToString();

            this.enablePomodoroCheckBox.IsChecked = settings.Pomodoro;
            this.pomodoroTimerDuration.Text = settings.PomodoroMinutes.ToString();

            this.enablePomodoroBreakCheckBox.IsChecked = settings.PomodoroBreak;
            this.pomodoroBreakTimerDuration.Text = settings.PomodoroBreakMinutes.ToString();

            this.recordTimelineCheckBox.IsChecked = settings.RecordTimeline;
            this.onTopCheckBox.IsChecked = settings.OnTop;

            this.keepEndTimeFixedCheckbox.IsChecked = Toggl.GetKeepEndTimeFixed();
            this.keepDurationFixedCheckbox.IsChecked = !this.keepEndTimeFixedCheckbox.IsChecked;

            this.onStopEntryCheckBox.IsChecked = settings.StopEntryOnShutdownSleep;
            this.themeComboBox.SelectedIndex = settings.ColorTheme;

            Task.Run(UpdateLaunchOnStartupCheckboxAsync);

            #endregion

            #region proxy

            this.useNoProxyRadioButton.IsChecked = true;
            this.useSystemProxySettingsCheckBox.IsChecked = settings.AutodetectProxy;
            this.useProxyCheckBox.IsChecked = settings.UseProxy;
            this.proxyHostTextBox.Text = settings.ProxyHost;
            this.proxyPortTextBox.Text = settings.ProxyPort.ToString();
            this.proxyUsernameTextBox.Text = settings.ProxyUsername;
            this.proxyPasswordBox.Password = settings.ProxyPassword;
            this.ignoreCertificateToggleSwitch.IsChecked = settings.ForceIgnoreCert;

            #endregion

            #region reminder

            this.remindToTrackCheckBox.IsChecked = settings.Reminder;
            this.remindToTrackIntervalTextBox.Text = settings.ReminderMinutes.ToString();
            this.reminderStartTimeTextBox.Text = settings.RemindStarts;
            this.reminderEndTimeTextBox.Text = settings.RemindEnds;

            this.daysOfWeekSelector.Reset(
                settings.RemindMon,
                settings.RemindTue,
                settings.RemindWed,
                settings.RemindThu,
                settings.RemindFri,
                settings.RemindSat,
                settings.RemindSun);

            this.daysOfWeekSelector.SetBeginningOfWeek(Toggl.UserBeginningOfWeek());

            #endregion

            #region auto tracker

            this.enableAutotrackerCheckbox.IsChecked = settings.Autotrack;
            this.startTrackingWithoutSuggestionCheckbox.IsChecked = settings.StartAutotrackerWithoutSuggestions;

            #endregion

            ViewModel.LoadShortcutsFromSettings();
            ViewModel.SetSavedProxyHost(settings.ProxyHost);
        }

        private static async Task<bool?> IsRunOnStartupEnabled()
        {
#if MS_STORE
            return await RunOnStartup.IsRunOnStartupEnabled();
#else
            return Utils.GetLaunchOnStartupRegistry();
#endif
        }

        private async Task UpdateLaunchOnStartupCheckboxAsync()
        {
            var isEnabled = await IsRunOnStartupEnabled();
            this.TryBeginInvoke((bool? isRunOnStartupEnabled, ToggleSwitch checkBox) =>
            {
                if (isRunOnStartupEnabled.HasValue == false)
                {
                    checkBox.Visibility = Visibility.Collapsed;
                }
                else
                {
                    checkBox.Visibility = Visibility.Visible;
                    checkBox.IsChecked = isRunOnStartupEnabled.Value;
                }
            }, isEnabled, launchOnStartupCheckBox);
        }

        private static bool isChecked(ToggleButton checkBox)
        {
            return checkBox.IsChecked ?? false;
        }

        private static bool isChecked(ToggleSwitch checkBox)
        {
            return checkBox.IsChecked ?? false;
        }

        private static ulong toULong(string text)
        {
            ulong.TryParse(text, out var ret);
            return ret;
        }

        private static long toLong(string text)
        {
            long.TryParse(text, out var ret);
            return ret;
        }

        #region saving

        private async void saveButtonClicked(object sender, RoutedEventArgs e)
        {
            ViewModel.ResetPropsWithErrorsToPreviousValues();

            var mirrorUrlError = MirrorUrlStore.Validate(this.mirrorUrlTextBox.Text);
            if (mirrorUrlError != null)
            {
                System.Windows.MessageBox.Show(this, mirrorUrlError,
                    Localization.GetString("s_mirror"), MessageBoxButton.OK, MessageBoxImage.Warning);
                this.mirrorUrlTextBox.Focus();
                return;
            }

            try
            {
                this.isSaving = true;
                this.IsEnabled = false;

                using (Performance.Measure("saving settings"))
                {
                    var settings = this.createSettingsFromUI();

                    var success = await Task.Run(() => this.save(settings));

                    if (success)
                        this.Hide();
                }
            }
            finally
            {
                this.IsEnabled = true;
                this.isSaving = false;
            }
        }

        private async Task<bool> save(Settings settings)
        {
            using (Performance.Measure("saving global shortcuts"))
            {
                Utils.SetShortcutForShow(settings.ShowHideToggl);
                Utils.SetShortcutForStart(settings.ContinueStopTimer);
            }

            Toggl.SetDefaultProject(settings.DefaultProject.ProjectID, settings.DefaultProject.TaskID);
            Toggl.SetKeepEndTimeFixed(settings.KeepEndTimeFixed);
#if MS_STORE
            await RunOnStartup.TrySetRunOnStartup(settings.LaunchOnStartup);
#else
            Utils.SaveLaunchOnStartupRegistry(settings.LaunchOnStartup);
#endif

            // 镜像地址先落盘再生效：库端是全局状态，改了之后新推送的记录都会多推一份。
            // 下次启动时 StartUI 会从这个文件恢复。
            MirrorUrlStore.Save(settings.MirrorUrl);
            Toggl.SetMirrorUrl(settings.MirrorUrl);

            // 本地模式开关交给库端在下次启动时读取，所以这里只落盘。
            // 当前会话的同步线程状态不随之改变，避免中途切换导致数据半同步。
            // 注意：这里不能访问 UI 控件，本方法运行在后台线程上。
            Toggl.SetLocalMode(settings.LocalMode);

            return Toggl.SetSettings(settings.TogglSettings);
        }

        private Settings createSettingsFromUI()
        {
            var isRemindDayChecked = daysOfWeekSelector.GetSelection();

            var settings = new Toggl.TogglSettingsView
            {
                #region general

                UseIdleDetection = isChecked(this.idleDetectionCheckBox),
                IdleMinutes = toLong(this.idleDetectionDurationTextBox.Text),

                StopTimerOnIdle = isChecked(this.stopTimerOnIdleCheckBox),
                StopTimerOnIdleMinutes = Math.Max(1, toLong(this.stopTimerOnIdleMinutesTextBox.Text)),

                RecordTimeline = isChecked(this.recordTimelineCheckBox),
                OnTop = isChecked(this.onTopCheckBox),

                Pomodoro = isChecked(this.enablePomodoroCheckBox),
                PomodoroMinutes = toLong(this.pomodoroTimerDuration.Text),

                PomodoroBreak = isChecked(this.enablePomodoroBreakCheckBox),
                PomodoroBreakMinutes = toLong(this.pomodoroBreakTimerDuration.Text),

                StopEntryOnShutdownSleep = isChecked(this.onStopEntryCheckBox),
                ColorTheme = (byte)this.themeComboBox.SelectedIndex,

                #endregion

                #region proxy

                AutodetectProxy = isChecked(this.useSystemProxySettingsCheckBox),
                UseProxy = isChecked(this.useProxyCheckBox),
                ProxyHost = this.proxyHostTextBox.Text,
                ProxyPort = toULong(this.proxyPortTextBox.Text),
                ProxyUsername = this.proxyUsernameTextBox.Text,
                ProxyPassword = this.proxyPasswordBox.Password,
                ForceIgnoreCert = isChecked(this.ignoreCertificateToggleSwitch),

                #endregion

                #region auto tracker

                Autotrack = isChecked(this.enableAutotrackerCheckbox),
                StartAutotrackerWithoutSuggestions = isChecked(this.startTrackingWithoutSuggestionCheckbox),

                #endregion

                #region reminder

                Reminder = isChecked(this.remindToTrackCheckBox),
                ReminderMinutes = toLong(this.remindToTrackIntervalTextBox.Text),
                RemindStarts = this.reminderStartTimeTextBox.Text,
                RemindEnds = this.reminderEndTimeTextBox.Text,

                RemindMon = isRemindDayChecked[DayOfWeek.Monday],
                RemindTue = isRemindDayChecked[DayOfWeek.Tuesday],
                RemindWed = isRemindDayChecked[DayOfWeek.Wednesday],
                RemindThu = isRemindDayChecked[DayOfWeek.Thursday],
                RemindFri = isRemindDayChecked[DayOfWeek.Friday],
                RemindSat = isRemindDayChecked[DayOfWeek.Saturday],
                RemindSun = isRemindDayChecked[DayOfWeek.Sunday],

                #endregion
            };

            return new Settings
            {
                TogglSettings = settings,
                MirrorUrl = this.mirrorUrlTextBox.Text,
                // 在 UI 线程上取值：save() 跑在 Task.Run 的后台线程里，
                // 在那里访问 ToggleSwitch 这类 DependencyObject 会抛
                // InvalidOperationException（Dispatcher.VerifyAccess）。
                LocalMode = isChecked(this.localModeCheckBox),
                DefaultProject = this.selectedDefaultProject,
                KeepEndTimeFixed = isChecked(this.keepEndTimeFixedCheckbox),
                LaunchOnStartup = isChecked(this.launchOnStartupCheckBox),
                ContinueStopTimer = ViewModel.GetContinueStopTimerIfChanged(),
                ShowHideToggl = ViewModel.GetShowHideTogglIfChanged()
            };
        }

        class Settings
        {
            public Toggl.TogglSettingsView TogglSettings { get; set; }
            public string MirrorUrl { get; set; }
            public bool LocalMode { get; set; }
            public Toggl.TogglAutocompleteView DefaultProject { get; set; }
            public bool KeepEndTimeFixed { get; set; }
            public bool LaunchOnStartup { get; set; }
            public HotKey ShowHideToggl { get; set; }
            public HotKey ContinueStopTimer { get; set; }
        }

        #endregion

        #region project auto completion

        private void defaultProjectTextBox_OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (this.defaultProjectTextBox.Text == "")
            {
                this.selectDefaultProject(null);
            }
            else if (!string.IsNullOrEmpty(this.selectedDefaultProject.ProjectLabel))
            {
                this.selectDefaultProject(this.selectedDefaultProject);
            }
        }

        private void defaultProjectAutoComplete_OnConfirmCompletion(object sender, IAutoCompleteItem e)
        {
            var asProjectItem = e as IModelItem<Toggl.TogglAutocompleteView>;
            if (asProjectItem == null)
                return;

            var item = asProjectItem.Model;

            this.selectDefaultProject(item);
            this.defaultProjectTextBox.CaretIndex = this.defaultProjectTextBox.Text.Length;
        }

        private void defaultProjectAutoComplete_OnConfirmWithoutCompletion(object sender, string e)
        {
            this.selectDefaultProject(null);
        }

        private void selectDefaultProject(Toggl.TogglAutocompleteView? item)
        {
            var project = item ?? default(Toggl.TogglAutocompleteView);
            this.selectedDefaultProject = project;
            this.defaultProjectTextBox.SetText(project.ProjectLabel, project.TaskLabel);
            this.defaultProjectColorCircle.Background = Utils.AdaptedProjectColorBrushFromString(project.ProjectColor);
            this.defaultProjectTextBox.CaretIndex = this.defaultProjectTextBox.Text.Length;
        }

        private void selectDefaultProjectFromSettings()
        {
            var projectID = Toggl.GetDefaultProjectId();
            var taskID = Toggl.GetDefaultTaskId();

            var project = default(Toggl.TogglAutocompleteView);

            if (this.knownProjects != null)
            {
                project = this.knownProjects
                    .FirstOrDefault(p => p.ProjectID == projectID && p.TaskID == taskID);
            }

            if (project.ProjectID != projectID || project.TaskID != taskID)
            {
                project = new Toggl.TogglAutocompleteView
                {
                    ProjectLabel = Toggl.GetDefaultProjectName(),
                    ProjectID = projectID,
                    TaskID = taskID,
                };
            }

            this.selectDefaultProject(project);
        }

        #endregion
    }
}
