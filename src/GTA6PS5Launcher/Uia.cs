using System;
using System.Windows.Automation;

namespace Gta6Ps5Launcher
{
    // SmoovPlay's launcher exposes its buttons through UI Automation, so it can be driven without the mouse.
    internal static class Uia
    {
        static AutomationElement Find(int pid, string automationId)
        {
            try
            {
                var windows = AutomationElement.RootElement.FindAll(TreeScope.Children,
                    new PropertyCondition(AutomationElement.ProcessIdProperty, pid));
                var byId = new PropertyCondition(AutomationElement.AutomationIdProperty, automationId);
                foreach (AutomationElement w in windows)
                {
                    var e = w.FindFirst(TreeScope.Descendants, byId);
                    if (e != null) return e;
                }
            }
            catch (Exception) { }
            return null;
        }

        public static string Name(int pid, string automationId)
        {
            var e = Find(pid, automationId);
            if (e == null) return null;
            try { return e.Current.Name; }
            catch (Exception) { return null; }
        }

        public static bool Invoke(int pid, string automationId)
        {
            var e = Find(pid, automationId);
            if (e == null) return false;
            try
            {
                if (e.TryGetCurrentPattern(InvokePattern.Pattern, out object p)) { ((InvokePattern)p).Invoke(); return true; }
            }
            catch (Exception) { }
            return false;
        }

        public static bool Select(int pid, string automationId)
        {
            var e = Find(pid, automationId);
            if (e == null) return false;
            try
            {
                if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object p))
                {
                    var s = (SelectionItemPattern)p;
                    if (!s.Current.IsSelected) s.Select();
                    return true;
                }
            }
            catch (Exception) { }
            return false;
        }
    }
}
