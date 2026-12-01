using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Duet
{
    public sealed class SettingRowGrid : Grid
    {
        Thickness margin;
        bool marginKept;

        FrameworkElement Label => (FrameworkElement)InternalChildren[0];

        FrameworkElement Control => (FrameworkElement)InternalChildren[1];

        double ControlWidth()
        {
            if (!marginKept)
            {
                margin = Control.Margin;
                marginKept = true;
            }
            Control.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return Control.DesiredSize.Width - Control.Margin.Left - Control.Margin.Right + margin.Left + margin.Right;
        }

        IEnumerable<SettingRowGrid> Rows()
        {
            DependencyObject scope = this;
            while (scope != null && !(bool)scope.GetValue(IsSharedSizeScopeProperty)) scope = VisualTreeHelper.GetParent(scope);
            return scope == null ? new[] { this } : Within(scope);
        }

        static IEnumerable<SettingRowGrid> Within(DependencyObject parent)
        {
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                var child = VisualTreeHelper.GetChild(parent, index);
                if (child is SettingRowGrid row) yield return row;
                else foreach (var inner in Within(child)) yield return inner;
            }
        }

        protected override Size MeasureOverride(Size available)
        {
            Label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var stacked = !double.IsInfinity(available.Width) && Label.DesiredSize.Width + Rows().Max(row => row.ControlWidth()) > available.Width;
            SetRow(Control, stacked ? 1 : 0);
            SetColumn(Control, stacked ? 0 : 1);
            SetColumnSpan(Control, stacked ? 2 : 1);
            Control.Margin = stacked ? new Thickness(0, 8, 0, 0) : margin;
            ColumnDefinitions[1].SharedSizeGroup = stacked ? null : "Control";
            return base.MeasureOverride(available);
        }
    }
}
