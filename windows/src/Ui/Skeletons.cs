using System.Linq;

namespace Duet
{
    static class Skeletons
    {
        static string Line(int width, string height) => "<Grid><Grid.ColumnDefinitions><ColumnDefinition Width='" + width + "*'/><ColumnDefinition Width='" + (260 - width) + "*'/></Grid.ColumnDefinitions><Border Style='{DynamicResource Skeleton}'" + height + "/></Grid>";

        public static string Rows(string name, int rows) => "<StackPanel x:Name='" + name + "' Visibility='Collapsed'>"
            + string.Concat(Enumerable.Range(0, rows).Select(i => "<StackPanel Margin='10,8,10,6'>" + Line(120 + i * 17 % 60, "") + Line(180 + i * 23 % 70, " Height='10'") + "</StackPanel>"))
            + "</StackPanel>";
    }
}
