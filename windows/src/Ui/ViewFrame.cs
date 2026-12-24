namespace Duet
{
    static class ViewFrame
    {
        public static string Xaml(string title, string body, string primary = null, bool wide = false) =>
            (wide ? "<DockPanel>" : "<duet:PageColumn>") + @"
  <DockPanel x:Name='TitleRow' " + (wide ? "DockPanel.Dock='Top' " : "") + @"Height='40' Margin='0,0,0,20'>"
            + (primary == null ? "" : "<Button x:Name='" + primary + "' DockPanel.Dock='Right' Style='{DynamicResource AccentButton}' VerticalAlignment='Center' Margin='8,0,0,0'/>")
            + "<TextBlock x:Name='TitleText' Style='{DynamicResource Title}' Text='" + title + @"' VerticalAlignment='Center'/>
  </DockPanel>
  <DockPanel x:Name='StatusLine' " + (wide ? "DockPanel.Dock='Top' " : "") + @"Margin='0,0,0,16' Visibility='Collapsed'><Ellipse x:Name='StateDot' DockPanel.Dock='Left' Width='8' Height='8' Margin='0,0,10,0' VerticalAlignment='Center'/><TextBlock x:Name='StatusText' Style='{DynamicResource Body}' VerticalAlignment='Center'/></DockPanel>
  <ContentControl x:Name='EmptyState' " + (wide ? "DockPanel.Dock='Top' " : "") + @"Style='{DynamicResource Empty}' Padding='0,64' Visibility='Collapsed'/>
  <" + (wide ? "StackPanel" : "duet:SectionFlow") + " x:Name='Body'>"
            + body + "</" + (wide ? "StackPanel" : "duet:SectionFlow") + ">" + (wide ? "</DockPanel>" : "</duet:PageColumn>");

        public static string Sheet(string rows) => "<Border Style='{DynamicResource SettingsSheet}'><StackPanel Grid.IsSharedSizeScope='True'>" + rows + "</StackPanel></Border>";

        public static string SettingRow(string label, string control, bool last = false) =>
            LabelledRow("<TextBlock Style='{DynamicResource SettingLabel}' Text='" + label + "'/>", control, last);

        public static string LabelledRow(string label, string control, bool last = false) =>
            "<Border Style='{DynamicResource SettingRow}'" + (last ? " BorderThickness='0'" : "") + "><duet:SettingRowGrid><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='Auto' SharedSizeGroup='Control'/></Grid.ColumnDefinitions><Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>" + label + control + "</duet:SettingRowGrid></Border>";

        public static string SwitchRow(string name, string label, string detail = null, bool last = false, string below = null) =>
            "<Border Style='{DynamicResource SettingRow}'" + (last ? " BorderThickness='0'" : "") + "><StackPanel><ToggleButton x:Name='" + name + "' Style='{DynamicResource Switch}' Margin='0' Content='" + label + "'" + (detail == null ? "" : " Tag='" + detail + "'") + "/>" + below + "</StackPanel></Border>";

        public static string More(string rows) =>
            "<Expander Style='{DynamicResource Disclosure}' Header='More options' Margin='0,14'><StackPanel Grid.IsSharedSizeScope='True'>" + rows + "</StackPanel></Expander>";

        public static string Segments(string name, int rows = 1) =>
            "<Border Grid.Column='1' Style='{DynamicResource SegmentGroup}' Margin='12,0,0,0' HorizontalAlignment='Stretch' VerticalAlignment='Center'><UniformGrid x:Name='" + name + "' Rows='" + rows + "'/></Border>";
    }
}
