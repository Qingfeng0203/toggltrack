using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TogglDesktop
{
    public class TodayTask
    {
        public ulong TaskId { get; set; }
        public string TaskName { get; set; }
        public string TaskContent { get; set; }
        public ulong ProjectId { get; set; }
        public string ProjectName { get; set; }
        public string TaskClass { get; set; }
        public string Status { get; set; }

        public string Subtitle
        {
            get
            {
                var parts = new List<string>();
                if (!string.IsNullOrEmpty(ProjectName)) parts.Add(ProjectName);
                if (!string.IsNullOrEmpty(TaskClass)) parts.Add(TaskClass);
                return parts.Count > 0 ? string.Join(" / ", parts) : "";
            }
        }
    }

    /// <summary>
    /// 今日任务列表（v2）：每天 7:00 / 应用首次启动时从 toggl_mirror_v2 拉取，
    /// 本地缓存到 %LOCALAPPDATA%\TogglDesktop\today-tasks.json。
    /// 数据源：daily-res-update-v2 每天 6:00 生成 → mirror 的 GET /v1/today_tasks 下发。
    /// 拉取失败静默降级（沿用本地缓存），不阻塞任何主流程。
    /// </summary>
    public static class TodayTasksStore
    {
        private const string CacheFileName = "today-tasks.json";
        private static readonly TimeSpan fetchTimeout = TimeSpan.FromSeconds(10);

        private static readonly List<TodayTask> tasks = new List<TodayTask>();
        private static string cacheDate = "";
        private static DateTime lastFailedFetch = DateTime.MinValue;

        /// <summary>当前任务列表（可能来自缓存或网络）。UI 线程订阅 Changed 后刷新。</summary>
        public static IReadOnlyList<TodayTask> Tasks => tasks;

        /// <summary>是否有可用数据（缓存或网络）。</summary>
        public static bool HasData => tasks.Count > 0;

        /// <summary>数据变化（新拉取/加载缓存）时触发，回调已在 UI 线程。</summary>
        public static event Action Changed = delegate { };

        /// <summary>当前是否正在计时（自动停止/手动开始均会更新）。</summary>
        public static bool IsRunning { get; private set; }

        static TodayTasksStore()
        {
            // 跟踪运行状态：主界面/迷你窗口/任务面板双击都依赖它做「先停再启」
            // 注意 TogglTimeEntryView 是 struct（不可与 null 比较），且该事件只在有计时运行时触发
            Toggl.OnRunningTimerState += te => IsRunning = true;
            Toggl.OnStoppedTimerState += () => IsRunning = false;
        }

        /// <summary>启动时调用：先读缓存立即可用，再后台拉新（需在 Toggl.StartUI 之后）。</summary>
        public static void Initialize()
        {
            loadCache();
            if (HasData)
            {
                // 缓存先上屏；网络拉取成功后会再次通知刷新
                onChanged();
            }
            RefreshAsync();
        }

        /// <summary>每分钟调用一次：当天 7:00 后若尚未拿到「今天日期」的任务 → 自动刷新。
        /// 以缓存日期与当天比较，天然支持跨日重置（昨天拉过今天仍会拉）。</summary>
        public static void CheckDailyRefresh()
        {
            var now = DateTime.Now;
            if (now.Hour < 7) return;
            if (cacheDate == now.ToString("yyyy-MM-dd")) return; // 已有今天的数据
            if ((now - lastFailedFetch).TotalMinutes < 60) return; // 失败后 1 小时内不重试
            RefreshAsync();
        }

        private static string cachePath()
        {
            return Path.Combine(Toggl.WritableAppDirPath, CacheFileName);
        }

        private static void loadCache()
        {
            try
            {
                if (!File.Exists(cachePath())) return;
                var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(
                    File.ReadAllText(cachePath()));
                if (data == null) return;
                var date = asString(data, "date");
                if (!string.IsNullOrEmpty(date)) cacheDate = date;
                fillFrom(data);
            }
            catch (Exception e)
            {
                Toggl.Debug("TodayTasks: 读缓存失败 " + e.Message);
            }
        }

        private static void saveCache(string date, string rawJson)
        {
            try
            {
                File.WriteAllText(cachePath(), rawJson);
                cacheDate = date;
            }
            catch (Exception e)
            {
                Toggl.Debug("TodayTasks: 写缓存失败 " + e.Message);
            }
        }

        private static void fillFrom(Dictionary<string, object> data)
        {
            var newTasks = new List<TodayTask>();
            // 注意：JavaScriptSerializer 把 JSON 数组反序列化为 ArrayList（非泛型 IEnumerable），
            // 不是 object[]，因此不能用 IEnumerable<object> 模式匹配，否则永远匹配不到（实测踩坑）。
            if (data.TryGetValue("tasks", out var rowsObj) && rowsObj is System.Collections.IEnumerable rows)
            {
                foreach (var row in rows)
                {
                    var d = row as Dictionary<string, object>;
                    if (d == null) continue;
                    var t = new TodayTask
                    {
                        TaskName = asString(d, "task_name"),
                        TaskContent = asString(d, "task_content"),
                        ProjectName = asString(d, "project_name"),
                        TaskClass = asString(d, "task_class"),
                        Status = asString(d, "status"),
                    };
                    if (string.IsNullOrEmpty(t.TaskName)) continue;
                    t.TaskId = asUlong(d, "task_id");
                    t.ProjectId = asUlong(d, "project_id");
                    newTasks.Add(t);
                }
            }
            tasks.Clear();
            tasks.AddRange(newTasks);
        }

        private static string asString(Dictionary<string, object> d, string key)
        {
            if (d.TryGetValue(key, out var v)) return v as string ?? "";
            return "";
        }

        private static ulong asUlong(Dictionary<string, object> d, string key)
        {
            if (!d.TryGetValue(key, out var v) || v == null) return 0;
            try
            {
                return Convert.ToUInt64(v);
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>向 mirror 拉取今日任务列表；成功则更新缓存并通知 UI。</summary>
        public static async void RefreshAsync()
        {
            try
            {
                var mirror = Toggl.GetMirrorUrl();
                if (string.IsNullOrEmpty(mirror))
                {
                    Toggl.Debug("TodayTasks: 未配置镜像地址，跳过拉取");
                    return;
                }
                if (!mirror.EndsWith("/")) mirror += "/";
                var url = mirror + "v1/today_tasks";

                await Task.Run(() =>
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    using (var client = new HttpClient { Timeout = fetchTimeout })
                    using (var resp = client.GetAsync(url).Result)
                    {
                        resp.EnsureSuccessStatusCode();
                        return resp.Content.ReadAsStringAsync().Result;
                    }
                })
                .ContinueWith(t =>
                {
                    if (t.IsFaulted || t.Result == null)
                    {
                        var msg = t.IsFaulted && t.Exception != null
                            ? t.Exception.GetBaseException().Message : "空响应";
                        Toggl.Debug("TodayTasks: 拉取失败 " + msg);
                        lastFailedFetch = DateTime.Now;
                        return;
                    }
                    try
                    {
                        var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(t.Result);
                        if (data == null)
                        {
                            Toggl.Debug("TodayTasks: 响应不是 JSON");
                            return;
                        }
                        fillFrom(data);
                        var date = asString(data, "date");
                        if (string.IsNullOrEmpty(date)) date = DateTime.Now.ToString("yyyy-MM-dd");
                        cacheDate = date; // 成功后记录数据日期，供 CheckDailyRefresh 跨日判断
                        saveCache(date, t.Result);
                        Toggl.Debug("TodayTasks: 拉取成功，共 " + tasks.Count + " 个任务");
                        onChanged();
                    }
                    catch (Exception e)
                    {
                        Toggl.Debug("TodayTasks: 解析失败 " + e.Message);
                        lastFailedFetch = DateTime.Now;
                    }
                }, TaskScheduler.FromCurrentSynchronizationContext());
            }
            catch (Exception e)
            {
                Toggl.Debug("TodayTasks: 拉取异常 " + e.Message);
            }
        }

        private static void onChanged()
        {
            try
            {
                Changed();
            }
            catch (Exception e)
            {
                Toggl.Debug("TodayTasks: 通知 UI 失败 " + e.Message);
            }
        }

        /// <summary>
        /// 双击今日任务的统一入口：正在计时则先停当前（走原有镜像推送链路），
        /// 然后以任务名启动新计时。preventOnApp=true 时不弹主窗口（迷你窗口场景）。
        /// </summary>
        public static void StartOrSwitch(TodayTask task, bool preventOnApp)
        {
            if (task == null || string.IsNullOrEmpty(task.TaskName)) return;
            try
            {
                if (IsRunning)
                {
                    Toggl.Stop(preventOnApp);
                    IsRunning = false;
                }
                Toggl.Start(task.TaskName, "", 0, 0, "", "", preventOnApp);
            }
            catch (Exception e)
            {
                Toggl.Debug("TodayTasks: 启动计时失败 " + e.Message);
            }
        }
    }
}
