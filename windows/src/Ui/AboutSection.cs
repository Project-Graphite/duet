using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    sealed class AboutSection : Page
    {
        const string Layout = @"
<StackPanel>
  <StackPanel x:Name='SectionsHost'/>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock x:Name='VersionText' Style='{DynamicResource Headline}'/>
      <TextBlock x:Name='LicenceText' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>
      <WrapPanel Margin='0,16,0,0'>
        <Button x:Name='DiagnosticsButton' Style='{DynamicResource Button}' Margin='0,0,8,0' Content='Copy diagnostics'/>
        <Button x:Name='LogsButton' Style='{DynamicResource Button}' Margin='0,0,8,0' Content='Open log folder'/>
        <Button x:Name='ReleasesButton' Style='{DynamicResource Button}' Content='Releases'/>
      </WrapPanel>
      <Expander Style='{DynamicResource Disclosure}' Header='Licences and privacy' Margin='0,16,0,0'><StackPanel x:Name='Documents'/></Expander>
    </StackPanel>
  </Border>
</StackPanel>";

        static readonly string Folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "legal");

        readonly Page[] sections;

        public AboutSection(PhoneLink link, Page[] sections) : base(link, new Feature[0], Layout)
        {
            this.sections = sections;
            foreach (var section in sections) Find<StackPanel>("SectionsHost").Children.Add(section);
            Text("VersionText", "Duet " + AppInfo.Version);
            Text("LicenceText", "Project Graphite · " + (File.Exists(Path.Combine(Folder, "LICENSE")) ? File.ReadLines(Path.Combine(Folder, "LICENSE")).FirstOrDefault()?.Trim() : "MIT License"));
            Diagnostics.Wire(Find<Button>("DiagnosticsButton"), link);
            On("LogsButton", Diagnostics.OpenLogs);
            On("ReleasesButton", () => Process.Start(AppInfo.ReleasesUrl));
            var documents = Find<StackPanel>("Documents");
            var named = new[] { Tuple.Create("Licence", "LICENSE"), Tuple.Create("Privacy", "PRIVACY.md"), Tuple.Create("Terms", "TERMS.md"), Tuple.Create("Open-source licences", "NOTICE") };
            var others = Directory.Exists(Folder) ? Directory.GetFiles(Folder).Select(Path.GetFileName).Where(file => named.All(document => document.Item2 != file)).OrderBy(file => file) : Enumerable.Empty<string>();
            foreach (var document in named.Concat(others.Select(file => Tuple.Create(Path.GetFileNameWithoutExtension(file), file))))
                documents.Children.Add(Document(document.Item1, document.Item2));
            ((Border)documents.Children[documents.Children.Count - 1]).BorderThickness = new Thickness(0);
        }

        Border Document(string title, string file)
        {
            var path = Path.Combine(Folder, file);
            var expander = new Expander { Header = title, Style = Look("Disclosure") };
            if (File.Exists(path))
                expander.Content = new TextBlock { Text = File.ReadAllText(path), Style = Look("Muted"), FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas") };
            else
            {
                var online = new Button { Content = "Read it online", Style = Look("Button") };
                online.Click += (s, e) => Process.Start("https://github.com/Project-Graphite/duet/blob/main/" + file);
                expander.Content = online;
            }
            return new Border { Style = Look("SettingRow"), Child = expander };
        }

        public override FrameworkElement Resolve(string name) => base.Resolve(name) ?? sections.Select(page => page.Resolve(name)).FirstOrDefault(found => found != null);

        public override void Render()
        {
        }

        protected override void Shown()
        {
            foreach (var section in sections) section.Attach();
        }

        protected override void Hidden()
        {
            foreach (var section in sections) section.Detach();
        }
    }
}
