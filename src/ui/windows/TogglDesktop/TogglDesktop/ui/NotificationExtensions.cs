using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using Hardcodet.Wpf.TaskbarNotification;

namespace TogglDesktop
{
    public static class NotificationExtensions
    {
        public static bool ShowNotification(this TaskbarIcon icon, UIElement element, PopupAnimation animation,
            TimeSpan? timeout = null)
        {
            try
            {
                icon.ShowCustomBalloon(element, animation, (int?)timeout?.TotalMilliseconds);
            }
            catch (Exception)
            {
                // Bugsnag 上报已移除（内网环境），气泡通知失败仅返回 false
                return false;
            }

            return true;
        }
    }
}