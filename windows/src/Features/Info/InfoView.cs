using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    sealed class InfoView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Phone", @"
  <StackPanel x:Name='Loading'>
    <TextBlock Style='{DynamicResource Lead}' Text='Getting details from your phone…'/>
    <Border Style='{DynamicResource Panel}'><StackPanel>
      <Border Style='{DynamicResource Skeleton}' Width='120' HorizontalAlignment='Left'/>
      <Border Style='{DynamicResource Skeleton}'/>
      <Border Style='{DynamicResource Skeleton}' Margin='0'/>
    </StackPanel></Border>
    <Border Style='{DynamicResource Panel}'><StackPanel>
      <Border Style='{DynamicResource Skeleton}' Width='160' HorizontalAlignment='Left'/>
      <Border Style='{DynamicResource Skeleton}'/>
      <Border Style='{DynamicResource Skeleton}' Margin='0'/>
    </StackPanel></Border>
  </StackPanel>
  <duet:SectionFlow x:Name='Groups'/>");

        readonly InfoFeature info;

        public InfoView(PhoneLink link, InfoFeature info) : base(link, new Feature[] { info }, Layout)
        {
            this.info = info;
        }

        static Dictionary<string, object> Part(Dictionary<string, object> message, string key) => message.TryGetValue(key, out var part) ? part as Dictionary<string, object> : null;

        static double? Number(Dictionary<string, object> part, string key) => part != null && part.TryGetValue(key, out var value) && (value is int || value is long || value is decimal || value is double) ? Convert.ToDouble(value) : (double?)null;

        static string Bytes(double? bytes) => bytes == null ? null : bytes >= 1e9 ? (bytes.Value / 1e9).ToString("0.0") + " GB" : (bytes.Value / 1e6).ToString("0") + " MB";

        static string FreeOf(Dictionary<string, object> part) => Number(part, "free") == null || Number(part, "total") == null ? null : Bytes(Number(part, "free")) + " free of " + Bytes(Number(part, "total"));

        static string Duration(double? seconds)
        {
            if (seconds == null || seconds < 0 || seconds > TimeSpan.MaxValue.TotalSeconds / 2) return null;
            var span = TimeSpan.FromSeconds(seconds.Value);
            return span.TotalDays >= 1 ? (int)span.TotalDays + " d " + span.Hours + " h" : span.Hours + " h " + span.Minutes + " min";
        }

        static string Health(string health) => health == "good" ? "Good" : health == "overheat" ? "Overheating" : health == "cold" ? "Too cold" : health == "dead" ? "Dead" : health == "over-voltage" ? "Over voltage" : null;

        static string Network(string type) => type == "wifi" ? "Wi-Fi" : type == "cellular" ? "Mobile data" : type == "ethernet" ? "Ethernet" : type == "none" ? "None" : null;

        public override void Render()
        {
            var phone = info.Phone;
            ShowEmpty(phone == null && !Link.IsConnected ? "Connect your phone to see its details" : null, null, "Phone");
            Show("Loading", phone == null);
            var groups = Find<Panel>("Groups");
            groups.Children.Clear();
            if (phone == null) return;
            var battery = Part(phone, "battery");
            var display = Part(phone, "display");
            var network = Part(phone, "network");
            Group(groups, "Device", Tuple.Create("Model", phone.Str("model")), Tuple.Create("Android", phone.Str("android")), Tuple.Create("Security update", phone.Str("securityPatch")),
                Tuple.Create("Duet", phone.Str("app")), Tuple.Create("Up for", Duration(Number(phone, "uptimeSeconds"))),
                Tuple.Create("Safe for banking apps", Link.BankingSafe.Value is bool safe ? (safe ? "On" : "Off") : null));
            Group(groups, "Battery", Tuple.Create("Level", Number(battery, "level") == null ? null : Number(battery, "level") + "%"), Tuple.Create("Charging", battery == null || !battery.ContainsKey("charging") ? null : battery.Bool("charging") ? "Yes" : "No"),
                Tuple.Create("Temperature", Number(battery, "temperature")?.ToString("0.0") + (Number(battery, "temperature") == null ? null : " °C")), Tuple.Create("Health", Health(battery?.Str("health"))));
            Group(groups, "Storage and memory", Tuple.Create("Storage", FreeOf(Part(phone, "storage"))), Tuple.Create("Memory", FreeOf(Part(phone, "memory"))));
            Group(groups, "Display", Tuple.Create("Size", Number(display, "width") == null || Number(display, "height") == null ? null : Number(display, "width") + " × " + Number(display, "height")),
                Tuple.Create("Refresh rate", Number(display, "refresh") == null ? null : Number(display, "refresh") + " Hz"));
            Group(groups, "Network", Tuple.Create("Type", Network(network?.Str("type"))), Tuple.Create("Address", network?.Str("address")), Tuple.Create("Link speed", Number(network, "linkMbps") == null ? null : Number(network, "linkMbps") + " Mbps"));
        }

        void Group(Panel groups, string title, params Tuple<string, string>[] rows)
        {
            var shown = rows.Where(row => !string.IsNullOrEmpty(row.Item2)).ToList();
            if (shown.Count == 0) return;
            var body = new StackPanel();
            body.Children.Add(new TextBlock { Text = title, Style = Look("BodyStrong"), Margin = new Thickness(0, 0, 0, 8) });
            foreach (var row in shown)
            {
                var line = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                var value = new TextBlock { Text = row.Item2, Style = Look("Body"), TextAlignment = TextAlignment.Right };
                DockPanel.SetDock(value, Dock.Right);
                line.Children.Add(value);
                line.Children.Add(new TextBlock { Text = row.Item1, Style = Look("Muted"), VerticalAlignment = VerticalAlignment.Center });
                body.Children.Add(line);
            }
            groups.Children.Add(new Border { Style = Look("Panel"), Child = body });
        }
    }
}