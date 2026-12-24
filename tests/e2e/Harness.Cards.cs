using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        Task FakeCards()
        {
            var window = new MainWindow(link, features);
            try
            {
                Navigate(window, "Settings");
                Toasts.Change("seconds", 4);
                var places = OnPage<Panel>(window, "PopupPlaces").Children.OfType<RadioButton>().ToArray();
                var seconds = OnPage<Panel>(window, "PopupSeconds").Children.OfType<RadioButton>().ToArray();
                Expect(places.Count(place => place.IsChecked == true) == 1 && seconds.Single(choice => choice.IsChecked == true).Content.Equals("4 s"), "the saved place and time to be chosen");
                places.Single(place => place.Content.Equals("Top")).IsChecked = true;
                seconds.Single(choice => choice.Content.Equals("15 s")).IsChecked = true;
                var games = OnPage<ToggleButton>(window, "PopupGames");
                games.IsChecked = false;
                Click(games);
                var saved = Json.Read(File.ReadAllText(Path.Combine(Log.DataDir, "graphite", "notifications.json")));
                Expect(saved.Str("place") == "top" && saved.Int("across") == 0 && saved.Int("seconds") == 15 && !saved.Bool("games"), "the place, time and games choice in the file every Graphite app reads, got " + Json.Write(saved));
                Toasts.Change("place", "bottom-end");
                Expect(places.Single(place => place.IsChecked == true).Content.Equals("Bottom right") && Toasts.Settings().Int("seconds") == 15, "a place chosen elsewhere to show on the page and leave the time alone");
            }
            finally
            {
                window.Close();
            }

            var toast = new Toast { Tag = "card", Tone = ToastTone.Asks, Title = "Grace \"Hopper\" · قطة", Image = "C:\\none.png", Opens = false, Lasts = true, Urgent = true, Choices = new[] { "On my way" } };
            toast.Buttons.Add(new ToastButton { Id = "message", Label = "Decline with a message", SendsInput = true });
            Expect(Toasts.Show(toast), "a card that uses everything to be understood");
            Toasts.Dismiss("card");
            return Task.CompletedTask;
        }
    }
}
