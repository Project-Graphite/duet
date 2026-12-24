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
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <StackPanel x:Name='Loading'>
        <Border Style='{DynamicResource Skeleton}' Width='120' HorizontalAlignment='Left'/>
        <Border Style='{DynamicResource Skeleton}'/>
        <Border Style='{DynamicResource Skeleton}' Margin='0'/>
      </StackPanel>
      <TextBlock x:Name='Waiting' Style='{DynamicResource Muted}' Text='Connect your phone to see this.'/>
      <Expander x:Name='Facts' Style='{DynamicResource Disclosure}' Header='Details'><StackPanel x:Name='Rows'/></Expander>
    </StackPanel>
  </Border>");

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
            Show("Loading", phone == null && Link.IsConnected);
            Show("Waiting", phone == null && !Link.IsConnected);
            Show("Facts", phone != null);
            var rows = Find<Panel>("Rows");
            rows.Children.Clear();
            if (phone == null) return;
            var battery = Part(phone, "battery");
            var display = Part(phone, "display");
            var network = Part(phone, "network");
            Add(rows, null, Tuple.Create("Model", phone.Str("model")), Tuple.Create("Android", phone.Str("android")), Tuple.Create("Security update", phone.Str("securityPatch")),
                Tuple.Create("Duet", phone.Str("app")), Tuple.Create("Up for", Duration(Number(phone, "uptimeSeconds"))),
                Tuple.Create("Safe for banking apps", Link.BankingSafe.Value is bool safe ? (safe ? "On" : "Off") : null));
            Add(rows, "Battery and storage", Tuple.Create("Level", Number(battery, "level") == null ? null : Number(battery, "level") + "%"), Tuple.Create("Charging", battery == null || !battery.ContainsKey("charging") ? null : battery.Bool("charging") ? "Yes" : "No"),
                Tuple.Create("Temperature", Number(battery, "temperature")?.ToString("0.0") + (Number(battery, "temperature") == null ? null : " °C")), Tuple.Create("Health", Health(battery?.Str("health"))),
                Tuple.Create("Storage", FreeOf(Part(phone, "storage"))), Tuple.Create("Memory", FreeOf(Part(phone, "memory"))));
            Add(rows, "Display and network", Tuple.Create("Size", Number(display, "width") == null || Number(display, "height") == null ? null : Number(display, "width") + " × " + Number(display, "height")),
                Tuple.Create("Refresh rate", Number(display, "refresh") == null ? null : Number(display, "refresh") + " Hz"),
                Tuple.Create("Network type", Network(network?.Str("type"))), Tuple.Create("Address", network?.Str("address")), Tuple.Create("Link speed", Number(network, "linkMbps") == null ? null : Number(network, "linkMbps") + " Mbps"));
        }

        void Add(Panel rows, string title, params Tuple<string, string>[] all)
        {
            var known = all.Where(row => !string.IsNullOrEmpty(row.Item2)).ToList();
            if (title != null && known.Count > 0) rows.Children.Add(new TextBlock { Text = title, Style = Look("Section"), Margin = new Thickness(0, 16, 0, 4) });
            foreach (var row in known)
            {
                var line = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                var value = new TextBlock { Text = row.Item2, Style = Look("Body"), TextAlignment = TextAlignment.Right };
                DockPanel.SetDock(value, Dock.Right);
                line.Children.Add(value);
                line.Children.Add(new TextBlock { Text = row.Item1, Style = Look("Muted"), VerticalAlignment = VerticalAlignment.Center });
                rows.Children.Add(line);
            }
        }
    }
}
