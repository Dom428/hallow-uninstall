// Hallow Uninstall - Font Awesome icons (path data in Icons.g.cs). Buttons get their icon from their label,
// so a label that changes ("Pause history" -> "Resume history") changes its icon too.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HallowUninstall
{
    public static partial class Icons
    {
        static readonly Dictionary<string, Geometry> cache = new Dictionary<string, Geometry>();

        // exact label -> icon
        static readonly Dictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "Cancel", "xmark" }, { "x", "xmark" }, { "Close", "xmark" }, { "OK", "check" }, { "Settings", "gear" }, { "Check for updates", "arrows-rotate" },
            { "Updating...", "spinner" }, { "Crash reports", "folder-open" }, { "Uninstall", "trash-can" }, { "Uninstall...", "trash-can" }, { "Rescan", "arrows-rotate" },
            { "Scan for leftovers", "magnifying-glass" }, { "Scan now", "magnifying-glass" }, { "Remove selected", "broom" }, { "Remove ticked", "broom" }, { "Done", "check" },
            { "Restore registry backup", "rotate-left" }, { "Open Recycle Bin", "trash-can-arrow-up" }, { "Open backups folder", "folder-open" }, { "Open folder", "folder-open" },
            { "Tick all high-confidence", "square-check" }, { "Untick all", "xmark" }, { "Stop waiting", "hourglass-half" }, { "Show details", "chevron-down" }, { "Hide details", "chevron-right" },
            { "Skip leftovers", "xmark" }, { "Back", "chevron-right" }, { "Open the data folder", "folder-open" },
            { "More", "ellipsis" }, { "Remove", "broom" }, { "Restore", "rotate-left" }, { "Close anyway", "xmark" },
            { "Skip", "ban" }, { "Skipped", "ban" }, { "Skip to leftovers", "broom" }, { "Leftovers", "broom" }, { "Cancel the rest", "xmark" }, { "Cancelling after this app", "hourglass-half" },
            { "History", "clock-rotate-left" },
        };
        static readonly string[][] Prefixes = { new[] { "Update", "download" }, new[] { "Remove ", "broom" }, new[] { "Uninstall ", "trash-can" } };
        public static string ForLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            string n; if (Labels.TryGetValue(label.Trim(), out n)) return n;
            foreach (var p in Prefixes) if (label.StartsWith(p[0], StringComparison.OrdinalIgnoreCase)) return p[1];
            return null;
        }
        public static bool Has(string name) { return name != null && Data.ContainsKey(name); }

        public static Geometry Get(string name)
        {
            if (name == null) return null;
            Geometry g;
            if (!cache.TryGetValue(name, out g))
            {
                string d; if (!Data.TryGetValue(name, out d)) return null;
                g = Geometry.Parse(d); g.Freeze(); cache[name] = g;
            }
            return g;
        }

        // A standalone icon.
        public static FrameworkElement Make(string name, double size, Brush fill)
        {
            return new Path { Data = Get(name), Fill = fill, Stretch = Stretch.Uniform, Width = size, Height = size, SnapsToDevicePixels = true };
        }
        // Icon + text for places that aren't styled buttons.
        public static FrameworkElement WithText(string name, string text, double size, Brush fill)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Make(name, size, fill); ic.Margin = new Thickness(0, 0, 7, 0); ic.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(ic); sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            return sp;
        }
    }

    // Used by the button styles in Theme.xaml.
    public class IconConv : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.Get(Icons.ForLabel(v as string)); }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class IconVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.ForLabel(v as string) != null ? Visibility.Visible : Visibility.Collapsed; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class IconGap : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { var s = v as string; return s != null && s.Length > 1 ? new Thickness(0, 0, 7, 0) : new Thickness(0); }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class LabelVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { var s = v as string; return s != null && s.Length == 1 && Icons.ForLabel(s) != null ? Visibility.Collapsed : Visibility.Visible; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
}
