using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Duet
{
    sealed class FeedRow : Border
    {
        public readonly TextBlock TitleText = Line("BodyStrong");
        public readonly TextBlock DetailText = Line("Muted");
        public readonly TextBlock ProblemText = new TextBlock { Style = Look("Muted"), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        public readonly Button OpenButton = new Button { Style = Look("Bare") };
        public readonly WrapPanel Chips = new WrapPanel { Margin = new Thickness(0, 10, 0, -8) };
        public readonly TextBox ReplyBox = new TextBox { Style = Look("Field"), MaxLength = 2000 };
        public readonly Button SendButton = new Button { Style = Look("IconAccent"), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Send reply" };
        public readonly Fold Body;
        readonly TextBlock fullText = new TextBlock { Style = Look("Body"), TextWrapping = TextWrapping.Wrap };
        readonly TextBlock timeText = new TextBlock { Style = Look("Muted"), VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock countText = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        readonly Border count;
        readonly TextBlock initial = new TextBlock { Style = Look("BodyStrong"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        readonly Path glyph = new Path { Style = Look("Icon"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        readonly Border avatar;
        readonly StackPanel tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        readonly Button dismiss = new Button { Style = Look("IconButton"), ToolTip = "Dismiss" };
        readonly Grid reply;
        FeedItem item;

        public FeedRow(Action<FeedRow> toggled)
        {
            Style = Look("FeedRow");
            timeText.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            countText.SetResourceReference(TextBlock.ForegroundProperty, "OnAccent");
            ProblemText.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
            count = new Border { Child = countText, CornerRadius = new CornerRadius(9), MinWidth = 18, Height = 18, Padding = new Thickness(5, 0, 5, 0), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            count.SetResourceReference(BackgroundProperty, "Accent");
            avatar = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Child = new Grid { Children = { initial, glyph } } };
            avatar.SetResourceReference(BackgroundProperty, "SurfaceOverlay");
            DockPanel.SetDock(avatar, Dock.Left);
            OpenButton.Content = new DockPanel { Children = { avatar, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { TitleText, DetailText } } } };
            Design.SetGlyph(dismiss, (Geometry)Design.Shared["Icon.Close"]);
            AutomationProperties.SetName(dismiss, "Dismiss");
            dismiss.Click += (s, e) => item.Dismiss();
            var side = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0), Children = { tools, timeText, count } };
            Grid.SetColumn(side, 1);
            var head = new Grid { MinHeight = 40, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } }, Children = { OpenButton, side } };
            Design.SetGlyph(SendButton, (Geometry)Design.Shared["Icon.Send"]);
            AutomationProperties.SetName(SendButton, "Send reply");
            Grid.SetColumn(SendButton, 1);
            reply = new Grid { Margin = new Thickness(0, 10, 0, 0), ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } }, Children = { ReplyBox, SendButton } };
            var bubble = new Border { Child = fullText, CornerRadius = new CornerRadius(DesignTokens.Radius.M), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 8, 0, 0), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
            bubble.SetResourceReference(BackgroundProperty, "SurfaceRaised");
            Body = new Fold { Child = new StackPanel { Margin = new Thickness(48, 0, 0, 4), Children = { bubble, Chips, reply, ProblemText } } };
            Body.Toggle(false);
            Child = new StackPanel { Children = { head, Body } };
            OpenButton.Click += (s, e) =>
            {
                if (Folds) toggled(this);
                else item.Open?.Invoke();
            };
            SendButton.Click += (s, e) => _ = Send();
            ReplyBox.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                _ = Send();
            };
            MouseEnter += (s, e) => ShowTools();
            MouseLeave += (s, e) => ShowTools();
            IsKeyboardFocusWithinChanged += (s, e) => ShowTools();
        }

        public string ItemKey => item.Key;

        public bool Folds => !item.Now && (item.Reply != null || !string.IsNullOrEmpty(item.Text));

        public bool Replying => ReplyBox.Text.Length > 0;

        static Style Look(string key) => (Style)Design.Shared[key];

        static TextBlock Line(string look) => new TextBlock { Style = Look(look), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };

        static Button Chip(FeatureAction action)
        {
            var chip = new Button { Style = Look("Chip") };
            chip.Click += (s, e) => ((FeatureAction)chip.Tag).Run();
            return Fill(chip, action);
        }

        static Button Fill(Button chip, FeatureAction action)
        {
            chip.Content = action.Label;
            chip.IsEnabled = action.Enabled;
            chip.Tag = action;
            return chip;
        }

        static void Match(Panel host, FeatureAction[] actions, Thickness margin)
        {
            while (host.Children.Count > actions.Length) host.Children.RemoveAt(host.Children.Count - 1);
            for (var index = 0; index < actions.Length; index++)
            {
                if (index < host.Children.Count) Fill((Button)host.Children[index], actions[index]);
                else
                {
                    var chip = Chip(actions[index]);
                    chip.Margin = margin;
                    host.Children.Add(chip);
                }
            }
        }

        public void Show(FeedItem next)
        {
            item = next;
            TitleText.Text = item.Title;
            TitleText.FontWeight = item.Unread > 0 || item.Now ? FontWeights.SemiBold : FontWeights.Medium;
            fullText.Text = item.Text ?? "";
            timeText.Text = item.Now ? "" : item.Time.ToString("HH:mm");
            count.Visibility = item.Unread > 0 ? Visibility.Visible : Visibility.Collapsed;
            countText.Text = item.Unread > 99 ? "99+" : item.Unread.ToString();
            avatar.CornerRadius = new CornerRadius(item.Picture == null || item.Now ? 18 : 10);
            if (item.Picture == null) avatar.SetResourceReference(BackgroundProperty, "SurfaceOverlay");
            else avatar.Background = new ImageBrush(item.Picture) { Stretch = Stretch.UniformToFill };
            var lettered = !item.Now && item.Title.Length > 0 && char.IsLetter(item.Title[0]);
            initial.Text = lettered ? char.ToUpper(item.Title[0]).ToString() : "";
            initial.Visibility = item.Picture == null && lettered ? Visibility.Visible : Visibility.Collapsed;
            glyph.Data = item.Glyph == null ? null : (Geometry)Design.Shared["Icon." + item.Glyph];
            glyph.Visibility = item.Picture == null && !lettered ? Visibility.Visible : Visibility.Collapsed;
            Match(tools, item.Now ? item.Actions : item.Reply == null ? item.Actions.Take(1).ToArray() : new FeatureAction[0], new Thickness(0, 0, 8, 0));
            Match(Chips, Folds ? item.Actions.Concat(new[] { new FeatureAction("Open", item.Open) }).ToArray() : new FeatureAction[0], new Thickness(0, 0, 8, 8));
            if (item.Dismiss != null) tools.Children.Add(dismiss);
            reply.Visibility = item.Reply == null ? Visibility.Collapsed : Visibility.Visible;
            ReplyBox.Tag = "Reply to " + item.Title;
            AutomationProperties.SetName(ReplyBox, "Reply to " + item.Title);
            AutomationProperties.SetName(OpenButton, string.Join(", ", new[] { item.Title, item.Unread > 0 ? item.Unread + " unread" : null, item.Kind, item.Text, timeText.Text }.Where(part => !string.IsNullOrEmpty(part))));
            if (!Folds) Body.Toggle(false);
            ShowDetail();
            ShowTools();
        }

        void ShowDetail()
        {
            DetailText.Text = Body.IsOpen || string.IsNullOrEmpty(item.Text) ? item.Kind : item.Text;
            DetailText.SetResourceReference(TextBlock.ForegroundProperty, item.Alert ? "Danger" : "TextMuted");
        }

        void ShowTools()
        {
            var shown = tools.Children.Count > 0 && (item.Now || item.Alert || IsMouseOver || IsKeyboardFocusWithin && !Body.IsOpen);
            Design.Reveal(tools, shown);
            timeText.Visibility = shown && !item.Now && !item.Alert ? Visibility.Collapsed : Visibility.Visible;
        }

        public void Open(bool open)
        {
            if (Body.IsOpen == open) return;
            Body.Toggle(open);
            if (open) SetResourceReference(BackgroundProperty, "Surface");
            else ClearValue(BackgroundProperty);
            ShowDetail();
            ShowTools();
        }

        async Task Send()
        {
            if (string.IsNullOrWhiteSpace(ReplyBox.Text) || item.Reply == null) return;
            var text = ReplyBox.Text;
            var title = item.Title;
            ReplyBox.Clear();
            var problem = await item.Reply(text);
            ProblemText.Text = problem == null ? "" : "Not sent to " + title + ": " + problem;
            Design.Reveal(ProblemText, problem != null);
            if (problem != null && ReplyBox.Text.Length == 0) ReplyBox.Text = text;
        }
    }
}
