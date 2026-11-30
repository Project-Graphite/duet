namespace Duet
{
    static class ViewFrame
    {
        public static string Xaml(string title, string body, string primary = null, string settings = null, string settingsLabel = null, bool wide = false) => @"
<DockPanel>
  <Grid DockPanel.Dock='Top'>
    <Grid.ColumnDefinitions><ColumnDefinition" + (wide ? "" : " x:Name='HeaderColumn' MaxWidth='760'") + @"/></Grid.ColumnDefinitions>
    <StackPanel>
  <DockPanel Height='40' Margin='0,0,0,20'>"
            + (settings == null ? "" : "<ToggleButton x:Name='SettingsButton' DockPanel.Dock='Right' Style='{DynamicResource IconTile}' duet:Design.Glyph='{DynamicResource Icon.Settings}' Margin='8,0,0,0' ToolTip='" + (settingsLabel ?? title + " settings") + "' AutomationProperties.Name='" + (settingsLabel ?? title + " settings") + "'/>")
            + (primary == null ? "" : "<Button x:Name='" + primary + "' DockPanel.Dock='Right' Style='{DynamicResource AccentButton}' VerticalAlignment='Center' Margin='8,0,0,0'/>")
            + "<TextBlock Style='{DynamicResource Title}' Text='" + title + @"' VerticalAlignment='Center'/>
  </DockPanel>"
            + (settings == null ? "" : "<Grid><Grid.ColumnDefinitions><ColumnDefinition MaxWidth='760'/></Grid.ColumnDefinitions><Border x:Name='SettingsPanel' Style='{DynamicResource SettingsSheet}' Visibility='Collapsed'><StackPanel Grid.IsSharedSizeScope='True'>" + settings + "</StackPanel></Border></Grid>")
            + @"
  <TextBlock x:Name='ErrorLine' Style='{DynamicResource Body}' Foreground='{DynamicResource Danger}' Margin='0,0,0,12' Visibility='Collapsed'/>
  <DockPanel x:Name='StatusLine' Margin='0,0,0,16' Visibility='Collapsed'><Ellipse x:Name='StateDot' DockPanel.Dock='Left' Width='8' Height='8' Margin='0,0,10,0' VerticalAlignment='Center'/><TextBlock x:Name='StatusText' Style='{DynamicResource Body}' VerticalAlignment='Center'/></DockPanel>
  <ContentControl x:Name='EmptyState' Style='{DynamicResource Empty}' Padding='0,64' Visibility='Collapsed'/>
    </StackPanel>
  </Grid>
  <" + (wide ? "StackPanel" : "duet:SectionFlow HorizontalAlignment='Left'") + " x:Name='Body'>" + body + "</" + (wide ? "StackPanel" : "duet:SectionFlow") + @">
</DockPanel>";

        public static string Sheet(string rows) => "<Border Style='{DynamicResource SettingsSheet}'><StackPanel Grid.IsSharedSizeScope='True'>" + rows + "</StackPanel></Border>";

        public static string SettingRow(string label, string control, bool last = false) =>
            "<Border Style='{DynamicResource SettingRow}'" + (last ? " BorderThickness='0'" : "") + "><Grid><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='Auto' SharedSizeGroup='Control'/></Grid.ColumnDefinitions><TextBlock Style='{DynamicResource SettingLabel}' Text='" + label + "'/>" + control + "</Grid></Border>";

        public static string SwitchRow(string name, string label, string detail = null, bool last = false, string below = null) =>
            "<Border Style='{DynamicResource SettingRow}'" + (last ? " BorderThickness='0'" : "") + "><StackPanel><ToggleButton x:Name='" + name + "' Style='{DynamicResource Switch}' Margin='0' Content='" + label + "'" + (detail == null ? "" : " Tag='" + detail + "'") + "/>" + below + "</StackPanel></Border>";

        public static string Segments(string name) =>
            "<Border Grid.Column='1' Style='{DynamicResource SegmentGroup}' Margin='12,0,0,0' HorizontalAlignment='Stretch' VerticalAlignment='Center'><UniformGrid x:Name='" + name + "' Rows='1'/></Border>";
    }
}
