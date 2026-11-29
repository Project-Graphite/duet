namespace Duet
{
    static class ViewFrame
    {
        public static string Xaml(string title, string body, string primary = null, string settings = null, string settingsLabel = null) => @"
<DockPanel>
  <DockPanel DockPanel.Dock='Top' Height='40' Margin='0,0,0,20'>"
            + (settings == null ? "" : "<ToggleButton x:Name='SettingsButton' DockPanel.Dock='Right' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Settings}' Margin='8,0,0,0' ToolTip='" + (settingsLabel ?? title + " settings") + "' AutomationProperties.Name='" + (settingsLabel ?? title + " settings") + "'/>")
            + (primary == null ? "" : "<Button x:Name='" + primary + "' DockPanel.Dock='Right' Style='{DynamicResource AccentButton}' VerticalAlignment='Center' Margin='8,0,0,0'/>")
            + "<TextBlock Style='{DynamicResource Title}' Text='" + title + @"' VerticalAlignment='Center'/>
  </DockPanel>"
            + (settings == null ? "" : "<Border x:Name='SettingsPanel' DockPanel.Dock='Top' Style='{DynamicResource SettingsSheet}' Visibility='Collapsed'><StackPanel>" + settings + "</StackPanel></Border>")
            + @"
  <TextBlock x:Name='ErrorLine' DockPanel.Dock='Top' Style='{DynamicResource Body}' Foreground='{DynamicResource Danger}' Margin='0,0,0,12' Visibility='Collapsed'/>
  <ContentControl x:Name='EmptyState' DockPanel.Dock='Top' Style='{DynamicResource Empty}' Visibility='Collapsed'/>
  <StackPanel x:Name='Body'>" + body + @"</StackPanel>
</DockPanel>";

        public static string SettingRow(string label, string control, bool last = false) =>
            "<Border Style='{DynamicResource SettingRow}'" + (last ? " BorderThickness='0'" : "") + "><DockPanel><TextBlock DockPanel.Dock='Left' Style='{DynamicResource SettingLabel}' Text='" + label + "'/>" + control + "</DockPanel></Border>";

        public const string StatusLine =
            "<DockPanel x:Name='StatusLine'><Ellipse x:Name='StateDot' DockPanel.Dock='Left' Width='8' Height='8' Margin='0,0,10,0' VerticalAlignment='Center'/><TextBlock x:Name='StatusText' Style='{DynamicResource Body}' VerticalAlignment='Center'/></DockPanel>";

        public static string Segments(string name) =>
            "<Border DockPanel.Dock='Right' Style='{DynamicResource SegmentGroup}' Margin='12,0,0,0' HorizontalAlignment='Right' VerticalAlignment='Center'><StackPanel x:Name='" + name + "' Orientation='Horizontal'/></Border>";
    }
}
