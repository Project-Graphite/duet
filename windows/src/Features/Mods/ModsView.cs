using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Duet
{
    sealed class ModsView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Mods", @"
<StackPanel x:Name='Shelf'>
  <TextBlock x:Name='HereTitle' Style='{DynamicResource Section}' Margin='4,0,0,10' Text='Installed'/>
  <duet:CardGrid x:Name='Here'/>
  <TextBlock x:Name='MoreTitle' Style='{DynamicResource Section}' Margin='4,24,0,10' Text='To add'/>
  <duet:CardGrid x:Name='More'/>
  <TextBlock x:Name='Trouble' Style='{DynamicResource Muted}' Margin='4,16,0,0'/>
</StackPanel>
<duet:PageColumn x:Name='Finder' Visibility='Collapsed'>
  <DockPanel Margin='0,0,0,16'>
    <Button x:Name='FinderBack' DockPanel.Dock='Left' Style='{DynamicResource IconButton}' Margin='0,0,8,0' duet:Design.Glyph='{DynamicResource Icon.Back}' ToolTip='Back to Mods' AutomationProperties.Name='Back to Mods'/>
    <TextBlock Style='{DynamicResource Headline}' VerticalAlignment='Center' Text='Add from GitHub'/>
  </DockPanel>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <DockPanel>
        <Button x:Name='FindButton' DockPanel.Dock='Right' Style='{DynamicResource AccentButton}' VerticalAlignment='Center' Margin='8,0,0,0'/>
        <TextBox x:Name='Address' Style='{DynamicResource Field}' Tag='github.com/owner/repository' AutomationProperties.Name='Address on GitHub'/>
      </DockPanel>
      <TextBlock x:Name='FindTrouble' Style='{DynamicResource Muted}' Foreground='{DynamicResource Danger}' Margin='0,10,0,0' Visibility='Collapsed' AutomationProperties.LiveSetting='Assertive'/>
    </StackPanel>
  </Border>
</duet:PageColumn>
<StackPanel x:Name='Within'/>", "GitHubButton", true);

        readonly ModsFeature mods;
        readonly ModPage page;
        readonly Dictionary<string, ModCard> cards = new Dictionary<string, ModCard>();
        string trouble;
        bool looking;
        bool finding;
        bool finder;

        public ModsView(PhoneLink link, ModsFeature mods) : base(link, new Feature[] { mods }, Layout)
        {
            this.mods = mods;
            Find<Button>("GitHubButton").Content = "Add from GitHub";
            page = new ModPage(link, mods, Back);
            Host(page);
            On("GitHubButton", () => Finding(true));
            On("FinderBack", Back);
            On("FindButton", Seek);
            Find<TextBox>("Address").KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && Find<Button>("FindButton").IsEnabled) Seek();
            };
            Find<TextBox>("Address").TextChanged += (s, e) => Refresh();
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape && e.Key != Key.BrowserBack && !(e.Key == Key.System && e.SystemKey == Key.Left) || !finder && page.Shows == null) return;
                Back();
                e.Handled = true;
            };
        }

        protected override IEnumerable<UIElement> Arriving() => Find<Panel>("Here").Children.Cast<UIElement>().Concat(Find<Panel>("More").Children.Cast<UIElement>());

        protected override async void Shown()
        {
            if (looking) return;
            looking = true;
            var answer = await mods.LookForOffers();
            looking = false;
            trouble = answer.Error;
            Refresh();
        }

        protected override void OnIsKeyboardFocusWithinChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnIsKeyboardFocusWithinChanged(e);
            mods.Settle();
        }

        void Finding(bool on)
        {
            finder = on;
            page.Close();
            Text("FindTrouble", "");
            Refresh();
            if (on) Later(() => Find<TextBox>("Address").Focus());
        }

        void Later(Action action) => Dispatcher.BeginInvoke(DispatcherPriority.Input, action);

        void Open(string name, bool toAct)
        {
            page.Open(name);
            Refresh();
            Later(() => page.Arrived(toAct));
        }

        void Back()
        {
            var from = page.Shows;
            finder = finder && from != null && page.IsFound;
            page.Close();
            Refresh();
            Later(() =>
            {
                if (finder) Find<TextBox>("Address").Focus();
                else if (from != null && cards.TryGetValue(from, out var card)) card.Focus(false);
                else Find<Button>("GitHubButton").Focus();
            });
        }

        async void Seek()
        {
            finding = true;
            Text("FindTrouble", "");
            Refresh();
            var (offer, error) = await mods.Find(Find<TextBox>("Address").Text.Trim());
            finding = false;
            Text("FindTrouble", error ?? "");
            if (offer != null && finder)
            {
                page.Open(offer);
                Later(() => page.Arrived(false));
            }
            Refresh();
        }

        async void Add(ModOffer offer)
        {
            var answer = await mods.Get(offer, false);
            if (answer.Error == null && page.Shows == null && !finder && IsVisible) Open(offer.Id, true);
        }

        public override void Render()
        {
            var detail = page.Shows != null;
            var others = mods.Offers.Where(offer => !mods.Mods.Any(mod => mod.Id == offer.Id && mod.Source == offer.Source)).ToList();
            var empty = !detail && !finder && mods.Mods.Length == 0 && others.Count == 0;
            if (!empty) ShowEmpty(null);
            else if (mods.Problem != null) ShowEmpty("Mods are not working", mods.Problem, "Puzzle");
            else ShowEmpty(looking || !mods.Ready ? "Looking for mods…" : "No mods yet", trouble ?? "Mods bring more to Duet. Add one from GitHub.", "Puzzle");
            Show("Shelf", !detail && !finder);
            Show("Finder", !detail && finder);
            Show("Within", detail);
            Find<Button>("GitHubButton").Visibility = detail || finder || mods.Problem != null ? Visibility.Collapsed : Visibility.Visible;
            Show("FindTrouble", Find<TextBlock>("FindTrouble").Text.Length > 0);
            Find<Button>("FindButton").Content = finding ? "Looking…" : "Find";
            Find<Button>("FindButton").IsEnabled = !finding && Find<TextBox>("Address").Text.Trim().Length > 0;
            Show("HereTitle", mods.Mods.Length > 0);
            Show("MoreTitle", others.Count > 0);
            Text("Trouble", trouble ?? "");
            Show("Trouble", trouble != null);
            var shown = new HashSet<string>();
            Fill("Here", mods.Mods, mod => mod.Id, Draw, shown);
            Fill("More", others, offer => offer.Source + "/" + offer.Id, Draw, shown);
            foreach (var gone in cards.Keys.Except(shown).ToList()) cards.Remove(gone);
        }

        void Fill<T>(string panel, IEnumerable<T> items, Func<T, string> name, Action<ModCard, T> draw, HashSet<string> shown)
        {
            var children = Find<Panel>(panel).Children;
            var index = 0;
            foreach (var item in items)
            {
                var key = name(item);
                shown.Add(key);
                if (!cards.TryGetValue(key, out var card)) cards[key] = card = new ModCard(() => Open(key, false));
                if (children.Count <= index || children[index] != card)
                {
                    children.Remove(card);
                    children.Insert(index, card);
                }
                draw(card, item);
                index++;
            }
            children.RemoveRange(index, children.Count - index);
        }

        void Draw(ModCard card, Mod mod)
        {
            var progress = mods.Progress(mod.Id);
            if (mod.Coming) card.Show(mod.Name, mod.About, mod.Icon, mod.Words, "TextMuted", progress, null, false, null);
            else if (progress != null || mods.IsGetting(mod.Id)) card.Show(mod.Name, mod.About, mod.Icon, "Updating…", "TextMuted", progress, "Cancel", false, () => mods.Cancel(mod.Id));
            else if (mod.Newer != null) card.Show(mod.Name, mod.About, mod.Icon, mod.StateText, mod.Tone, null, "Update", true, () => mods.Update(mod));
            else if (!mod.On) card.Show(mod.Name, mod.About, mod.Icon, mod.StateText, mod.Tone, null, mod.State == "off" ? "Switch on" : "Open", false, () => Open(mod.Id, true));
            else card.Show(mod.Name, mod.About, mod.Icon, mod.StateText, mod.Tone, null, mod.State == "setup" ? "Set up" : "Open", mod.State == "setup", () => Open(mod.Id, mod.State == "setup"));
        }

        void Draw(ModCard card, ModOffer offer)
        {
            var progress = mods.Progress(offer.Id);
            if (progress != null || mods.IsGetting(offer.Id)) card.Show(offer.Name, offer.About, offer.Icon, "Adding…", "TextMuted", progress, "Cancel", false, () => mods.Cancel(offer.Id));
            else card.Show(offer.Name, offer.About, offer.Icon, offer.Why, "TextMuted", null, mods.Allows(offer) && !mods.Replaces(offer) ? "Add" : null, false, () => Add(offer));
        }
    }
}
