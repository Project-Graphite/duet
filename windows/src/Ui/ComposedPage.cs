using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    sealed class ComposedPage : Page
    {
        readonly Func<FeatureAction> primary;
        readonly Feature primaryFeature;
        readonly List<Tuple<Feature, Page>> sections = new List<Tuple<Feature, Page>>();
        readonly Feature[] features;
        readonly Page[] hosted;
        readonly List<Tuple<Feature, Button>> actions = new List<Tuple<Feature, Button>>();
        readonly Dictionary<string, Page> titled = new Dictionary<string, Page>();

        public ComposedPage(PhoneLink link, string title, Func<FeatureAction> primary, Feature primaryFeature, Feature[] features) : base(link, features, ViewFrame.Xaml(title, "", "MainButton"))
        {
            this.primary = primary;
            this.primaryFeature = primaryFeature;
            this.features = features;
            WireAction("MainButton");
            var row = Find<DockPanel>("TitleRow");
            var heading = Find<TextBlock>("TitleText");
            row.Children.Remove(heading);
            DockPanel.SetDock(heading, Dock.Left);
            row.Children.Insert(0, heading);
            row.LastChildFill = false;
            var more = new ActionRow(Look("Button")) { VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(more, Dock.Right);
            row.Children.Add(more);
            var body = Find<SectionFlow>("Body");
            var pages = new List<Page>();
            foreach (var part in features.SelectMany(feature => feature.CreateSections().Select(section => Tuple.Create(feature, section))).OrderBy(part => part.Item2.Title == null && part.Item2.Within == null ? 0 : 1))
            {
                var section = part.Item2;
                section.Body.Embed();
                if (section.Within != null)
                {
                    titled[section.Within].Host(section.Body);
                    continue;
                }
                pages.Add(section.Body);
                if (link.Chooses(part.Item1)) sections.Add(Tuple.Create(part.Item1, section.Body));
                if (section.Title != null)
                {
                    titled[section.Title] = section.Body;
                    var label = new TextBlock { Text = section.Title, Style = Look("Section") };
                    label.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = section.Body });
                    body.Children.Add(label);
                }
                body.Children.Add(section.Body);
            }
            foreach (var feature in features)
            {
                if (feature == primaryFeature) continue;
                var button = new Button { Style = Look("Button"), Margin = new Thickness(0), Visibility = Visibility.Collapsed };
                button.Click += (s, e) => ((FeatureAction)((Button)s).Tag)?.Run();
                more.Add(button);
                actions.Add(Tuple.Create(feature, button));
            }
            hosted = pages.ToArray();
        }

        public IEnumerable<Feature> Features => features;

        public T Hosted<T>() where T : Page => hosted.OfType<T>().Single();

        public override FrameworkElement Resolve(string name) => base.Resolve(name) ?? hosted.Select(page => page.Resolve(name)).FirstOrDefault(found => found != null);

        protected override void Shown()
        {
            foreach (var page in hosted) page.Attach();
        }

        protected override void Hidden()
        {
            foreach (var page in hosted) page.Detach();
        }

        public override void Render()
        {
            ShowAction("MainButton", primaryFeature.Included ? primary() : null);
            foreach (var section in sections)
            {
                section.Item2.Visibility = section.Item1.Included ? Visibility.Visible : Visibility.Collapsed;
                if (section.Item1.Included) section.Item2.Render();
            }
            foreach (var entry in actions)
            {
                var action = entry.Item1.Included ? entry.Item1.HeaderActions().FirstOrDefault() : null;
                entry.Item2.Visibility = action == null ? Visibility.Collapsed : Visibility.Visible;
                entry.Item2.IsEnabled = action?.Enabled ?? true;
                entry.Item2.Content = action?.Label;
                entry.Item2.Tag = action;
            }
        }
    }
}
